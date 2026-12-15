package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.time.LocalDateTime;
import java.util.List;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.context.annotation.Lazy;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;

/**
 * Background worker retrying transient CHARGE and REFUND transactions using their original Idempotency-Key.
 */
@Slf4j
@Component
@Lazy(false)
@RequiredArgsConstructor
public class PaymentRetryScheduler {

    private final PaymentTransactionPersistencePort transactionPersistencePort;
    private final PaymentPersistencePort paymentPersistencePort;
    private final PaymentProviderRegistry providerRegistry;
    private final PaymentLedgerService ledgerService;

    @Scheduled(initialDelay = 15000, fixedDelay = 5000)
    public void processRetryQueue() {
        List<PaymentTransaction> dueTransactions = transactionPersistencePort.findReadyForRetry(LocalDateTime.now());
        if (dueTransactions.isEmpty()) {
            return;
        }

        log.info("Processing {} payment transactions due for retry...", dueTransactions.size());

        for (PaymentTransaction tx : dueTransactions) {
            try {
                if (tx.getType() == PaymentTransactionType.CHARGE) {
                    retryCharge(tx);
                } else if (tx.getType() == PaymentTransactionType.REFUND) {
                    retryRefund(tx);
                }
            } catch (Exception ex) {
                log.error("Unexpected error retrying PaymentTransaction id={}", tx.getId(), ex);
            }
        }
    }

    private void retryCharge(PaymentTransaction tx) {
        PaymentProviderPort provider = providerRegistry.getProvider(tx.getMethod());
        ProviderChargeRequest request = new ProviderChargeRequest(
                tx.getPaymentId(),
                tx.getId(),
                tx.getOrderId(),
                tx.getOrderCode(),
                tx.getCustomerId(),
                tx.getAmount(),
                tx.getCurrency(),
                tx.getIdempotencyKey());

        ProviderChargeResult result = provider.charge(request);
        PaymentLedgerService.ChargeFinalization finalization =
                ledgerService.finalizeChargeResult(tx.getPaymentId(), tx.getId(), result);

        if (finalization.needsAutoCompensateRefund()) {
            Payment payment = finalization.payment();
            PaymentTransaction refundTx = finalization.refundTransaction();
            ProviderRefundRequest refundRequest = new ProviderRefundRequest(
                    payment.getId(),
                    refundTx.getId(),
                    payment.getOrderId(),
                    payment.getOrderCode(),
                    payment.getCustomerId(),
                    refundTx.getAmount(),
                    refundTx.getCurrency(),
                    finalization.originalProviderTransactionId(),
                    refundTx.getIdempotencyKey(),
                    "Auto-compensate refund for cancelled order");
            ProviderRefundResult refundResult = provider.refund(refundRequest);
            ledgerService.finalizeRefundResult(payment.getId(), refundTx.getId(), refundResult);
        }
    }

    private void retryRefund(PaymentTransaction refundTx) {
        Payment payment = paymentPersistencePort.findById(refundTx.getPaymentId()).orElse(null);
        if (payment == null) {
            return;
        }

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

        PaymentProviderPort provider = providerRegistry.getProvider(refundTx.getMethod());
        ProviderRefundRequest request = new ProviderRefundRequest(
                refundTx.getPaymentId(),
                refundTx.getId(),
                refundTx.getOrderId(),
                refundTx.getOrderCode(),
                refundTx.getCustomerId(),
                refundTx.getAmount(),
                refundTx.getCurrency(),
                originalProviderTxId,
                refundTx.getIdempotencyKey(),
                refundTx.getFailureReason() != null ? refundTx.getFailureReason() : "Order refund");

        ProviderRefundResult result = provider.refund(request);
        ledgerService.finalizeRefundResult(refundTx.getPaymentId(), refundTx.getId(), result);
    }
}
