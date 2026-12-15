package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.application.port.out.query.TransactionSummary;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import jakarta.persistence.criteria.Predicate;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.ArrayList;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import org.springframework.data.domain.Page;
import org.springframework.data.domain.PageRequest;
import org.springframework.data.domain.Sort;
import org.springframework.data.jpa.domain.Specification;
import org.springframework.stereotype.Component;

/**
 * Persistence adapter mapping between PaymentTransaction domain model and JPA entity.
 */
@Component
@RequiredArgsConstructor
public class PaymentTransactionPersistenceAdapter implements PaymentTransactionPersistencePort {

    private final SpringDataPaymentTransactionRepository repository;

    @Override
    public PaymentTransaction save(PaymentTransaction transaction) {
        PaymentTransactionEntity saved = repository.save(toEntity(transaction));
        return toDomain(saved);
    }

    @Override
    public Optional<PaymentTransaction> findById(UUID id) {
        return repository.findById(id).map(this::toDomain);
    }

    @Override
    public Optional<PaymentTransaction> findByIdempotencyKey(String idempotencyKey) {
        return repository.findByIdempotencyKey(idempotencyKey).map(this::toDomain);
    }

    @Override
    public Optional<PaymentTransaction> findLatestByPaymentIdAndTypeAndStatus(
            UUID paymentId,
            PaymentTransactionType type,
            PaymentTransactionStatus status) {
        return repository
                .findFirstByPaymentIdAndTypeAndStatusOrderByCreatedAtDesc(paymentId, type, status)
                .map(this::toDomain);
    }

    @Override
    public List<PaymentTransaction> findByPaymentIdOrderByCreatedAtAsc(UUID paymentId) {
        return repository.findByPaymentIdOrderByCreatedAtAsc(paymentId).stream()
                .map(this::toDomain)
                .toList();
    }

    @Override
    public List<PaymentTransaction> findReadyForRetry(LocalDateTime now) {
        return repository
                .findTop50ByStatusAndNextRetryAtLessThanEqualOrderByNextRetryAtAsc(
                        PaymentTransactionStatus.PROCESSING,
                        now)
                .stream()
                .map(this::toDomain)
                .toList();
    }

    @Override
    public TransactionHistoryPage searchTransactions(TransactionHistoryFilter filter, int page, int limit) {
        int safePage = Math.max(1, page);
        int safeLimit = Math.max(1, Math.min(50, limit));

        Specification<PaymentTransactionEntity> spec = buildSpecification(filter);
        PageRequest pageable = PageRequest.of(
                safePage - 1,
                safeLimit,
                Sort.by(Sort.Direction.DESC, "createdAt"));

        Page<PaymentTransactionEntity> resultPage = repository.findAll(spec, pageable);
        List<PaymentTransaction> items = resultPage.getContent().stream()
                .map(this::toDomain)
                .toList();

        TransactionSummary summary = (filter != null && filter.getCustomerId() != null)
                ? summarizeByCustomerId(filter.getCustomerId())
                : null;

        return new TransactionHistoryPage(
                items,
                safePage,
                safeLimit,
                resultPage.getTotalElements(),
                resultPage.getTotalPages(),
                summary);
    }

    @Override
    public TransactionSummary summarizeByCustomerId(UUID customerId) {
        if (customerId == null) {
            return TransactionSummary.empty();
        }
        SpringDataPaymentTransactionRepository.CustomerSummaryProjection projection =
                repository.summarizeByCustomerId(customerId);
        if (projection == null) {
            return TransactionSummary.empty();
        }
        return new TransactionSummary(
                projection.getTotalPaidAmount() != null ? projection.getTotalPaidAmount() : BigDecimal.ZERO,
                projection.getTotalRefundedAmount() != null ? projection.getTotalRefundedAmount() : BigDecimal.ZERO,
                projection.getSuccessfulCount());
    }

