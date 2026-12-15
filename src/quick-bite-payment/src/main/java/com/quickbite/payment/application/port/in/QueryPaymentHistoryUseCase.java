package com.quickbite.payment.application.port.in;

import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.domain.model.PaymentTransaction;
import java.util.List;
import java.util.UUID;

/**
 * Input Port for querying immutable payment transaction history.
 */
public interface QueryPaymentHistoryUseCase {

    TransactionHistoryPage getCustomerTransactions(
            UUID customerId,
            TransactionHistoryFilter filter,
            int page,
            int limit);

    PaymentTransaction getCustomerTransactionDetail(UUID customerId, UUID transactionId);

    TransactionHistoryPage getAdminTransactions(
            TransactionHistoryFilter filter,
            int page,
            int limit);

    List<PaymentTransaction> getTransactionsByPaymentId(UUID paymentId);
}
