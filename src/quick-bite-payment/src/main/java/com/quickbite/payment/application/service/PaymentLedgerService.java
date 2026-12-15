package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.in.CreatePaymentCommand;
import com.quickbite.payment.application.port.out.PaymentEventPublisherPort;
import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderOutcome;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.Optional;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

/**
 * Encapsulates short database transactions for Payment aggregate, immutable ledger entries, and Outbox events.
 * Keeping DB transactions separate from outbound HTTP provider calls prevents HikariCP pool exhaustion.
 */
@Slf4j
@Service
@RequiredArgsConstructor
public class PaymentLedgerService {

    private final PaymentPersistencePort paymentPersistencePort;
    private final PaymentTransactionPersistencePort transactionPersistencePort;
    private final PaymentEventPublisherPort eventPublisherPort;

    public static String chargeIdempotencyKey(UUID paymentId) {
        return "pay-charge:" + paymentId;
    }

    public static String refundIdempotencyKey(UUID paymentId) {
        return "pay-refund:" + paymentId + ":full";
    }

    public static LocalDateTime computeNextRetryAt(int nextRetryCount) {
        long delaySeconds = Math.min(300L, (long) (5 * Math.pow(3, Math.max(0, nextRetryCount - 1))));
        return LocalDateTime.now().plusSeconds(delaySeconds);
    }

    @Transactional
    public ChargePreparation prepareCharge(
            CreatePaymentCommand command,
            String providerName,
            PaymentExecutionMode executionMode) {
        PaymentMethod resolvedMethod = command.getMethod() != null ? command.getMethod() : PaymentMethod.MOCK_PAYMENT;
        String resolvedCurrency = command.getCurrency() != null && !command.getCurrency().isBlank()
                ? command.getCurrency()
                : "VND";
        UUID resolvedCorrelationId = command.getCorrelationId() != null
                ? command.getCorrelationId()
                : command.getOrderId();

        Optional<Payment> existingOpt = paymentPersistencePort.findByOrderId(command.getOrderId());
        Payment payment;
        if (existingOpt.isPresent()) {
            payment = existingOpt.get();
            if (payment.getStatus() == PaymentStatus.SUCCESS
                    || payment.getStatus() == PaymentStatus.REFUND_PENDING
                    || payment.getStatus() == PaymentStatus.REFUNDED
                    || payment.getStatus() == PaymentStatus.CANCELLED
                    || (payment.getStatus() == PaymentStatus.PROCESSING
                        && executionMode == PaymentExecutionMode.SERVER_TO_SERVER_SYNC)) {
                return ChargePreparation.alreadyHandled(payment);
            }
            if (command.getAmount() != null) {
                payment.setAmount(command.getAmount());
            }
            if (command.getOrderCode() != null && !command.getOrderCode().isBlank()) {
                payment.setOrderCode(command.getOrderCode());
            }
            payment.setMethod(resolvedMethod);
            payment.setCurrency(resolvedCurrency);
            payment.setCorrelationId(resolvedCorrelationId);
            payment.setFailureReason(null);
            payment.setStatus(executionMode == PaymentExecutionMode.SERVER_TO_SERVER_SYNC
                    ? PaymentStatus.PROCESSING
                    : PaymentStatus.PENDING);
            payment.setUpdatedAt(LocalDateTime.now());
        } else {
            LocalDateTime now = LocalDateTime.now();
            payment = Payment.builder()
                    .id(UUID.randomUUID())
                    .orderId(command.getOrderId())
                    .orderCode(command.getOrderCode())
                    .customerId(command.getCustomerId())
                    .amount(command.getAmount())
                    .currency(resolvedCurrency)
                    .correlationId(resolvedCorrelationId)
                    .method(resolvedMethod)
                    .status(executionMode == PaymentExecutionMode.SERVER_TO_SERVER_SYNC
                            ? PaymentStatus.PROCESSING
                            : PaymentStatus.PENDING)
                    .refundedAmount(BigDecimal.ZERO)
                    .cancelRequested(false)
                    .createdAt(now)
                    .updatedAt(now)
                    .build();
        }

        payment = paymentPersistencePort.save(payment);

        String idempotencyKey = chargeIdempotencyKey(payment.getId());
        Optional<PaymentTransaction> existingTxOpt = transactionPersistencePort.findByIdempotencyKey(idempotencyKey);
        PaymentTransaction chargeTx;
        if (existingTxOpt.isPresent()) {
            chargeTx = existingTxOpt.get();
            if (chargeTx.getStatus() == PaymentTransactionStatus.SUCCESS) {
                return ChargePreparation.alreadyHandled(payment);
            }
            chargeTx.setMethod(resolvedMethod);
            chargeTx.setAmount(payment.getAmount());
            chargeTx.setProviderName(providerName);
            chargeTx.setStatus(executionMode == PaymentExecutionMode.SERVER_TO_SERVER_SYNC
                    ? PaymentTransactionStatus.PROCESSING
                    : PaymentTransactionStatus.PENDING);
            chargeTx.setFailureReason(null);
            chargeTx.setUpdatedAt(LocalDateTime.now());
            chargeTx = transactionPersistencePort.save(chargeTx);
        } else {
            LocalDateTime now = LocalDateTime.now();
            chargeTx = PaymentTransaction.builder()
                    .id(UUID.randomUUID())
                    .paymentId(payment.getId())
                    .orderId(payment.getOrderId())
                    .orderCode(payment.getOrderCode())
                    .customerId(payment.getCustomerId())
                    .type(PaymentTransactionType.CHARGE)
                    .method(resolvedMethod)
                    .amount(payment.getAmount())
                    .currency(resolvedCurrency)
                    .status(executionMode == PaymentExecutionMode.SERVER_TO_SERVER_SYNC
                            ? PaymentTransactionStatus.PROCESSING
                            : PaymentTransactionStatus.PENDING)
                    .idempotencyKey(idempotencyKey)
                    .providerName(providerName)
                    .retryCount(0)
                    .maxRetries(5)
                    .createdAt(now)
                    .updatedAt(now)
                    .build();
            chargeTx = transactionPersistencePort.save(chargeTx);
        }

        return ChargePreparation.execute(payment, chargeTx);
    }

