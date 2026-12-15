package com.quickbite.payment.adapter.in.web.dto;

import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.Builder;
import lombok.Data;

/**
 * HTTP DTO representing an immutable payment or refund ledger entry.
 */
@Data
@Builder
public class PaymentTransactionResponseDto {
    private UUID id;
    private UUID paymentId;
    private UUID orderId;
    private String orderCode;
    private UUID customerId;
    private PaymentTransactionType type;
    private PaymentMethod method;
    private BigDecimal amount;
    private String currency;
    private PaymentTransactionStatus status;
    private String providerName;
    private String providerTransactionId;
    private UUID originalTransactionId;
    private String gatewayResponseCode;
    private String failureReason;
    private int retryCount;
    private LocalDateTime createdAt;
    private LocalDateTime completedAt;

    public static PaymentTransactionResponseDto fromDomain(PaymentTransaction tx) {
        return PaymentTransactionResponseDto.builder()
                .id(tx.getId())
                .paymentId(tx.getPaymentId())
                .orderId(tx.getOrderId())
                .orderCode(tx.getOrderCode())
                .customerId(tx.getCustomerId())
                .type(tx.getType())
                .method(tx.getMethod())
                .amount(tx.getAmount())
                .currency(tx.getCurrency())
                .status(tx.getStatus())
                .providerName(tx.getProviderName())
                .providerTransactionId(tx.getProviderTransactionId())
                .originalTransactionId(tx.getOriginalTransactionId())
                .gatewayResponseCode(tx.getGatewayResponseCode())
                .failureReason(tx.getFailureReason())
                .retryCount(tx.getRetryCount())
                .createdAt(tx.getCreatedAt())
                .completedAt(tx.getCompletedAt())
                .build();
    }
}
