package com.quickbite.payment.adapter.in.web;

import com.quickbite.payment.adapter.in.web.dto.PaymentResponseDto;
import com.quickbite.payment.adapter.in.web.dto.TransactionHistoryResponseDto;
import com.quickbite.payment.application.port.in.AdminPaymentUseCase;
import com.quickbite.payment.application.port.in.QueryPaymentHistoryUseCase;
import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import io.swagger.v3.oas.annotations.Operation;
import io.swagger.v3.oas.annotations.tags.Tag;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import org.springframework.format.annotation.DateTimeFormat;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

/**
 * Administrative REST controller for system-wide payment ledger inspection and manual refund retries.
 */
@RestController
@RequestMapping({"/api/payments/admin", "/v1/payments/admin", "/payments/admin"})
@RequiredArgsConstructor
@Tag(name = "Admin Payment Management", description = "Admin endpoints for payment reconciliation and refund retry")
public class AdminPaymentController {

    private final QueryPaymentHistoryUseCase queryPaymentHistoryUseCase;
    private final AdminPaymentUseCase adminPaymentUseCase;

    @GetMapping("/transactions")
    @Operation(summary = "Query system-wide payment transactions with filters (Admin only)")
    public ResponseEntity<TransactionHistoryResponseDto> getAdminTransactions(
            @RequestParam(defaultValue = "1") int page,
            @RequestParam(defaultValue = "20") int limit,
            @RequestParam(required = false) UUID customerId,
            @RequestParam(required = false) UUID orderId,
            @RequestParam(required = false) PaymentTransactionType type,
            @RequestParam(required = false) PaymentMethod method,
            @RequestParam(required = false) PaymentTransactionStatus status,
            @RequestParam(required = false) String search,
            @RequestParam(required = false) @DateTimeFormat(iso = DateTimeFormat.ISO.DATE_TIME) LocalDateTime fromDate,
            @RequestParam(required = false) @DateTimeFormat(iso = DateTimeFormat.ISO.DATE_TIME) LocalDateTime toDate) {

        TransactionHistoryFilter filter = TransactionHistoryFilter.builder()
                .customerId(customerId)
                .orderId(orderId)
                .type(type)
                .method(method)
                .status(status)
                .search(search)
                .fromDate(fromDate)
                .toDate(toDate)
                .build();

        TransactionHistoryPage result = queryPaymentHistoryUseCase.getAdminTransactions(filter, page, limit);
        return ResponseEntity.ok(TransactionHistoryResponseDto.fromPage(result));
    }

    @PostMapping("/transactions/{transactionId}/retry-refund")
    @Operation(summary = "Manually retry a failed REFUND transaction using its original Idempotency-Key")
    public ResponseEntity<PaymentResponseDto> retryFailedRefund(@PathVariable UUID transactionId) {
        Payment payment = adminPaymentUseCase.retryFailedRefund(transactionId);
        return ResponseEntity.ok(PaymentResponseDto.fromDomain(payment));
    }
}
