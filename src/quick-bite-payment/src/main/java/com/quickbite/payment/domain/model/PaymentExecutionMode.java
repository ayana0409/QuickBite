package com.quickbite.payment.domain.model;

/**
 * Execution model supported by a payment provider adapter.
 */
public enum PaymentExecutionMode {
    /**
     * Requires redirecting customer to an interactive page or gateway (Mock Sandbox, VNPay, MoMo).
     */
    REDIRECT_INTERACTIVE,

    /**
     * Executed directly server-to-server upon Kafka event (Identity Account Wallet).
     */
    SERVER_TO_SERVER_SYNC,

    /**
     * Initiated asynchronously; final result arrives via signed bank webhook.
     */
    ASYNC_WEBHOOK
}
