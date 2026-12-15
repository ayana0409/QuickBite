package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.data.jpa.repository.JpaSpecificationExecutor;
import org.springframework.data.jpa.repository.Query;
import org.springframework.data.repository.query.Param;

public interface SpringDataPaymentTransactionRepository
        extends JpaRepository<PaymentTransactionEntity, UUID>, JpaSpecificationExecutor<PaymentTransactionEntity> {

    Optional<PaymentTransactionEntity> findByIdempotencyKey(String idempotencyKey);

    Optional<PaymentTransactionEntity> findFirstByPaymentIdAndTypeAndStatusOrderByCreatedAtDesc(
            UUID paymentId,
            PaymentTransactionType type,
            PaymentTransactionStatus status);

    List<PaymentTransactionEntity> findByPaymentIdOrderByCreatedAtAsc(UUID paymentId);

    List<PaymentTransactionEntity> findTop50ByStatusAndNextRetryAtLessThanEqualOrderByNextRetryAtAsc(
            PaymentTransactionStatus status,
            LocalDateTime now);

    @Query("SELECT "
            + "COALESCE(SUM(CASE WHEN t.type = com.quickbite.payment.domain.model.PaymentTransactionType.CHARGE "
            + "AND t.status = com.quickbite.payment.domain.model.PaymentTransactionStatus.SUCCESS THEN t.amount ELSE 0 END), 0) AS totalPaidAmount, "
            + "COALESCE(SUM(CASE WHEN t.type = com.quickbite.payment.domain.model.PaymentTransactionType.REFUND "
            + "AND t.status = com.quickbite.payment.domain.model.PaymentTransactionStatus.SUCCESS THEN t.amount ELSE 0 END), 0) AS totalRefundedAmount, "
            + "COALESCE(SUM(CASE WHEN t.status = com.quickbite.payment.domain.model.PaymentTransactionStatus.SUCCESS THEN 1L ELSE 0L END), 0L) AS successfulCount "
            + "FROM PaymentTransactionEntity t WHERE t.customerId = :customerId")
    CustomerSummaryProjection summarizeByCustomerId(@Param("customerId") UUID customerId);

    interface CustomerSummaryProjection {
        BigDecimal getTotalPaidAmount();

        BigDecimal getTotalRefundedAmount();

        long getSuccessfulCount();
    }
}
