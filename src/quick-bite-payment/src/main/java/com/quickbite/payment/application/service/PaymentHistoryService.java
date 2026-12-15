package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.in.QueryPaymentHistoryUseCase;
import com.quickbite.payment.application.port.out.PaymentTransactionPersistencePort;
import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.domain.model.PaymentTransaction;
import java.util.List;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

/**
 * Application service serving customer and admin payment ledger queries.
 */
@Service
@RequiredArgsConstructor
@Transactional(readOnly = true)
public class PaymentHistoryService implements QueryPaymentHistoryUseCase {

    private final PaymentTransactionPersistencePort transactionPersistencePort;

    @Override
    public TransactionHistoryPage getCustomerTransactions(
            UUID customerId,
            TransactionHistoryFilter filter,
            int page,
            int limit) {
        if (customerId == null) {
            throw new IllegalArgumentException("Customer ID is required.");
        }

        // Enforce JWT customerId so a customer can never query another user's ledger
        TransactionHistoryFilter scopedFilter = TransactionHistoryFilter.builder()
                .customerId(customerId)
                .orderId(filter != null ? filter.getOrderId() : null)
                .type(filter != null ? filter.getType() : null)
                .method(filter != null ? filter.getMethod() : null)
                .status(filter != null ? filter.getStatus() : null)
                .search(filter != null ? filter.getSearch() : null)
                .fromDate(filter != null ? filter.getFromDate() : null)
                .toDate(filter != null ? filter.getToDate() : null)
                .build();

        return transactionPersistencePort.searchTransactions(scopedFilter, clampPage(page), clampLimit(limit));
    }

    @Override
    public PaymentTransaction getCustomerTransactionDetail(UUID customerId, UUID transactionId) {
        if (customerId == null) {
            throw new IllegalArgumentException("Customer ID is required.");
        }
        PaymentTransaction tx = transactionPersistencePort.findById(transactionId)
                .orElseThrow(() -> new IllegalArgumentException("Transaction not found: " + transactionId));

        if (!customerId.equals(tx.getCustomerId())) {
            // Return 404-style error so unauthorized callers cannot enumerate transaction IDs
            throw new IllegalArgumentException("Transaction not found: " + transactionId);
        }
        return tx;
    }

    @Override
    public TransactionHistoryPage getAdminTransactions(
            TransactionHistoryFilter filter,
            int page,
            int limit) {
        return transactionPersistencePort.searchTransactions(filter, clampPage(page), clampLimit(limit));
    }

    @Override
    public List<PaymentTransaction> getTransactionsByPaymentId(UUID paymentId) {
        return transactionPersistencePort.findByPaymentIdOrderByCreatedAtAsc(paymentId);
    }

    private int clampPage(int page) {
        return Math.max(1, page);
    }

    private int clampLimit(int limit) {
        if (limit <= 0) {
            return 10;
        }
        return Math.min(50, limit);
    }
}
