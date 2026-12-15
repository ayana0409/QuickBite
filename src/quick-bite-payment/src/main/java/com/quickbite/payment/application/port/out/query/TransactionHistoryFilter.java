package com.quickbite.payment.application.port.out.query;

import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.Builder;
import lombok.Value;

/**
 * Filter criteria for querying payment_transactions ledger entries.
 */
@Value
@Builder
public class TransactionHistoryFilter {
    UUID customerId;
    UUID orderId;
    PaymentTransactionType type;
    PaymentMethod method;
    PaymentTransactionStatus status;
    String search;
    LocalDateTime fromDate;
    LocalDateTime toDate;
}
