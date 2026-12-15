package com.quickbite.payment.application.port.in;

import com.quickbite.payment.domain.model.Payment;
import java.util.UUID;

/**
 * Input Port for administrative payment reconciliation operations.
 */
public interface AdminPaymentUseCase {

    Payment retryFailedRefund(UUID refundTransactionId);
}
