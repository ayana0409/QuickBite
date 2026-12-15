package com.quickbite.payment.application.dto;

import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * Event Transfer Object published when a Refund is confirmed by the provider.
 * Maps to PaymentRefundedEto in Order Service.
 */
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class PaymentRefundedEto {
    private UUID eventId;
    private String eventType;
    private UUID orderId;
    private UUID paymentId;
    private String refundTransactionId;
    private String providerRefundTransactionId;
    private String paymentMethod;
    private BigDecimal refundedAmount;
    private String currency;
    private String reason;
    private UUID correlationId;
    private LocalDateTime occurredAt;
}
