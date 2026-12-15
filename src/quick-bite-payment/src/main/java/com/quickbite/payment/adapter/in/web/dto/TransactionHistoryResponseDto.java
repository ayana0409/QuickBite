package com.quickbite.payment.adapter.in.web.dto;

import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.application.port.out.query.TransactionSummary;
import java.math.BigDecimal;
import java.util.List;
import lombok.Builder;
import lombok.Data;

/**
 * Paginated response DTO for customer and admin payment transaction history endpoints.
 */
@Data
@Builder
public class TransactionHistoryResponseDto {
    private List<PaymentTransactionResponseDto> items;
    private PageMeta meta;
    private SummaryDto summary;

    @Data
    @Builder
    public static class PageMeta {
        private int page;
        private int limit;
        private long total;
        private int totalPages;
    }

    @Data
    @Builder
    public static class SummaryDto {
        private BigDecimal totalPaidAmount;
        private BigDecimal totalRefundedAmount;
        private long successfulCount;
    }

    public static TransactionHistoryResponseDto fromPage(TransactionHistoryPage pageData) {
        TransactionSummary summary = pageData.summary();
        return TransactionHistoryResponseDto.builder()
                .items(pageData.items().stream().map(PaymentTransactionResponseDto::fromDomain).toList())
                .meta(PageMeta.builder()
                        .page(pageData.page())
                        .limit(pageData.limit())
                        .total(pageData.total())
                        .totalPages(pageData.totalPages())
                        .build())
                .summary(summary != null
                        ? SummaryDto.builder()
                                .totalPaidAmount(summary.totalPaidAmount())
                                .totalRefundedAmount(summary.totalRefundedAmount())
                                .successfulCount(summary.successfulCount())
                                .build()
                        : null)
                .build();
    }
}
