package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.in.CreatePaymentCommand;
import com.quickbite.payment.application.port.out.PaymentEventPublisherPort;
import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.math.BigDecimal;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.extension.ExtendWith;
import org.mockito.Mock;
import org.mockito.junit.jupiter.MockitoExtension;

import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.*;

@ExtendWith(MockitoExtension.class)
class PaymentApplicationServiceTest {

    @Mock
    private PaymentPersistencePort paymentPersistencePort;

    @Mock
    private PaymentTransactionPersistencePort transactionPersistencePort;

    @Mock
    private PaymentEventPublisherPort eventPublisherPort;

    @Mock
    private PaymentProviderPort mockCardProvider;

    @Mock
    private PaymentProviderPort walletProvider;

    private PaymentApplicationService service;

    private final Map<UUID, Payment> paymentStore = new ConcurrentHashMap<>();
    private final Map<UUID, PaymentTransaction> txStore = new ConcurrentHashMap<>();

    @BeforeEach
    void setUp() {
        paymentStore.clear();
        txStore.clear();

        when(mockCardProvider.supportedMethod()).thenReturn(PaymentMethod.MOCK_PAYMENT);
        when(walletProvider.supportedMethod()).thenReturn(PaymentMethod.WALLET);
        lenient().when(mockCardProvider.executionMode()).thenReturn(PaymentExecutionMode.REDIRECT_INTERACTIVE);
        lenient().when(mockCardProvider.providerName()).thenReturn("MOCK_SANDBOX");
        lenient().when(walletProvider.executionMode()).thenReturn(PaymentExecutionMode.SERVER_TO_SERVER_SYNC);
        lenient().when(walletProvider.providerName()).thenReturn("IDENTITY_WALLET");

        lenient().when(paymentPersistencePort.save(any())).thenAnswer(inv -> {
            Payment p = inv.getArgument(0);
            paymentStore.put(p.getId(), p);
            return p;
        });
        lenient().when(paymentPersistencePort.findById(any())).thenAnswer(inv ->
                Optional.ofNullable(paymentStore.get(inv.<UUID>getArgument(0))));
        lenient().when(paymentPersistencePort.findByOrderId(any())).thenAnswer(inv -> {
            UUID orderId = inv.getArgument(0);
            return paymentStore.values().stream()
                    .filter(p -> orderId.equals(p.getOrderId()))
                    .findFirst();
        });

        lenient().when(transactionPersistencePort.save(any())).thenAnswer(inv -> {
            PaymentTransaction tx = inv.getArgument(0);
            txStore.put(tx.getId(), tx);
            return tx;
        });
        lenient().when(transactionPersistencePort.findById(any())).thenAnswer(inv ->
                Optional.ofNullable(txStore.get(inv.<UUID>getArgument(0))));
        lenient().when(transactionPersistencePort.findByIdempotencyKey(any())).thenAnswer(inv -> {
            String key = inv.getArgument(0);
            return txStore.values().stream()
                    .filter(t -> key.equals(t.getIdempotencyKey()))
                    .findFirst();
        });
        lenient().when(transactionPersistencePort.findLatestByPaymentIdAndTypeAndStatus(any(), any(), any()))
                .thenAnswer(inv -> {
                    UUID pid = inv.getArgument(0);
                    PaymentTransactionType type = inv.getArgument(1);
                    PaymentTransactionStatus status = inv.getArgument(2);
                    return txStore.values().stream()
                            .filter(t -> pid.equals(t.getPaymentId())
                                    && type == t.getType()
                                    && status == t.getStatus())
                            .findFirst();
                });

        PaymentProviderRegistry registry = new PaymentProviderRegistry(List.of(mockCardProvider, walletProvider));
        PaymentLedgerService ledgerService = new PaymentLedgerService(
                paymentPersistencePort, transactionPersistencePort, eventPublisherPort);
        service = new PaymentApplicationService(paymentPersistencePort, registry, ledgerService);
    }

    @Test
    void createPayment_MockCard_ShouldCreatePendingPaymentWithSandboxUrl() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        when(mockCardProvider.charge(any(ProviderChargeRequest.class)))
                .thenReturn(ProviderChargeResult.pending("MOCK_SANDBOX", "http://sandbox?paymentId=123"));

