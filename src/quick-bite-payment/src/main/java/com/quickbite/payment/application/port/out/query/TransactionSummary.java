package com.quickbite.payment.application.port.out.query;

import java.math.BigDecimal;

/**
 * Aggregated payment ledger summary for a customer.
 */
public record TransactionSummary(
        BigDecimal totalPaidAmount,
        BigDecimal totalRefundedAmount,
        long successfulCount
) {
    public static TransactionSummary empty() {
        return new TransactionSummary(BigDecimal.ZERO, BigDecimal.ZERO, 0L);
    }
}
