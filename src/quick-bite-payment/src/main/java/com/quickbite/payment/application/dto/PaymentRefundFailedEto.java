package com.quickbite.payment.application.dto;

import java.time.LocalDateTime;
import java.util.UUID;
import lombok.AllArgsConstructor;
import lombok.Builder;
import lombok.Data;
import lombok.NoArgsConstructor;

/**
 * Event Transfer Object published when a Refund permanently fails after retries or business rejection.
 * Maps to PaymentRefundFailedEto in Order Service.
 */
@Data
@Builder
@NoArgsConstructor
@AllArgsConstructor
public class PaymentRefundFailedEto {
    private UUID eventId;
    private String eventType;
    private UUID orderId;
    private UUID paymentId;
    private String refundTransactionId;
    private String paymentMethod;
    private String errorCode;
    private String reason;
    private UUID correlationId;
    private LocalDateTime occurredAt;
}
