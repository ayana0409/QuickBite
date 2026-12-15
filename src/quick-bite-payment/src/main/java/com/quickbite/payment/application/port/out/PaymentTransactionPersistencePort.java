package com.quickbite.payment.application.port.out;

import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.application.port.out.query.TransactionSummary;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.time.LocalDateTime;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

/**
 * Output Port for persisting and querying immutable payment_transactions ledger entries.
 */
public interface PaymentTransactionPersistencePort {
    PaymentTransaction save(PaymentTransaction transaction);

    Optional<PaymentTransaction> findById(UUID id);

    Optional<PaymentTransaction> findByIdempotencyKey(String idempotencyKey);

    Optional<PaymentTransaction> findLatestByPaymentIdAndTypeAndStatus(
            UUID paymentId,
            PaymentTransactionType type,
            PaymentTransactionStatus status);

    List<PaymentTransaction> findByPaymentIdOrderByCreatedAtAsc(UUID paymentId);

    List<PaymentTransaction> findReadyForRetry(LocalDateTime now);

    TransactionHistoryPage searchTransactions(TransactionHistoryFilter filter, int page, int limit);

    TransactionSummary summarizeByCustomerId(UUID customerId);
}
