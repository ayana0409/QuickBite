package com.quickbite.payment.domain.model;

/**
 * Execution status of an individual payment or refund transaction attempt.
 */
public enum PaymentTransactionStatus {
    PENDING,
    PROCESSING,
    SUCCESS,
    FAILED,
    CANCELLED
}
