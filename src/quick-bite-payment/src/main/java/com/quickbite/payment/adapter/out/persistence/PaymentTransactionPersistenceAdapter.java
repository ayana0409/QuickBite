package com.quickbite.payment.adapter.out.persistence;

import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.time.LocalDateTime;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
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
