package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.out.PaymentEventPublisherPort;
import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.extension.ExtendWith;
import org.mockito.Mock;
import org.mockito.junit.jupiter.MockitoExtension;

import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.*;

@ExtendWith(MockitoExtension.class)
class PaymentRetrySchedulerTest {

    @Mock
    private PaymentTransactionPersistencePort txPort;

    @Mock
    private PaymentPersistencePort paymentPort;

    @Mock
    private PaymentEventPublisherPort publisherPort;

    @Mock
    private PaymentProviderPort walletProvider;

    private PaymentRetryScheduler scheduler;

    @BeforeEach
    void setUp() {
        when(walletProvider.supportedMethod()).thenReturn(PaymentMethod.WALLET);
        PaymentProviderRegistry registry = new PaymentProviderRegistry(List.of(walletProvider));
        PaymentLedgerService ledgerService = new PaymentLedgerService(paymentPort, txPort, publisherPort);
        scheduler = new PaymentRetryScheduler(txPort, paymentPort, registry, ledgerService);
    }

    @Test
    void processRetryQueue_ChargeRetrySucceeds_ShouldReuseIdempotencyKeyAndPublishAuthorized() {
        UUID paymentId = UUID.randomUUID();
        UUID txId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        String key = "pay-charge:" + paymentId;

        Payment payment = Payment.builder()
                .id(paymentId).orderId(orderId).customerId(customerId)
                .amount(BigDecimal.valueOf(60000)).currency("VND")
                .method(PaymentMethod.WALLET).status(PaymentStatus.PROCESSING).build();

        PaymentTransaction chargeTx = PaymentTransaction.builder()
                .id(txId).paymentId(paymentId).orderId(orderId).customerId(customerId)
                .type(PaymentTransactionType.CHARGE).method(PaymentMethod.WALLET)
                .amount(BigDecimal.valueOf(60000)).currency("VND")
                .status(PaymentTransactionStatus.PROCESSING)
                .idempotencyKey(key).providerName("IDENTITY_WALLET")
                .retryCount(1).maxRetries(5).nextRetryAt(LocalDateTime.now().minusSeconds(5))
                .build();

        when(txPort.findReadyForRetry(any())).thenReturn(List.of(chargeTx));
        when(paymentPort.findById(paymentId)).thenReturn(Optional.of(payment));
        when(txPort.findById(txId)).thenReturn(Optional.of(chargeTx));
        when(paymentPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(txPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(walletProvider.charge(any(ProviderChargeRequest.class))).thenAnswer(inv -> {
            ProviderChargeRequest req = inv.getArgument(0);
            assertEquals(key, req.idempotencyKey());
            return ProviderChargeResult.succeeded("IDENTITY_WALLET", "wallet-tx-99", "200", "{}");
        });

        scheduler.processRetryQueue();

        assertEquals(PaymentStatus.SUCCESS, payment.getStatus());
        assertEquals(PaymentTransactionStatus.SUCCESS, chargeTx.getStatus());
        verify(publisherPort).publishPaymentCompleted(payment, chargeTx);
    }

    @Test
    void processRetryQueue_RefundExhaustsMaxRetries_ShouldMarkRefundFailedAndPublishEvent() {
        UUID paymentId = UUID.randomUUID();
        UUID chargeTxId = UUID.randomUUID();
        UUID refundTxId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        String refundKey = "pay-refund:" + paymentId + ":full";

        Payment payment = Payment.builder()
                .id(paymentId).orderId(orderId).customerId(customerId)
                .amount(BigDecimal.valueOf(60000)).currency("VND")
                .method(PaymentMethod.WALLET).status(PaymentStatus.REFUND_PENDING)
                .transactionId("wallet-chg-1").build();

        PaymentTransaction chargeTx = PaymentTransaction.builder()
                .id(chargeTxId).paymentId(paymentId).providerTransactionId("wallet-chg-1").build();

        PaymentTransaction refundTx = PaymentTransaction.builder()
                .id(refundTxId).paymentId(paymentId).orderId(orderId).customerId(customerId)
                .type(PaymentTransactionType.REFUND).method(PaymentMethod.WALLET)
                .amount(BigDecimal.valueOf(60000)).currency("VND")
                .status(PaymentTransactionStatus.PROCESSING)
                .originalTransactionId(chargeTxId)
                .idempotencyKey(refundKey).providerName("IDENTITY_WALLET")
                .retryCount(4).maxRetries(5).nextRetryAt(LocalDateTime.now().minusSeconds(5))
                .build();

        when(txPort.findReadyForRetry(any())).thenReturn(List.of(refundTx));
        when(paymentPort.findById(paymentId)).thenReturn(Optional.of(payment));
        when(txPort.findById(chargeTxId)).thenReturn(Optional.of(chargeTx));
        when(txPort.findById(refundTxId)).thenReturn(Optional.of(refundTx));
        when(paymentPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(txPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(walletProvider.refund(any(ProviderRefundRequest.class))).thenAnswer(inv -> {
            ProviderRefundRequest req = inv.getArgument(0);
            assertEquals("wallet-chg-1", req.originalProviderTransactionId());
            assertEquals(refundKey, req.idempotencyKey());
            return ProviderRefundResult.retryableError("IDENTITY_WALLET", "503", "Still unavailable", null);
        });

        scheduler.processRetryQueue();

        assertEquals(PaymentStatus.REFUND_FAILED, payment.getStatus());
        assertEquals(PaymentTransactionStatus.FAILED, refundTx.getStatus());
        verify(publisherPort).publishPaymentRefundFailed(payment, refundTx);
    }
}
