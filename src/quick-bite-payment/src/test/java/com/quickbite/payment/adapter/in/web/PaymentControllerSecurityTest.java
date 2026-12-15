package com.quickbite.payment.adapter.in.web;

import com.quickbite.payment.application.port.in.AdminPaymentUseCase;
import com.quickbite.payment.application.port.in.ProcessPaymentUseCase;
import com.quickbite.payment.application.port.in.QueryPaymentHistoryUseCase;
import com.quickbite.payment.application.port.out.query.TransactionHistoryPage;
import com.quickbite.payment.application.port.out.query.TransactionSummary;
import com.quickbite.payment.config.GlobalResponseBodyAdvice;
import com.quickbite.payment.config.SecurityConfig;
import com.quickbite.payment.config.SecurityContextHelper;
import com.quickbite.payment.config.SecurityJwtProperties;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import com.quickbite.payment.domain.model.PaymentStatus;
import com.quickbite.payment.exception.GlobalExceptionHandler;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.List;
import java.util.UUID;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.security.core.authority.SimpleGrantedAuthority;
import org.springframework.security.oauth2.jwt.JwtDecoder;
import org.springframework.test.context.TestPropertySource;
import org.springframework.test.web.servlet.MockMvc;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.ArgumentMatchers.eq;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.security.test.web.servlet.request.SecurityMockMvcRequestPostProcessors.jwt;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = {PaymentController.class, AdminPaymentController.class})
@Import({
    SecurityConfig.class,
    SecurityJwtProperties.class,
    SecurityContextHelper.class,
    GlobalResponseBodyAdvice.class,
    GlobalExceptionHandler.class
})
@TestPropertySource(properties = {
    "app.security.jwt.jwk-set-uri=http://localhost:44391/.well-known/jwks",
    "app.security.jwt.issuers=http://localhost:44391",
    "app.security.jwt.allowed-client-ids=quickbite_web,QuickBite_Portal"
})
class PaymentControllerSecurityTest {

    @Autowired
    private MockMvc mockMvc;

    @MockBean
    private ProcessPaymentUseCase processPaymentUseCase;

    @MockBean
    private QueryPaymentHistoryUseCase queryPaymentHistoryUseCase;

    @MockBean
    private AdminPaymentUseCase adminPaymentUseCase;

    @MockBean
    private JwtDecoder jwtDecoder;

    @Test
    void getMyTransactions_WithoutJwt_ShouldReturn401() throws Exception {
        mockMvc.perform(get("/api/payments/my-transactions"))
                .andExpect(status().isUnauthorized())
                .andExpect(jsonPath("$.success").value(false))
                .andExpect(jsonPath("$.statusCode").value(401));
    }

    @Test
    void getMyTransactions_WithValidJwt_ShouldQueryScopedToJwtSub() throws Exception {
        UUID customerId = UUID.randomUUID();
        TransactionHistoryPage emptyPage = new TransactionHistoryPage(
                List.of(), 1, 10, 0L, 0, TransactionSummary.empty());

        when(queryPaymentHistoryUseCase.getCustomerTransactions(eq(customerId), any(), eq(1), eq(10)))
                .thenReturn(emptyPage);

        mockMvc.perform(get("/api/payments/my-transactions")
                        .with(jwt()
                                .jwt(j -> j.subject(customerId.toString()))
                                .authorities(new SimpleGrantedAuthority("ROLE_CUSTOMER"))))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.success").value(true))
                .andExpect(jsonPath("$.data.meta.page").value(1));

        verify(queryPaymentHistoryUseCase).getCustomerTransactions(eq(customerId), any(), eq(1), eq(10));
    }

    @Test
    void getPaymentByOrderId_WhenCallerIsDifferentCustomer_ShouldReturn403() throws Exception {
        UUID ownerId = UUID.randomUUID();
        UUID attackerId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();

        Payment payment = Payment.builder()
                .id(UUID.randomUUID())
                .orderId(orderId)
                .customerId(ownerId)
                .amount(BigDecimal.valueOf(50000))
                .status(PaymentStatus.PENDING)
                .method(PaymentMethod.MOCK_PAYMENT)
                .createdAt(LocalDateTime.now())
                .build();

        when(processPaymentUseCase.getPaymentByOrderId(orderId)).thenReturn(payment);

        mockMvc.perform(get("/api/payments/order/" + orderId)
                        .with(jwt()
                                .jwt(j -> j.subject(attackerId.toString()))
                                .authorities(new SimpleGrantedAuthority("ROLE_CUSTOMER"))))
                .andExpect(status().isForbidden())
                .andExpect(jsonPath("$.success").value(false))
                .andExpect(jsonPath("$.statusCode").value(403));
    }

    @Test
    void processMockPayment_WhenCallerIsDifferentCustomer_ShouldReturn403() throws Exception {
        UUID ownerId = UUID.randomUUID();
        UUID attackerId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();

        Payment payment = Payment.builder()
                .id(paymentId)
                .orderId(UUID.randomUUID())
                .customerId(ownerId)
                .amount(BigDecimal.valueOf(50000))
                .status(PaymentStatus.PENDING)
                .method(PaymentMethod.MOCK_PAYMENT)
                .createdAt(LocalDateTime.now())
                .build();

        when(processPaymentUseCase.getPaymentById(paymentId)).thenReturn(payment);

        mockMvc.perform(post("/api/payments/" + paymentId + "/mock-process")
                        .with(jwt()
                                .jwt(j -> j.subject(attackerId.toString()))
                                .authorities(new SimpleGrantedAuthority("ROLE_CUSTOMER")))
                        .contentType(MediaType.APPLICATION_JSON)
                        .content("{\"success\":true}"))
                .andExpect(status().isForbidden());
    }

    @Test
    void getAdminTransactions_WithCustomerRole_ShouldReturn403_WithAdminRole_ShouldReturn200() throws Exception {
        UUID customerId = UUID.randomUUID();
        UUID adminId = UUID.randomUUID();
        TransactionHistoryPage emptyPage = new TransactionHistoryPage(
                List.of(), 1, 20, 0L, 0, null);

        when(queryPaymentHistoryUseCase.getAdminTransactions(any(), eq(1), eq(20)))
                .thenReturn(emptyPage);

        mockMvc.perform(get("/api/payments/admin/transactions")
                        .with(jwt()
                                .jwt(j -> j.subject(customerId.toString()))
                                .authorities(new SimpleGrantedAuthority("ROLE_CUSTOMER"))))
                .andExpect(status().isForbidden());

        mockMvc.perform(get("/api/payments/admin/transactions")
                        .with(jwt()
                                .jwt(j -> j.subject(adminId.toString()))
                                .authorities(new SimpleGrantedAuthority("ROLE_ADMIN"))))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.success").value(true));
    }
}
