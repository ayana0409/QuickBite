package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import jakarta.persistence.*;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * JPA entity representing the payments aggregate table in PostgreSQL.
 */
@Entity
@Table(
    name = "payments",
    uniqueConstraints = {
        @UniqueConstraint(name = "uq_payments_order_id", columnNames = "order_id")
    },
    indexes = {
        @Index(name = "idx_payments_customer_created", columnList = "customer_id, created_at")
    }
)
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class PaymentEntity {

    @Id
    @Column(name = "id", nullable = false, updatable = false)
    private UUID id;

    @Column(name = "order_id", nullable = false)
    private UUID orderId;

    @Column(name = "order_code", length = 64)
    private String orderCode;

    @Column(name = "customer_id")
    private UUID customerId;

    @Column(name = "amount", nullable = false, precision = 18, scale = 2)
    private BigDecimal amount;

    @Builder.Default
    @Column(name = "currency", nullable = false, length = 10, columnDefinition = "varchar(10) default 'VND'")
    private String currency = "VND";

    @Column(name = "correlation_id")
    private UUID correlationId;

    @Enumerated(EnumType.STRING)
    @Column(name = "status", nullable = false)
    private PaymentStatus status;

    @Enumerated(EnumType.STRING)
    @Column(name = "method", nullable = false)
    private PaymentMethod method;

    @Column(name = "transaction_id")
    private String transactionId;

    @Column(name = "payment_url", length = 1000)
    private String paymentUrl;

    @Column(name = "failure_reason")
    private String failureReason;

    @Builder.Default
    @Column(name = "refunded_amount", nullable = false, precision = 18, scale = 2, columnDefinition = "numeric(18,2) default 0.00")
    private BigDecimal refundedAmount = BigDecimal.ZERO;

    @Builder.Default
    @Column(name = "cancel_requested", nullable = false, columnDefinition = "boolean default false")
    private boolean cancelRequested = false;

    @Version
    @Builder.Default
    @Column(name = "version", nullable = false, columnDefinition = "bigint default 0")
    private Long version = 0L;

    @Column(name = "created_at", nullable = false, updatable = false)
    private LocalDateTime createdAt;

    @Column(name = "updated_at")
    private LocalDateTime updatedAt;

    @PrePersist
    public void applyDefaults() {
        if (currency == null || currency.isBlank()) {
            currency = "VND";
        }
        if (refundedAmount == null) {
            refundedAmount = BigDecimal.ZERO;
        }
        if (version == null) {
            version = 0L;
        }
    }
}