    @Transactional
    public Payment savePaymentUrl(UUID paymentId, String paymentUrl) {
        Payment payment = paymentPersistencePort.findById(paymentId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + paymentId));
        payment.setPaymentUrl(paymentUrl);
        payment.setUpdatedAt(LocalDateTime.now());
        return paymentPersistencePort.save(payment);
    }

    @Transactional
    public ChargeFinalization finalizeChargeResult(UUID paymentId, UUID transactionId, ProviderChargeResult result) {
        Payment payment = paymentPersistencePort.findById(paymentId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + paymentId));
        PaymentTransaction tx = transactionPersistencePort.findById(transactionId)
                .orElseThrow(() -> new IllegalArgumentException("PaymentTransaction not found with ID: " + transactionId));

        if (tx.getStatus() == PaymentTransactionStatus.SUCCESS) {
            return ChargeFinalization.completed(payment, tx);
        }

        if (result.outcome() == ProviderOutcome.SUCCEEDED) {
            String resolvedProviderTxId = result.providerTransactionId() != null && !result.providerTransactionId().isBlank()
                    ? result.providerTransactionId()
                    : tx.getId().toString();
            tx.markAsSuccess(resolvedProviderTxId, result.gatewayResponseCode(), result.rawMetadata());
            tx = transactionPersistencePort.save(tx);

            if (payment.isCancelRequested()) {
                // Order was cancelled while WALLET charge was in-flight: trigger auto-compensate refund
                payment.markAsSuccess(resolvedProviderTxId);
                payment.markAsRefundPending("Auto-compensate refund for cancelled order");
                payment = paymentPersistencePort.save(payment);

                PaymentTransaction refundTx = createOrLoadRefundTransaction(payment, tx, "Auto-compensate refund for cancelled order");
                return ChargeFinalization.autoCompensate(payment, refundTx, resolvedProviderTxId);
            }

            payment.markAsSuccess(resolvedProviderTxId);
            payment = paymentPersistencePort.save(payment);
            eventPublisherPort.publishPaymentCompleted(payment, tx);
            return ChargeFinalization.completed(payment, tx);
        }

        if (result.outcome() == ProviderOutcome.RETRYABLE_ERROR) {
            int nextCount = tx.getRetryCount() + 1;
            if (nextCount < tx.getMaxRetries()) {
                tx.scheduleRetry(result.gatewayResponseCode(), result.failureReason(), computeNextRetryAt(nextCount));
                tx = transactionPersistencePort.save(tx);
                log.warn("Scheduled retry {}/{} for CHARGE tx={}, paymentId={}",
                        tx.getRetryCount(), tx.getMaxRetries(), tx.getId(), payment.getId());
                return ChargeFinalization.scheduledForRetry(payment, tx);
            }
            // Exhausted retries -> fall through to permanent failure
            tx.setRetryCount(nextCount);
        }

        String failureReason = result.failureReason() != null && !result.failureReason().isBlank()
                ? result.failureReason()
                : "Payment authorization failed";
        tx.markAsFailed(result.gatewayResponseCode(), failureReason, result.rawMetadata());
        tx = transactionPersistencePort.save(tx);

        payment.markAsFailed(failureReason);
        payment = paymentPersistencePort.save(payment);
        eventPublisherPort.publishPaymentFailed(payment, tx, result.gatewayResponseCode());
        return ChargeFinalization.completed(payment, tx);
    }

    @Transactional
    public Payment processMockPayment(UUID paymentId, boolean success, String reason) {
        Payment payment = paymentPersistencePort.findById(paymentId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + paymentId));

        if (payment.getMethod() != PaymentMethod.MOCK_PAYMENT) {
            throw new IllegalStateException("Mock processing is only allowed for MOCK_PAYMENT method.");
        }

        if (payment.getStatus() != PaymentStatus.PENDING && payment.getStatus() != PaymentStatus.FAILED) {
            throw new IllegalStateException("Payment is already finalized with status: " + payment.getStatus());
        }

        final Payment targetPayment = payment;
        String idempotencyKey = chargeIdempotencyKey(targetPayment.getId());
        PaymentTransaction chargeTx = transactionPersistencePort.findByIdempotencyKey(idempotencyKey)
                .orElseGet(() -> {
                    LocalDateTime now = LocalDateTime.now();
                    return PaymentTransaction.builder()
                            .id(UUID.randomUUID())
                            .paymentId(targetPayment.getId())
                            .orderId(targetPayment.getOrderId())
                            .orderCode(targetPayment.getOrderCode())
                            .customerId(targetPayment.getCustomerId())
                            .type(PaymentTransactionType.CHARGE)
                            .method(PaymentMethod.MOCK_PAYMENT)
                            .amount(targetPayment.getAmount())
                            .currency(targetPayment.getCurrency() != null ? targetPayment.getCurrency() : "VND")
                            .status(PaymentTransactionStatus.PENDING)
                            .idempotencyKey(idempotencyKey)
                            .providerName("MOCK_SANDBOX")
                            .retryCount(0)
                            .maxRetries(5)
                            .createdAt(now)
                            .updatedAt(now)
                            .build();
                });

        if (success) {
            String mockTxRef = "MOCK-CHG-" + UUID.randomUUID().toString().substring(0, 8).toUpperCase();
            chargeTx.markAsSuccess(mockTxRef, "200", null);
            chargeTx = transactionPersistencePort.save(chargeTx);

            payment.markAsSuccess(mockTxRef);
            payment = paymentPersistencePort.save(payment);
            eventPublisherPort.publishPaymentCompleted(payment, chargeTx);
        } else {
            String failReason = reason != null && !reason.isBlank()
                    ? reason
                    : "Payment failed by customer simulation";
            chargeTx.markAsFailed("MOCK_REJECTED", failReason, null);
            chargeTx = transactionPersistencePort.save(chargeTx);

            payment.markAsFailed(failReason);
            payment = paymentPersistencePort.save(payment);
            eventPublisherPort.publishPaymentFailed(payment, chargeTx, "MOCK_REJECTED");
        }

        return payment;
    }

    @Transactional
    public RefundPreparation prepareRefund(UUID orderId, String reason) {
        Optional<Payment> paymentOpt = paymentPersistencePort.findByOrderId(orderId);
        if (paymentOpt.isEmpty()) {
            return RefundPreparation.notFound();
        }

        Payment payment = paymentOpt.get();
        String resolvedReason = reason != null && !reason.isBlank() ? reason : "Order refund";

        switch (payment.getStatus()) {
            case PENDING, FAILED -> {
                payment.markAsCancelled(resolvedReason);
                payment = paymentPersistencePort.save(payment);
                cancelActiveChargeTransactions(payment.getId(), resolvedReason);
                return RefundPreparation.noRefundNeeded(payment);
            }
            case CANCELLED, REFUND_PENDING -> {
                return RefundPreparation.noRefundNeeded(payment);
            }
            case REFUNDED -> {
                // Re-emit payment.refunded if Order missed the original event during reconciliation
                final Payment refundedPayment = payment;
                transactionPersistencePort
                        .findLatestByPaymentIdAndTypeAndStatus(
                                refundedPayment.getId(),
                                PaymentTransactionType.REFUND,
                                PaymentTransactionStatus.SUCCESS)
                        .ifPresent(refundTx -> eventPublisherPort.publishPaymentRefunded(refundedPayment, refundTx));
                return RefundPreparation.noRefundNeeded(refundedPayment);
            }
            case PROCESSING -> {
                payment.requestCancel();
                payment = paymentPersistencePort.save(payment);
                log.info("Marked cancelRequested=true for in-flight PROCESSING paymentId={}, orderId={}",
                        payment.getId(), orderId);
                return RefundPreparation.inFlightMarked(payment);
            }
            case SUCCESS, REFUND_FAILED -> {
                PaymentTransaction originalChargeTx = transactionPersistencePort
                        .findLatestByPaymentIdAndTypeAndStatus(
                                payment.getId(),
                                PaymentTransactionType.CHARGE,
                                PaymentTransactionStatus.SUCCESS)
                        .orElse(null);

                String refundKey = refundIdempotencyKey(payment.getId());
                Optional<PaymentTransaction> existingRefundOpt = transactionPersistencePort.findByIdempotencyKey(refundKey);
                if (existingRefundOpt.isPresent()
                        && existingRefundOpt.get().getStatus() == PaymentTransactionStatus.SUCCESS) {
                    PaymentTransaction existingRefund = existingRefundOpt.get();
                    payment.markAsRefunded(existingRefund.getAmount(), resolvedReason);
                    payment = paymentPersistencePort.save(payment);
                    return RefundPreparation.noRefundNeeded(payment);
                }

                payment.markAsRefundPending(resolvedReason);
                payment = paymentPersistencePort.save(payment);

                PaymentTransaction refundTx = createOrLoadRefundTransaction(payment, originalChargeTx, resolvedReason);
                String originalProviderTxId = originalChargeTx != null && originalChargeTx.getProviderTransactionId() != null
                        ? originalChargeTx.getProviderTransactionId()
                        : payment.getTransactionId();

                return RefundPreparation.executeRefund(payment, refundTx, originalProviderTxId);
            }
        }

        return RefundPreparation.noRefundNeeded(payment);
    }

    @Transactional
    public RefundPreparation prepareManualRefundRetry(UUID refundTransactionId) {
        PaymentTransaction refundTx = transactionPersistencePort.findById(refundTransactionId)
                .orElseThrow(() -> new IllegalArgumentException("Refund transaction not found: " + refundTransactionId));

        if (refundTx.getType() != PaymentTransactionType.REFUND) {
            throw new IllegalStateException("Only REFUND transactions can be retried via this operation.");
        }
        if (refundTx.getStatus() != PaymentTransactionStatus.FAILED) {
            throw new IllegalStateException("Refund transaction is not in FAILED status: " + refundTx.getStatus());
        }

        final UUID targetPaymentId = refundTx.getPaymentId();
        Payment payment = paymentPersistencePort.findById(targetPaymentId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + targetPaymentId));

        String reason = refundTx.getFailureReason() != null && !refundTx.getFailureReason().isBlank()
                ? refundTx.getFailureReason()
                : "Admin manual refund retry";

        payment.markAsRefundPending(reason);
        payment = paymentPersistencePort.save(payment);

        refundTx.setStatus(PaymentTransactionStatus.PROCESSING);
        refundTx.setNextRetryAt(null);
        refundTx.setRetryCount(0);
        refundTx.setUpdatedAt(LocalDateTime.now());
        refundTx = transactionPersistencePort.save(refundTx);

        String originalProviderTxId = null;
        if (refundTx.getOriginalTransactionId() != null) {
            originalProviderTxId = transactionPersistencePort.findById(refundTx.getOriginalTransactionId())
                    .map(PaymentTransaction::getProviderTransactionId)
                    .orElse(null);
        }
        if (originalProviderTxId == null) {
            originalProviderTxId = transactionPersistencePort
                    .findLatestByPaymentIdAndTypeAndStatus(
                            payment.getId(),
                            PaymentTransactionType.CHARGE,
                            PaymentTransactionStatus.SUCCESS)
                    .map(PaymentTransaction::getProviderTransactionId)
                    .orElse(payment.getTransactionId());
        }

        return RefundPreparation.executeRefund(payment, refundTx, originalProviderTxId);
    }

    @Transactional
    public Payment finalizeRefundResult(UUID paymentId, UUID refundTransactionId, ProviderRefundResult result) {
        Payment payment = paymentPersistencePort.findById(paymentId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + paymentId));
        PaymentTransaction refundTx = transactionPersistencePort.findById(refundTransactionId)
                .orElseThrow(() -> new IllegalArgumentException("Refund PaymentTransaction not found with ID: " + refundTransactionId));

        if (refundTx.getStatus() == PaymentTransactionStatus.SUCCESS) {
            return payment;
        }

        if (result.outcome() == ProviderOutcome.SUCCEEDED) {
            String refundRef = result.providerTransactionId() != null && !result.providerTransactionId().isBlank()
                    ? result.providerTransactionId()
                    : refundTx.getId().toString();
            refundTx.markAsSuccess(refundRef, result.gatewayResponseCode(), result.rawMetadata());
            refundTx = transactionPersistencePort.save(refundTx);

            payment.markAsRefunded(refundTx.getAmount(), payment.getFailureReason());
            payment = paymentPersistencePort.save(payment);
            eventPublisherPort.publishPaymentRefunded(payment, refundTx);
            return payment;
        }

        if (result.outcome() == ProviderOutcome.RETRYABLE_ERROR) {
            int nextCount = refundTx.getRetryCount() + 1;
            if (nextCount < refundTx.getMaxRetries()) {
                refundTx.scheduleRetry(result.gatewayResponseCode(), result.failureReason(), computeNextRetryAt(nextCount));
                transactionPersistencePort.save(refundTx);
                log.warn("Scheduled retry {}/{} for REFUND tx={}, paymentId={}",
                        refundTx.getRetryCount(), refundTx.getMaxRetries(), refundTx.getId(), payment.getId());
                return payment;
            }
            refundTx.setRetryCount(nextCount);
        }

        String failureReason = result.failureReason() != null && !result.failureReason().isBlank()
                ? result.failureReason()
                : "Refund failed at payment provider";
        refundTx.markAsFailed(result.gatewayResponseCode(), failureReason, result.rawMetadata());
        refundTx = transactionPersistencePort.save(refundTx);

        payment.markAsRefundFailed(failureReason);
        payment = paymentPersistencePort.save(payment);
        eventPublisherPort.publishPaymentRefundFailed(payment, refundTx);
        return payment;
    }

    private PaymentTransaction createOrLoadRefundTransaction(
            Payment payment,
            PaymentTransaction originalChargeTx,
            String reason) {
        String refundKey = refundIdempotencyKey(payment.getId());
        Optional<PaymentTransaction> existingOpt = transactionPersistencePort.findByIdempotencyKey(refundKey);
        if (existingOpt.isPresent()) {
            PaymentTransaction existing = existingOpt.get();
            existing.setStatus(PaymentTransactionStatus.PROCESSING);
            existing.setFailureReason(reason);
            existing.setNextRetryAt(null);
            existing.setUpdatedAt(LocalDateTime.now());
            return transactionPersistencePort.save(existing);
        }

        LocalDateTime now = LocalDateTime.now();
        String providerName = originalChargeTx != null
                ? originalChargeTx.getProviderName()
                : (payment.getMethod() == PaymentMethod.WALLET ? "IDENTITY_WALLET" : "MOCK_SANDBOX");

        PaymentTransaction refundTx = PaymentTransaction.builder()
                .id(UUID.randomUUID())
                .paymentId(payment.getId())
                .orderId(payment.getOrderId())
                .orderCode(payment.getOrderCode())
                .customerId(payment.getCustomerId())
                .type(PaymentTransactionType.REFUND)
                .method(payment.getMethod())
                .amount(payment.getAmount())
                .currency(payment.getCurrency() != null ? payment.getCurrency() : "VND")
                .status(PaymentTransactionStatus.PROCESSING)
                .idempotencyKey(refundKey)
                .providerName(providerName)
                .originalTransactionId(originalChargeTx != null ? originalChargeTx.getId() : null)
                .failureReason(reason)
                .retryCount(0)
                .maxRetries(5)
                .createdAt(now)
                .updatedAt(now)
                .build();
        return transactionPersistencePort.save(refundTx);
    }

    private void cancelActiveChargeTransactions(UUID paymentId, String reason) {
        transactionPersistencePort.findByPaymentIdOrderByCreatedAtAsc(paymentId).stream()
                .filter(tx -> tx.getType() == PaymentTransactionType.CHARGE
                        && (tx.getStatus() == PaymentTransactionStatus.PENDING
                            || tx.getStatus() == PaymentTransactionStatus.PROCESSING))
                .forEach(tx -> {
                    tx.markAsCancelled(reason);
                    transactionPersistencePort.save(tx);
                });
    }

    public record ChargePreparation(boolean shouldExecute, Payment payment, PaymentTransaction transaction) {
        public static ChargePreparation alreadyHandled(Payment payment) {
            return new ChargePreparation(false, payment, null);
        }

        public static ChargePreparation execute(Payment payment, PaymentTransaction transaction) {
            return new ChargePreparation(true, payment, transaction);
        }
    }

    public record ChargeFinalization(
            Payment payment,
            PaymentTransaction transaction,
            boolean needsAutoCompensateRefund,
            PaymentTransaction refundTransaction,
            String originalProviderTransactionId
    ) {
        public static ChargeFinalization completed(Payment payment, PaymentTransaction tx) {
            return new ChargeFinalization(payment, tx, false, null, null);
        }

        public static ChargeFinalization scheduledForRetry(Payment payment, PaymentTransaction tx) {
            return new ChargeFinalization(payment, tx, false, null, null);
        }

        public static ChargeFinalization autoCompensate(
                Payment payment, PaymentTransaction refundTx, String originalProviderTxId) {
            return new ChargeFinalization(payment, null, true, refundTx, originalProviderTxId);
        }
    }

    public record RefundPreparation(
            boolean shouldExecuteRefund,
            Payment payment,
            PaymentTransaction refundTransaction,
            String originalProviderTransactionId
    ) {
        public static RefundPreparation notFound() {
            return new RefundPreparation(false, null, null, null);
        }

        public static RefundPreparation noRefundNeeded(Payment payment) {
            return new RefundPreparation(false, payment, null, null);
        }

        public static RefundPreparation inFlightMarked(Payment payment) {
            return new RefundPreparation(false, payment, null, null);
        }

        public static RefundPreparation executeRefund(
                Payment payment, PaymentTransaction refundTx, String originalProviderTxId) {
            return new RefundPreparation(true, payment, refundTx, originalProviderTxId);
        }
    }
}
