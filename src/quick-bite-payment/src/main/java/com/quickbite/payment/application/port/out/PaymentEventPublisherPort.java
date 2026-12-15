package com.quickbite.payment.application.port.out;

import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentTransaction;

/**
 * Output Port interface for publishing Payment events to external event stream (Kafka via Outbox).
 */
public interface PaymentEventPublisherPort {
    void publishPaymentCompleted(Payment payment, PaymentTransaction transaction);

    void publishPaymentFailed(Payment payment, PaymentTransaction transaction, String errorCode);

    void publishPaymentRefunded(Payment payment, PaymentTransaction refundTransaction);

    void publishPaymentRefundFailed(Payment payment, PaymentTransaction refundTransaction);

    default void publishPaymentCompleted(Payment payment) {
        publishPaymentCompleted(payment, null);
    }

    default void publishPaymentFailed(Payment payment) {
        publishPaymentFailed(payment, null, null);
    }
}
