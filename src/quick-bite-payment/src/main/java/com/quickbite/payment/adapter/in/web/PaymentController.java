package com.quickbite.payment.adapter.in.web;

import com.quickbite.payment.adapter.in.web.dto.MockPaymentRequestDto;
import com.quickbite.payment.adapter.in.web.dto.PaymentResponseDto;
import com.quickbite.payment.adapter.in.web.dto.PaymentTransactionResponseDto;
import com.quickbite.payment.adapter.in.web.dto.TransactionHistoryResponseDto;
import com.quickbite.payment.application.port.in.CreatePaymentCommand;
import com.quickbite.payment.application.port.in.ProcessPaymentUseCase;
import com.quickbite.payment.application.port.in.QueryPaymentHistoryUseCase;
import com.quickbite.payment.application.port.out.query.TransactionHistoryFilter;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.config.AuthenticatedUser;
import com.quickbite.payment.config.SecurityContextHelper;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentTransaction;
import com.quickbite.payment.domain.model.PaymentTransactionStatus;
import com.quickbite.payment.domain.model.PaymentTransactionType;
import io.swagger.v3.oas.annotations.Operation;
import io.swagger.v3.oas.annotations.tags.Tag;
import jakarta.validation.Valid;
import java.time.LocalDateTime;
import java.util.List;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import org.springframework.format.annotation.DateTimeFormat;
import org.springframework.http.ResponseEntity;
import org.springframework.security.access.AccessDeniedException;
import org.springframework.web.bind.annotation.*;

/**
 * REST controller for Payment operations, Mock Gateway simulation, and customer transaction history.
 */
@RestController
@RequestMapping({"/api/payments", "/v1/payments", "/payments"})
@RequiredArgsConstructor
@Tag(name = "Payment Management", description = "Endpoints for handling payment processing and transaction history")
public class PaymentController {

    private final ProcessPaymentUseCase processPaymentUseCase;
    private final QueryPaymentHistoryUseCase queryPaymentHistoryUseCase;
    private final SecurityContextHelper securityContextHelper;

    @PostMapping
    @Operation(summary = "Create a payment session (Admin only)")
    public ResponseEntity<PaymentResponseDto> createPayment(@Valid @RequestBody CreatePaymentCommand command) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        if (!user.isAdmin()) {
            throw new AccessDeniedException("Only administrators can manually create payment sessions.");
        }
        Payment payment = processPaymentUseCase.createPayment(command);
        return ResponseEntity.ok(PaymentResponseDto.fromDomain(payment));
    }

    @GetMapping("/my-transactions")
    @Operation(summary = "Get paginated payment and refund history for the authenticated customer")
    public ResponseEntity<TransactionHistoryResponseDto> getMyTransactions(
            @RequestParam(defaultValue = "1") int page,
            @RequestParam(defaultValue = "10") int limit,
            @RequestParam(required = false) PaymentTransactionType type,
            @RequestParam(required = false) PaymentMethod method,
            @RequestParam(required = false) PaymentTransactionStatus status,
            @RequestParam(required = false) String search,
            @RequestParam(required = false) @DateTimeFormat(iso = DateTimeFormat.ISO.DATE_TIME) LocalDateTime fromDate,
            @RequestParam(required = false) @DateTimeFormat(iso = DateTimeFormat.ISO.DATE_TIME) LocalDateTime toDate) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();

        TransactionHistoryFilter filter = TransactionHistoryFilter.builder()
                .customerId(user.userId())
                .type(type)
                .method(method)
                .status(status)
                .search(search)
                .fromDate(fromDate)
                .toDate(toDate)
                .build();

        TransactionHistoryPage result = queryPaymentHistoryUseCase.getCustomerTransactions(
                user.userId(), filter, page, limit);
        return ResponseEntity.ok(TransactionHistoryResponseDto.fromPage(result));
    }

    @GetMapping("/my-transactions/{transactionId}")
    @Operation(summary = "Get receipt details for a specific transaction owned by the authenticated customer")
    public ResponseEntity<PaymentTransactionResponseDto> getMyTransactionDetail(@PathVariable UUID transactionId) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        PaymentTransaction tx = queryPaymentHistoryUseCase.getCustomerTransactionDetail(user.userId(), transactionId);
        return ResponseEntity.ok(PaymentTransactionResponseDto.fromDomain(tx));
    }

    @GetMapping("/{id}")
    @Operation(summary = "Get payment by ID")
    public ResponseEntity<PaymentResponseDto> getPaymentById(@PathVariable UUID id) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        Payment payment = processPaymentUseCase.getPaymentById(id);
        enforceOwnershipOrAdmin(user, payment);
        return ResponseEntity.ok(PaymentResponseDto.fromDomain(payment));
    }

    @GetMapping("/order/{orderId}")
    @Operation(summary = "Get payment and its ledger transactions by Order ID")
    public ResponseEntity<PaymentResponseDto> getPaymentByOrderId(@PathVariable UUID orderId) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        Payment payment = processPaymentUseCase.getPaymentByOrderId(orderId);
        enforceOwnershipOrAdmin(user, payment);
        List<PaymentTransaction> transactions = queryPaymentHistoryUseCase.getTransactionsByPaymentId(payment.getId());
        return ResponseEntity.ok(PaymentResponseDto.fromDomain(payment, transactions));
    }

    @PostMapping("/batch")
    @Operation(summary = "Get payments by list of Order IDs")
    public ResponseEntity<List<PaymentResponseDto>> getPaymentsByOrderIds(@RequestBody List<UUID> orderIds) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        List<Payment> payments = processPaymentUseCase.getPaymentsByOrderIds(orderIds);
        if (!user.isMerchantOrAdmin()) {
            payments = payments.stream()
                    .filter(p -> user.userId().equals(p.getCustomerId()))
                    .toList();
        }
        return ResponseEntity.ok(payments.stream().map(PaymentResponseDto::fromDomain).toList());
    }

    @PostMapping("/{id}/mock-process")
    @Operation(summary = "Simulate payment result (Success or Fail) from Sandbox UI")
    public ResponseEntity<PaymentResponseDto> processMockPayment(
            @PathVariable UUID id,
            @Valid @RequestBody MockPaymentRequestDto request) {
        AuthenticatedUser user = securityContextHelper.requireAuthenticatedUser();
        Payment existing = processPaymentUseCase.getPaymentById(id);
        enforceOwnershipOrAdmin(user, existing);
        Payment payment = processPaymentUseCase.processMockPayment(id, request.getSuccess(), request.getFailureReason());
        return ResponseEntity.ok(PaymentResponseDto.fromDomain(payment));
    }

    private void enforceOwnershipOrAdmin(AuthenticatedUser user, Payment payment) {
        if (user.isAdmin()) {
            return;
        }
        if (payment.getCustomerId() == null || !user.userId().equals(payment.getCustomerId())) {
            throw new AccessDeniedException("You do not have permission to access this payment.");
        }
    }
}
