package com.quickbite.payment.application.port.out.query;

import com.quickbite.payment.domain.model.PaymentTransaction;
import java.util.List;

/**
 * Paginated query result for payment transaction history.
 */
public record TransactionHistoryPage(
        List<PaymentTransaction> items,
        int page,
        int limit,
        long total,
        int totalPages,
        TransactionSummary summary
) {
}