        Payment result = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .orderCode("QB-1001")
                .customerId(customerId)
                .amount(BigDecimal.valueOf(100000))
                .method(PaymentMethod.MOCK_PAYMENT)
                .build());

        assertEquals(PaymentStatus.PENDING, result.getStatus());
        assertEquals("http://sandbox?paymentId=123", result.getPaymentUrl());
        assertEquals(1, txStore.size());
        PaymentTransaction chargeTx = txStore.values().iterator().next();
        assertEquals(PaymentTransactionType.CHARGE, chargeTx.getType());
        assertEquals(PaymentTransactionStatus.PENDING, chargeTx.getStatus());
        verifyNoInteractions(eventPublisherPort);
    }

    @Test
    void processMockPayment_Success_ThenCancel_ShouldExecuteTwoPhaseRefund() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        when(mockCardProvider.charge(any()))
                .thenReturn(ProviderChargeResult.pending("MOCK_SANDBOX", "http://sandbox"));
        when(mockCardProvider.refund(any(ProviderRefundRequest.class)))
                .thenReturn(ProviderRefundResult.succeeded("MOCK_SANDBOX", "MOCK-REFUND-1", "200", null));

        Payment created = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .customerId(customerId)
                .amount(BigDecimal.valueOf(150000))
                .method(PaymentMethod.MOCK_PAYMENT)
                .build());

        Payment paid = service.processMockPayment(created.getId(), true, null);
        assertEquals(PaymentStatus.SUCCESS, paid.getStatus());
        assertTrue(paid.getTransactionId().startsWith("MOCK-CHG-"));
        verify(eventPublisherPort).publishPaymentCompleted(any(), any());

        Payment refunded = service.cancelPaymentByOrderId(orderId, "User cancelled");
        assertEquals(PaymentStatus.REFUNDED, refunded.getStatus());
        assertEquals(BigDecimal.valueOf(150000), refunded.getRefundedAmount());
        assertEquals(2, txStore.size());
        verify(eventPublisherPort).publishPaymentRefunded(any(), any());
    }

    @Test
    void createPayment_Wallet_Success_ShouldAutoDeductAndPublishAuthorized() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        String walletTxId = UUID.randomUUID().toString();

        when(walletProvider.charge(any(ProviderChargeRequest.class)))
                .thenReturn(ProviderChargeResult.succeeded("IDENTITY_WALLET", walletTxId, "200", "{}"));

        Payment result = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .orderCode("QB-2001")
                .customerId(customerId)
                .amount(BigDecimal.valueOf(75000))
                .method(PaymentMethod.WALLET)
                .build());

        assertEquals(PaymentStatus.SUCCESS, result.getStatus());
        assertEquals(walletTxId, result.getTransactionId());
        verify(eventPublisherPort).publishPaymentCompleted(any(), any());
    }

    @Test
    void createPayment_Wallet_PermanentFailure_ShouldMarkFailedImmediately() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();

        when(walletProvider.charge(any(ProviderChargeRequest.class)))
                .thenReturn(ProviderChargeResult.permanentFailure(
                        "IDENTITY_WALLET", "Wallet:InsufficientCreditBalance", "Insufficient balance", null));

        Payment result = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .customerId(customerId)
                .amount(BigDecimal.valueOf(999000))
                .method(PaymentMethod.WALLET)
                .build());

        assertEquals(PaymentStatus.FAILED, result.getStatus());
        assertEquals("Insufficient balance", result.getFailureReason());
        verify(eventPublisherPort).publishPaymentFailed(any(), any(), eq("Wallet:InsufficientCreditBalance"));
    }

    @Test
    void createPayment_Wallet_RetryableError_ShouldKeepProcessingAndScheduleRetry() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();

        when(walletProvider.charge(any(ProviderChargeRequest.class)))
                .thenReturn(ProviderChargeResult.retryableError(
                        "IDENTITY_WALLET", "503", "Service Unavailable", null));

        Payment result = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .customerId(customerId)
                .amount(BigDecimal.valueOf(50000))
                .method(PaymentMethod.WALLET)
                .build());

        assertEquals(PaymentStatus.PROCESSING, result.getStatus());
        PaymentTransaction tx = txStore.values().iterator().next();
        assertEquals(PaymentTransactionStatus.PROCESSING, tx.getStatus());
        assertEquals(1, tx.getRetryCount());
        assertNotNull(tx.getNextRetryAt());
        verifyNoInteractions(eventPublisherPort);
    }

    @Test
    void createPayment_Wallet_WhenCancelledInFlight_ShouldAutoCompensateRefund() {
        UUID orderId = UUID.randomUUID();
        UUID customerId = UUID.randomUUID();
        String chargeRef = UUID.randomUUID().toString();
        String refundRef = UUID.randomUUID().toString();

        when(walletProvider.charge(any(ProviderChargeRequest.class))).thenAnswer(inv -> {
            ProviderChargeRequest req = inv.getArgument(0);
            // Simulate order.cancelled arriving while wallet HTTP call is in-flight
            Payment p = paymentStore.get(req.paymentId());
            p.requestCancel();
            paymentStore.put(p.getId(), p);
            return ProviderChargeResult.succeeded("IDENTITY_WALLET", chargeRef, "200", "{}");
        });
        when(walletProvider.refund(any(ProviderRefundRequest.class))).thenAnswer(inv -> {
            ProviderRefundRequest req = inv.getArgument(0);
            assertEquals(chargeRef, req.originalProviderTransactionId());
            return ProviderRefundResult.succeeded("IDENTITY_WALLET", refundRef, "200", "{}");
        });

        Payment result = service.createPayment(CreatePaymentCommand.builder()
                .orderId(orderId)
                .customerId(customerId)
                .amount(BigDecimal.valueOf(80000))
                .method(PaymentMethod.WALLET)
                .build());

        assertEquals(PaymentStatus.REFUNDED, result.getStatus());
        verify(eventPublisherPort, never()).publishPaymentCompleted(any(), any());
        verify(eventPublisherPort).publishPaymentRefunded(any(), any());
    }
}
