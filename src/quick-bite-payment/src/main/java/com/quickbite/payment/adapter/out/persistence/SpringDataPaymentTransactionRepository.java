package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.time.LocalDateTime;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import org.springframework.data.jpa.repository.JpaRepository;

public interface SpringDataPaymentTransactionRepository extends JpaRepository<PaymentTransactionEntity, UUID> {

    Optional<PaymentTransactionEntity> findByIdempotencyKey(String idempotencyKey);

    Optional<PaymentTransactionEntity> findFirstByPaymentIdAndTypeAndStatusOrderByCreatedAtDesc(
            UUID paymentId,
            PaymentTransactionType type,
            PaymentTransactionStatus status);

    List<PaymentTransactionEntity> findByPaymentIdOrderByCreatedAtAsc(UUID paymentId);

    List<PaymentTransactionEntity> findTop50ByStatusAndNextRetryAtLessThanEqualOrderByNextRetryAtAsc(
            PaymentTransactionStatus status,
            LocalDateTime now);
}
