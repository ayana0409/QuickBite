package com.quickbite.payment.domain.model;

import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * Immutable ledger entry representing a single CHARGE or REFUND attempt against a Payment.
 */
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class PaymentTransaction {
    private UUID id;
    private UUID paymentId;
    private UUID orderId;
    private String orderCode;
    private UUID customerId;
    private PaymentTransactionType type;
    private PaymentMethod method;
    private BigDecimal amount;
    @Builder.Default
    private String currency = "VND";
    private PaymentTransactionStatus status;
    private String idempotencyKey;
    private String providerName;
    private String providerTransactionId;
    private UUID originalTransactionId;
    private String gatewayResponseCode;
    private String failureReason;
    @Builder.Default
    private int retryCount = 0;
    @Builder.Default
    private int maxRetries = 5;
    private LocalDateTime nextRetryAt;
    private String rawMetadata;
    private LocalDateTime createdAt;
    private LocalDateTime updatedAt;
    private LocalDateTime completedAt;

    public void markAsSuccess(String providerTransactionId, String gatewayResponseCode, String rawMetadata) {
        LocalDateTime now = LocalDateTime.now();
        this.status = PaymentTransactionStatus.SUCCESS;
        this.providerTransactionId = providerTransactionId;
        this.gatewayResponseCode = gatewayResponseCode;
        this.failureReason = null;
        this.nextRetryAt = null;
        if (rawMetadata != null) {
            this.rawMetadata = rawMetadata;
        }
        this.updatedAt = now;
        this.completedAt = now;
    }

    public void markAsFailed(String gatewayResponseCode, String failureReason, String rawMetadata) {
        LocalDateTime now = LocalDateTime.now();
        this.status = PaymentTransactionStatus.FAILED;
        this.gatewayResponseCode = gatewayResponseCode;
        this.failureReason = failureReason;
        this.nextRetryAt = null;
        if (rawMetadata != null) {
            this.rawMetadata = rawMetadata;
        }
        this.updatedAt = now;
        this.completedAt = now;
    }

    public void markAsCancelled(String reason) {
        LocalDateTime now = LocalDateTime.now();
        this.status = PaymentTransactionStatus.CANCELLED;
        this.failureReason = reason;
        this.nextRetryAt = null;
        this.updatedAt = now;
        this.completedAt = now;
    }

    public void scheduleRetry(String gatewayResponseCode, String failureReason, LocalDateTime nextRetryAt) {
        this.status = PaymentTransactionStatus.PROCESSING;
        this.retryCount = this.retryCount + 1;
        this.gatewayResponseCode = gatewayResponseCode;
        this.failureReason = failureReason;
        this.nextRetryAt = nextRetryAt;
        this.updatedAt = LocalDateTime.now();
    }
}
