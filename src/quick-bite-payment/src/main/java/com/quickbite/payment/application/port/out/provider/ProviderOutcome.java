package com.quickbite.payment.application.port.out.provider;

/**
 * Standardized outcome returned by any payment or refund provider adapter.
 */
public enum ProviderOutcome {
    /**
     * Waiting for asynchronous user or bank webhook completion (e.g., Mock Sandbox, VNPay redirect).
     */
    PENDING,

    /**
     * Operation confirmed as succeeded by the provider.
     */
    SUCCEEDED,

    /**
     * Rejected permanently due to business/validation error (e.g., insufficient balance, frozen wallet).
     */
    PERMANENT_FAILURE,

    /**
     * Failed due to transient network, timeout, or 5xx error; safe to retry with the same Idempotency-Key.
     */
    RETRYABLE_ERROR
}
