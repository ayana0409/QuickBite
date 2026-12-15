package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.in.AdminPaymentUseCase;
import com.quickbite.payment.application.port.in.CreatePaymentCommand;
import com.quickbite.payment.application.port.in.ProcessPaymentUseCase;
import com.quickbite.payment.application.port.out.PaymentPersistencePort;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderOutcome;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransaction;
import java.util.Collections;
import java.util.List;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

/**
 * Application service orchestrating dual-method payments, event-confirmed refunds, and provider calls.
 * Provider HTTP calls run outside database transactions via PaymentLedgerService two-phase orchestration.
 */
@Slf4j
@Service
@RequiredArgsConstructor
public class PaymentApplicationService implements ProcessPaymentUseCase, AdminPaymentUseCase {

    private final PaymentPersistencePort persistencePort;
    private final PaymentProviderRegistry providerRegistry;
    private final PaymentLedgerService ledgerService;

    @Override
    public Payment createPayment(CreatePaymentCommand command) {
        PaymentMethod method = command.getMethod() != null ? command.getMethod() : PaymentMethod.MOCK_PAYMENT;
        PaymentProviderPort provider = providerRegistry.getProvider(method);

        // TX1: Persist Payment + CHARGE ledger entry before calling external provider
        PaymentLedgerService.ChargePreparation prep = ledgerService.prepareCharge(
                command, provider.providerName(), provider.executionMode());
        if (!prep.shouldExecute()) {
            return prep.payment();
        }

        Payment payment = prep.payment();
        PaymentTransaction chargeTx = prep.transaction();

        // External provider call outside DB transaction
        ProviderChargeRequest chargeRequest = new ProviderChargeRequest(
                payment.getId(),
                chargeTx.getId(),
                payment.getOrderId(),
                payment.getOrderCode(),
                payment.getCustomerId(),
                payment.getAmount(),
                payment.getCurrency(),
                chargeTx.getIdempotencyKey());
        ProviderChargeResult chargeResult = provider.charge(chargeRequest);

        if (provider.executionMode() == PaymentExecutionMode.REDIRECT_INTERACTIVE
                && chargeResult.outcome() == ProviderOutcome.PENDING) {
            return ledgerService.savePaymentUrl(payment.getId(), chargeResult.paymentUrl());
        }

        // TX2: Finalize CHARGE result or schedule retry / auto-compensate refund
        PaymentLedgerService.ChargeFinalization finalization = ledgerService.finalizeChargeResult(
                payment.getId(), chargeTx.getId(), chargeResult);

        if (finalization.needsAutoCompensateRefund()) {
            return executeRefundOutsideTransaction(
                    finalization.payment(),
                    finalization.refundTransaction(),
                    finalization.originalProviderTransactionId(),
                    "Auto-compensate refund for cancelled order");
        }

        return finalization.payment();
    }

    @Override
    @Transactional(readOnly = true)
    public Payment getPaymentById(UUID id) {
        return persistencePort.findById(id)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found with ID: " + id));
    }

    @Override
    @Transactional(readOnly = true)
    public Payment getPaymentByOrderId(UUID orderId) {
        return persistencePort.findByOrderId(orderId)
                .orElseThrow(() -> new IllegalArgumentException("Payment not found for Order ID: " + orderId));
    }

    @Override
    @Transactional(readOnly = true)
    public List<Payment> getPaymentsByOrderIds(List<UUID> orderIds) {
        if (orderIds == null || orderIds.isEmpty()) {
            return Collections.emptyList();
        }
        return persistencePort.findByOrderIds(orderIds);
    }

    @Override
    public Payment processMockPayment(UUID paymentId, boolean success, String reason) {
        return ledgerService.processMockPayment(paymentId, success, reason);
    }

    @Override
    public Payment cancelPaymentByOrderId(UUID orderId, String reason) {
        return executeTwoPhaseRefund(orderId, reason != null && !reason.isBlank() ? reason : "Order cancelled");
    }

    @Override
    public Payment refundPaymentByOrderId(UUID orderId, String reason) {
        return executeTwoPhaseRefund(orderId, reason != null && !reason.isBlank() ? reason : "Order refunded");
    }

    @Override
    public Payment retryFailedRefund(UUID refundTransactionId) {
        PaymentLedgerService.RefundPreparation prep = ledgerService.prepareManualRefundRetry(refundTransactionId);
        if (!prep.shouldExecuteRefund()) {
            return prep.payment();
        }
        String reason = prep.refundTransaction().getFailureReason() != null
                ? prep.refundTransaction().getFailureReason()
                : "Admin manual refund retry";
        return executeRefundOutsideTransaction(
                prep.payment(),
                prep.refundTransaction(),
                prep.originalProviderTransactionId(),
                reason);
    }

    private Payment executeTwoPhaseRefund(UUID orderId, String reason) {
        // TX1: Prepare REFUND_PENDING + REFUND ledger entry (or cancel unpaid / mark in-flight)
        PaymentLedgerService.RefundPreparation prep = ledgerService.prepareRefund(orderId, reason);
        if (!prep.shouldExecuteRefund()) {
            return prep.payment();
        }

        return executeRefundOutsideTransaction(
                prep.payment(),
                prep.refundTransaction(),
                prep.originalProviderTransactionId(),
                reason);
    }

    private Payment executeRefundOutsideTransaction(
            Payment payment,
            PaymentTransaction refundTx,
            String originalProviderTransactionId,
            String reason) {
        PaymentProviderPort provider = providerRegistry.getProvider(payment.getMethod());
        ProviderRefundRequest refundRequest = new ProviderRefundRequest(
                payment.getId(),
                refundTx.getId(),
                payment.getOrderId(),
                payment.getOrderCode(),
                payment.getCustomerId(),
                refundTx.getAmount(),
                refundTx.getCurrency(),
                originalProviderTransactionId,
                refundTx.getIdempotencyKey(),
                reason);

        ProviderRefundResult refundResult = provider.refund(refundRequest);

        // TX2: Finalize REFUNDED / REFUND_FAILED / retry schedule + Outbox event
        return ledgerService.finalizeRefundResult(payment.getId(), refundTx.getId(), refundResult);
    }
}
