package com.quickbite.payment.application.port.out.provider;

import java.math.BigDecimal;
import java.util.UUID;

public record ProviderRefundRequest(
        UUID paymentId,
        UUID refundTransactionId,
        UUID orderId,
        String orderCode,
        UUID customerId,
        BigDecimal amount,
        String currency,
        String originalProviderTransactionId,
        String idempotencyKey,
        String reason
) {
}
