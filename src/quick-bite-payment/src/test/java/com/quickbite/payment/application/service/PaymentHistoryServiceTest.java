package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.out.PaymentEventPublisherPort;
import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.application.port.out.query.TransactionSummary;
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
import org.mockito.ArgumentCaptor;
import org.mockito.Mock;
import org.mockito.junit.jupiter.MockitoExtension;

import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.ArgumentMatchers.eq;
import static org.mockito.Mockito.*;

@ExtendWith(MockitoExtension.class)
class PaymentHistoryServiceTest {

    @Mock
    private PaymentTransactionPersistencePort txPort;

    @Mock
    private PaymentPersistencePort paymentPort;

    @Mock
    private PaymentEventPublisherPort publisherPort;

    @Mock
    private PaymentProviderPort walletProvider;

    private PaymentHistoryService historyService;
    private PaymentApplicationService paymentApplicationService;

    @BeforeEach
    void setUp() {
        historyService = new PaymentHistoryService(txPort);

        lenient().when(walletProvider.supportedMethod()).thenReturn(PaymentMethod.WALLET);
        PaymentProviderRegistry registry = new PaymentProviderRegistry(List.of(walletProvider));
        PaymentLedgerService ledgerService = new PaymentLedgerService(paymentPort, txPort, publisherPort);
        paymentApplicationService = new PaymentApplicationService(paymentPort, registry, ledgerService);
    }

    @Test
    void getCustomerTransactions_ShouldAlwaysScopeByAuthenticatedCustomerIdAndClampLimit() {
        UUID customerId = UUID.randomUUID();
        UUID spoofedOtherCustomerId = UUID.randomUUID();

        TransactionHistoryFilter callerFilter = TransactionHistoryFilter.builder()
                .customerId(spoofedOtherCustomerId)
                .type(PaymentTransactionType.CHARGE)
                .build();

        TransactionHistoryPage mockPage = new TransactionHistoryPage(
                List.of(), 1, 50, 0L, 0, TransactionSummary.empty());
        when(txPort.searchTransactions(any(), eq(1), eq(50))).thenReturn(mockPage);

        historyService.getCustomerTransactions(customerId, callerFilter, 0, 500);

        ArgumentCaptor<TransactionHistoryFilter> captor = ArgumentCaptor.forClass(TransactionHistoryFilter.class);
        verify(txPort).searchTransactions(captor.capture(), eq(1), eq(50));
        assertEquals(customerId, captor.getValue().getCustomerId());
        assertEquals(PaymentTransactionType.CHARGE, captor.getValue().getType());
    }

    @Test
    void getCustomerTransactionDetail_WhenOwnedByAnotherCustomer_ShouldThrowNotFound() {
        UUID ownerId = UUID.randomUUID();
        UUID callerId = UUID.randomUUID();
        UUID txId = UUID.randomUUID();

        PaymentTransaction tx = PaymentTransaction.builder()
                .id(txId)
                .customerId(ownerId)
                .build();

        when(txPort.findById(txId)).thenReturn(Optional.of(tx));

        IllegalArgumentException ex = assertThrows(
                IllegalArgumentException.class,
                () -> historyService.getCustomerTransactionDetail(callerId, txId));
        assertTrue(ex.getMessage().contains("Transaction not found"));
    }

    @Test
    void retryFailedRefund_ShouldReuseOriginalIdempotencyKeyAndSettleRefunded() {
        UUID paymentId = UUID.randomUUID();
        UUID chargeTxId = UUID.randomUUID();
        UUID refundTxId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        String refundKey = "pay-refund:" + paymentId + ":full";

        Payment payment = Payment.builder()
                .id(paymentId)
                .orderId(orderId)
                .orderCode("QB-ADMIN-1")
                .customerId(customerId)
                .amount(BigDecimal.valueOf(90000))
                .currency("VND")
                .method(PaymentMethod.WALLET)
                .status(PaymentStatus.REFUND_FAILED)
                .transactionId("wallet-chg-1")
                .createdAt(LocalDateTime.now())
                .build();

        PaymentTransaction chargeTx = PaymentTransaction.builder()
                .id(chargeTxId)
                .paymentId(paymentId)
                .providerTransactionId("wallet-chg-1")
                .build();

        PaymentTransaction failedRefundTx = PaymentTransaction.builder()
                .id(refundTxId)
                .paymentId(paymentId)
                .orderId(orderId)
                .orderCode("QB-ADMIN-1")
                .customerId(customerId)
                .type(PaymentTransactionType.REFUND)
                .method(PaymentMethod.WALLET)
                .amount(BigDecimal.valueOf(90000))
                .currency("VND")
                .status(PaymentTransactionStatus.FAILED)
                .originalTransactionId(chargeTxId)
                .idempotencyKey(refundKey)
                .providerName("IDENTITY_WALLET")
                .failureReason("Gateway timeout")
                .retryCount(5)
                .maxRetries(5)
                .build();

        when(txPort.findById(refundTxId)).thenReturn(Optional.of(failedRefundTx));
        when(txPort.findById(chargeTxId)).thenReturn(Optional.of(chargeTx));
        when(paymentPort.findById(paymentId)).thenReturn(Optional.of(payment));
        when(paymentPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(txPort.save(any())).thenAnswer(inv -> inv.getArgument(0));
        when(walletProvider.refund(any(ProviderRefundRequest.class))).thenAnswer(inv -> {
            ProviderRefundRequest req = inv.getArgument(0);
            assertEquals(refundKey, req.idempotencyKey());
            assertEquals("wallet-chg-1", req.originalProviderTransactionId());
            return ProviderRefundResult.succeeded("IDENTITY_WALLET", "wallet-ref-ok", "200", "{}");
        });

        Payment result = paymentApplicationService.retryFailedRefund(refundTxId);

        assertEquals(PaymentStatus.REFUNDED, result.getStatus());
        assertEquals(PaymentTransactionStatus.SUCCESS, failedRefundTx.getStatus());
        verify(publisherPort).publishPaymentRefunded(payment, failedRefundTx);
    }
}