    private Specification<PaymentTransactionEntity> buildSpecification(TransactionHistoryFilter filter) {
        return (root, query, cb) -> {
            List<Predicate> predicates = new ArrayList<>();
            if (filter != null) {
                if (filter.getCustomerId() != null) {
                    predicates.add(cb.equal(root.get("customerId"), filter.getCustomerId()));
                }
                if (filter.getOrderId() != null) {
                    predicates.add(cb.equal(root.get("orderId"), filter.getOrderId()));
                }
                if (filter.getType() != null) {
                    predicates.add(cb.equal(root.get("type"), filter.getType()));
                }
                if (filter.getMethod() != null) {
                    predicates.add(cb.equal(root.get("method"), filter.getMethod()));
                }
                if (filter.getStatus() != null) {
                    predicates.add(cb.equal(root.get("status"), filter.getStatus()));
                }
                if (filter.getFromDate() != null) {
                    predicates.add(cb.greaterThanOrEqualTo(root.get("createdAt"), filter.getFromDate()));
                }
                if (filter.getToDate() != null) {
                    predicates.add(cb.lessThanOrEqualTo(root.get("createdAt"), filter.getToDate()));
                }
                if (filter.getSearch() != null && !filter.getSearch().isBlank()) {
                    String pattern = "%" + filter.getSearch().trim().toLowerCase() + "%";
                    Predicate byOrderCode = cb.like(cb.lower(cb.coalesce(root.get("orderCode"), "")), pattern);
                    Predicate byProviderTxId = cb.like(cb.lower(cb.coalesce(root.get("providerTransactionId"), "")), pattern);
                    predicates.add(cb.or(byOrderCode, byProviderTxId));
                }
            }
            return cb.and(predicates.toArray(new Predicate[0]));
        };
    }

    private PaymentTransactionEntity toEntity(PaymentTransaction domain) {
        return PaymentTransactionEntity.builder()
                .id(domain.getId())
                .paymentId(domain.getPaymentId())
                .orderId(domain.getOrderId())
                .orderCode(domain.getOrderCode())
                .customerId(domain.getCustomerId())
                .type(domain.getType())
                .method(domain.getMethod())
                .amount(domain.getAmount())
                .currency(domain.getCurrency() != null ? domain.getCurrency() : "VND")
                .status(domain.getStatus())
                .idempotencyKey(domain.getIdempotencyKey())
                .providerName(domain.getProviderName())
                .providerTransactionId(domain.getProviderTransactionId())
                .originalTransactionId(domain.getOriginalTransactionId())
                .gatewayResponseCode(domain.getGatewayResponseCode())
                .failureReason(domain.getFailureReason())
                .retryCount(domain.getRetryCount())
                .maxRetries(domain.getMaxRetries())
                .nextRetryAt(domain.getNextRetryAt())
                .rawMetadata(domain.getRawMetadata())
                .createdAt(domain.getCreatedAt())
                .updatedAt(domain.getUpdatedAt())
                .completedAt(domain.getCompletedAt())
                .build();
    }

    private PaymentTransaction toDomain(PaymentTransactionEntity entity) {
        return PaymentTransaction.builder()
                .id(entity.getId())
                .paymentId(entity.getPaymentId())
                .orderId(entity.getOrderId())
                .orderCode(entity.getOrderCode())
                .customerId(entity.getCustomerId())
                .type(entity.getType())
                .method(entity.getMethod())
                .amount(entity.getAmount())
                .currency(entity.getCurrency())
                .status(entity.getStatus())
                .idempotencyKey(entity.getIdempotencyKey())
                .providerName(entity.getProviderName())
                .providerTransactionId(entity.getProviderTransactionId())
                .originalTransactionId(entity.getOriginalTransactionId())
                .gatewayResponseCode(entity.getGatewayResponseCode())
                .failureReason(entity.getFailureReason())
                .retryCount(entity.getRetryCount())
                .maxRetries(entity.getMaxRetries())
                .nextRetryAt(entity.getNextRetryAt())
                .rawMetadata(entity.getRawMetadata())
                .createdAt(entity.getCreatedAt())
                .updatedAt(entity.getUpdatedAt())
                .completedAt(entity.getCompletedAt())
                .build();
    }
}
