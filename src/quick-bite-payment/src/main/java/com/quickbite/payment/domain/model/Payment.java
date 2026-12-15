package com.quickbite.payment.domain.model;

import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * Domain model representing a Payment aggregate root.
 */
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class Payment {
    private UUID id;
    private UUID orderId;
    private String orderCode;
    private UUID customerId;
    private BigDecimal amount;
    @Builder.Default
    private String currency = "VND";
    private UUID correlationId;
    private PaymentStatus status;
    private PaymentMethod method;
    private String transactionId;
    private String paymentUrl;
    private String failureReason;
    @Builder.Default
    private BigDecimal refundedAmount = BigDecimal.ZERO;
    @Builder.Default
    private boolean cancelRequested = false;
    private Long version;
    private LocalDateTime createdAt;
    private LocalDateTime updatedAt;

    public void markAsProcessing() {
        this.status = PaymentStatus.PROCESSING;
        this.failureReason = null;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsSuccess(String transactionId) {
        this.status = PaymentStatus.SUCCESS;
        this.transactionId = transactionId;
        this.failureReason = null;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsFailed(String reason) {
        this.status = PaymentStatus.FAILED;
        this.failureReason = reason;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsCancelled(String reason) {
        this.status = PaymentStatus.CANCELLED;
        this.failureReason = reason;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsRefundPending(String reason) {
        this.status = PaymentStatus.REFUND_PENDING;
        this.failureReason = reason;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsRefunded(String reason) {
        markAsRefunded(this.amount, reason);
    }

    public void markAsRefunded(BigDecimal refundedAmount, String reason) {
        this.status = PaymentStatus.REFUNDED;
        this.refundedAmount = refundedAmount != null ? refundedAmount : this.amount;
        this.failureReason = reason;
        this.updatedAt = LocalDateTime.now();
    }

    public void markAsRefundFailed(String reason) {
        this.status = PaymentStatus.REFUND_FAILED;
        this.failureReason = reason;
        this.updatedAt = LocalDateTime.now();
    }

    public void requestCancel() {
        this.cancelRequested = true;
        this.updatedAt = LocalDateTime.now();
    }
}
