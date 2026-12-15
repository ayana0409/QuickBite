package com.quickbite.payment.application.port.out.provider;

import java.math.BigDecimal;
import java.util.UUID;

public record ProviderChargeRequest(
        UUID paymentId,
        UUID transactionId,
        UUID orderId,
        String orderCode,
        UUID customerId,
        BigDecimal amount,
        String currency,
        String idempotencyKey
) {
}
