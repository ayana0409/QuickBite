package com.quickbite.payment.adapter.out.persistence;

import java.time.LocalDateTime;
import java.util.List;
import java.util.UUID;
import org.springframework.data.domain.Pageable;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.data.jpa.repository.Query;
import org.springframework.data.repository.query.Param;

public interface SpringDataPaymentOutboxRepository extends JpaRepository<PaymentOutboxEntity, UUID> {

    List<PaymentOutboxEntity> findTop50ByStatusOrderByCreatedAtAsc(String status);

    @Query("SELECT o FROM PaymentOutboxEntity o WHERE o.status = 'PENDING' "
            + "AND (o.nextRetryAt IS NULL OR o.nextRetryAt <= :now) "
            + "ORDER BY o.createdAt ASC")
    List<PaymentOutboxEntity> findPendingReadyForPublish(@Param("now") LocalDateTime now, Pageable pageable);
}
