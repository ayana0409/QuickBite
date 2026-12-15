package com.quickbite.payment.adapter.in.messaging;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.ArgumentMatchers.eq;
import static org.mockito.Mockito.never;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.quickbite.payment.adapter.out.persistence.PaymentInboxEntity;
import com.quickbite.payment.adapter.out.persistence.SpringDataPaymentInboxRepository;
import com.quickbite.payment.application.port.in.ProcessPaymentUseCase;
import java.util.UUID;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.extension.ExtendWith;
import org.mockito.Mock;
import org.mockito.junit.jupiter.MockitoExtension;

@ExtendWith(MockitoExtension.class)
class PaymentEventConsumerTest {

    @Mock
    private ProcessPaymentUseCase processPaymentUseCase;

    @Mock
    private SpringDataPaymentInboxRepository inboxRepository;

    private PaymentEventConsumer consumer;

    @BeforeEach
    void setUp() {
        consumer = new PaymentEventConsumer(
                processPaymentUseCase,
                inboxRepository,
                new ObjectMapper());
    }

    @Test
    void consumeOrderEvent_shouldHandleRefundRequestedViaKafkaKey() {
        UUID eventId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        String payload = """
                {
                  "eventId": "%s",
                  "orderId": "%s",
                  "orderCode": "QB-20261215-001",
                  "refundAmount": 22000.00,
                  "paymentMethod": "WALLET",
                  "reason": "Missing item"
                }
                """.formatted(eventId, orderId);

        when(inboxRepository.existsByEventId(eventId)).thenReturn(false);

        consumer.consumeOrderEvent(payload, "order.refund-requested");

        verify(processPaymentUseCase).refundPaymentByOrderId(eq(orderId), eq("Missing item"));
        verify(inboxRepository).saveAndFlush(any(PaymentInboxEntity.class));
    }

    @Test
    void consumeOrderEvent_shouldHandleRefundRequestedViaRefundAmountFallback() {
        UUID eventId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        String payload = """
                {
                  "eventId": "%s",
                  "orderId": "%s",
                  "refundAmount": 15000.00,
                  "reason": "Automated refund reconciliation retry"
                }
                """.formatted(eventId, orderId);

        when(inboxRepository.existsByEventId(eventId)).thenReturn(false);

        consumer.consumeOrderEvent(payload, null);

        verify(processPaymentUseCase).refundPaymentByOrderId(eq(orderId), eq("Automated refund reconciliation retry"));
        verify(inboxRepository).saveAndFlush(any(PaymentInboxEntity.class));
    }

    @Test
    void consumeOrderEvent_shouldSkipDuplicateEventInInbox() {
        UUID eventId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        String payload = """
                {
                  "eventId": "%s",
                  "orderId": "%s",
                  "refundAmount": 22000.00,
                  "reason": "Duplicate"
                }
                """.formatted(eventId, orderId);

        when(inboxRepository.existsByEventId(eventId)).thenReturn(true);

        consumer.consumeOrderEvent(payload, "order.refund-requested");

        verifyNoInteractions(processPaymentUseCase);
        verify(inboxRepository, never()).saveAndFlush(any());
    }
}
