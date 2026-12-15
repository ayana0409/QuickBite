package com.quickbite.payment.adapter.in.web.dto;

import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import com.quickbite.payment.domain.model.PaymentTransaction;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.List;
import java.util.UUID;
import lombok.Builder;
import lombok.Data;

/**
 * Data Transfer Object for Payment HTTP responses.
 */
@Data
@Builder
public class PaymentResponseDto {
    private UUID id;
    private UUID orderId;
    private String orderCode;
    private UUID customerId;
    private BigDecimal amount;
    private String currency;
    private BigDecimal refundedAmount;
    private PaymentStatus status;
    private PaymentMethod method;
    private String transactionId;
    private String paymentUrl;
    private String failureReason;
    private LocalDateTime createdAt;
    private LocalDateTime updatedAt;
    private List<PaymentTransactionResponseDto> transactions;

    public static PaymentResponseDto fromDomain(Payment domain) {
        return fromDomain(domain, null);
    }

    public static PaymentResponseDto fromDomain(Payment domain, List<PaymentTransaction> transactions) {
        return PaymentResponseDto.builder()
                .id(domain.getId())
                .orderId(domain.getOrderId())
                .orderCode(domain.getOrderCode())
                .customerId(domain.getCustomerId())
                .amount(domain.getAmount())
                .currency(domain.getCurrency())
                .refundedAmount(domain.getRefundedAmount())
                .status(domain.getStatus())
                .method(domain.getMethod())
                .transactionId(domain.getTransactionId())
                .paymentUrl(domain.getPaymentUrl())
                .failureReason(domain.getFailureReason())
                .createdAt(domain.getCreatedAt())
                .updatedAt(domain.getUpdatedAt())
                .transactions(transactions != null
                        ? transactions.stream().map(PaymentTransactionResponseDto::fromDomain).toList()
                        : null)
                .build();
    }
}
