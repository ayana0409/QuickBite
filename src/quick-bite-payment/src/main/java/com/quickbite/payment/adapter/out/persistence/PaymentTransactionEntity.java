package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import jakarta.persistence.*;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * JPA entity representing an immutable ledger entry in payment_transactions.
 */
@Entity
@Table(
    name = "payment_transactions",
    uniqueConstraints = {
        @UniqueConstraint(name = "uq_pay_tx_idempotency_key", columnNames = "idempotency_key")
    },
    indexes = {
        @Index(name = "idx_pay_tx_customer_created", columnList = "customer_id, created_at"),
        @Index(name = "idx_pay_tx_customer_filters", columnList = "customer_id, type, status, method, created_at"),
        @Index(name = "idx_pay_tx_payment_type", columnList = "payment_id, type"),
        @Index(name = "idx_pay_tx_order_id", columnList = "order_id"),
        @Index(name = "idx_pay_tx_retry_queue", columnList = "status, next_retry_at")
    }
)
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class PaymentTransactionEntity {

    @Id
    @Column(name = "id", nullable = false, updatable = false)
    private UUID id;

    @Column(name = "payment_id", nullable = false)
    private UUID paymentId;

    @Column(name = "order_id", nullable = false)
    private UUID orderId;

    @Column(name = "order_code", length = 64)
    private String orderCode;

    @Column(name = "customer_id", nullable = false)
    private UUID customerId;

    @Enumerated(EnumType.STRING)
    @Column(name = "type", nullable = false, length = 20)
    private PaymentTransactionType type;

    @Enumerated(EnumType.STRING)
    @Column(name = "method", nullable = false, length = 32)
    private PaymentMethod method;

    @Column(name = "amount", nullable = false, precision = 18, scale = 2)
    private BigDecimal amount;

    @Builder.Default
    @Column(name = "currency", nullable = false, length = 10, columnDefinition = "varchar(10) default 'VND'")
    private String currency = "VND";

    @Enumerated(EnumType.STRING)
    @Column(name = "status", nullable = false, length = 32)
    private PaymentTransactionStatus status;

    @Column(name = "idempotency_key", nullable = false, length = 128)
    private String idempotencyKey;

    @Column(name = "provider_name", nullable = false, length = 64)
    private String providerName;

    @Column(name = "provider_transaction_id", length = 128)
    private String providerTransactionId;

    @Column(name = "original_transaction_id")
    private UUID originalTransactionId;

    @Column(name = "gateway_response_code", length = 64)
    private String gatewayResponseCode;

    @Column(name = "failure_reason", columnDefinition = "TEXT")
    private String failureReason;

    @Builder.Default
    @Column(name = "retry_count", nullable = false, columnDefinition = "int default 0")
    private int retryCount = 0;

    @Builder.Default
    @Column(name = "max_retries", nullable = false, columnDefinition = "int default 5")
    private int maxRetries = 5;

    @Column(name = "next_retry_at")
    private LocalDateTime nextRetryAt;

    @Column(name = "raw_metadata", columnDefinition = "TEXT")
    private String rawMetadata;

    @Column(name = "created_at", nullable = false, updatable = false)
    private LocalDateTime createdAt;

    @Column(name = "updated_at", nullable = false)
    private LocalDateTime updatedAt;

    @Column(name = "completed_at")
    private LocalDateTime completedAt;
}
