package com.quickbite.payment.adapter.in.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.quickbite.payment.adapter.out.persistence.PaymentInboxEntity;
import com.quickbite.payment.adapter.out.persistence.SpringDataPaymentInboxRepository;
import com.quickbite.payment.application.port.in.CreatePaymentCommand;
import com.quickbite.payment.application.port.in.ProcessPaymentUseCase;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentMethod;
import java.math.BigDecimal;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.context.annotation.Lazy;
import org.springframework.dao.DataIntegrityViolationException;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.kafka.support.KafkaHeaders;
import org.springframework.messaging.handler.annotation.Header;
import org.springframework.stereotype.Component;

/**
 * Adapter consuming events from Order Service via Kafka.
 * Implements Inbox pattern with DB unique constraint guard to guarantee idempotency across instances.
 */
@Slf4j
@Component
@Lazy(false)
@RequiredArgsConstructor
public class PaymentEventConsumer {

    private final ProcessPaymentUseCase processPaymentUseCase;
    private final SpringDataPaymentInboxRepository inboxRepository;
    private final ObjectMapper objectMapper;

    @KafkaListener(
            topics = "${app.kafka.topics.listen:order-events}",
            groupId = "${spring.kafka.consumer.group-id:payment-service-group}")
    public void consumeOrderEvent(
            String message,
            @Header(name = KafkaHeaders.RECEIVED_KEY, required = false) String kafkaKey) {
        log.info("Received Kafka message from order-events topic (key={}): {}", kafkaKey, message);
        try {
            JsonNode root = objectMapper.readTree(message);

            String jsonEventType = root.hasNonNull("eventType") ? root.get("eventType").asText() : "";
            String eventType = !jsonEventType.isBlank()
                    ? jsonEventType.trim()
                    : (kafkaKey != null ? kafkaKey.trim() : "");
            UUID eventId = resolveEventId(root, eventType);

            // Fast Inbox check before executing business logic
            if (inboxRepository.existsByEventId(eventId)) {
                log.info("Duplicate event detected in Inbox. Skipping processing for eventId: {}", eventId);
                return;
            }

            // 1. Handle order.cancelled
            boolean isCancelled = "order.cancelled".equalsIgnoreCase(eventType)
                    || (eventType.isEmpty() && root.has("reason") && !root.has("totalAmount") && !root.has("amount") && !root.has("refundAmount"));

            if (isCancelled) {
                if (root.hasNonNull("orderId")) {
                    UUID orderId = UUID.fromString(root.get("orderId").asText());
                    String reason = root.hasNonNull("reason") ? root.get("reason").asText() : "Order cancelled by user";
                    processPaymentUseCase.cancelPaymentByOrderId(orderId, reason);
                    saveInboxRecordSafely(eventId, "order.cancelled");
                    log.info("Processed order.cancelled for OrderId: {}", orderId);
                }
                return;
            }

            // 2. Handle order.refund-requested (and legacy order.refunded)
            boolean isRefundRequested = "order.refund-requested".equalsIgnoreCase(eventType)
                    || "order.refunded".equalsIgnoreCase(eventType)
                    || (eventType.isEmpty() && root.hasNonNull("refundAmount"));

            if (isRefundRequested) {
                if (root.hasNonNull("orderId")) {
                    UUID orderId = UUID.fromString(root.get("orderId").asText());
                    String reason = root.hasNonNull("reason") ? root.get("reason").asText() : "Order refund requested";
                    processPaymentUseCase.refundPaymentByOrderId(orderId, reason);
                    String resolvedEventName = eventType.isEmpty() ? "order.refund-requested" : eventType.toLowerCase();
                    saveInboxRecordSafely(eventId, resolvedEventName);
                    log.info("Processed {} for OrderId: {}", resolvedEventName, orderId);
                }
                return;
            }

            // 3. Handle order.waiting-payment
            if (("order.waiting-payment".equalsIgnoreCase(eventType) || eventType.isEmpty())
                    && root.hasNonNull("orderId")
                    && (root.hasNonNull("totalAmount") || root.hasNonNull("amount"))) {
                UUID orderId = UUID.fromString(root.get("orderId").asText());
                String orderCode = root.hasNonNull("orderCode") ? root.get("orderCode").asText() : null;
                UUID customerId = root.hasNonNull("customerId")
                        ? UUID.fromString(root.get("customerId").asText())
                        : UUID.randomUUID();
                UUID correlationId = root.hasNonNull("correlationId")
                        ? UUID.fromString(root.get("correlationId").asText())
                        : orderId;
                BigDecimal amount = root.hasNonNull("totalAmount")
                        ? new BigDecimal(root.get("totalAmount").asText())
                        : new BigDecimal(root.get("amount").asText());
                String currency = root.hasNonNull("currency") ? root.get("currency").asText() : "VND";

                PaymentMethod method = parsePaymentMethod(root);

                CreatePaymentCommand command = CreatePaymentCommand.builder()
                        .orderId(orderId)
                        .orderCode(orderCode)
                        .customerId(customerId)
                        .amount(amount)
                        .currency(currency)
                        .correlationId(correlationId)
                        .method(method)
                        .build();

                Payment createdPayment = processPaymentUseCase.createPayment(command);
                saveInboxRecordSafely(eventId, "order.waiting-payment");
                log.info("Processed order.waiting-payment for OrderId={}, PaymentId={}, Method={}, Status={}",
                        orderId, createdPayment.getId(), createdPayment.getMethod(), createdPayment.getStatus());
            } else {
                log.debug("Ignored Kafka event on order-events: {}", eventType);
            }
        } catch (Exception e) {
            log.error("Error processing incoming Kafka order event: {}", message, e);
        }
    }

    private UUID resolveEventId(JsonNode root, String eventType) {
        if (root.hasNonNull("eventId")) {
            return UUID.fromString(root.get("eventId").asText());
        }
        if (root.hasNonNull("orderId")) {
            return UUID.nameUUIDFromBytes(("ORDER_PAYMENT_" + eventType + "_" + root.get("orderId").asText()).getBytes());
        }
        return UUID.randomUUID();
    }

    private PaymentMethod parsePaymentMethod(JsonNode root) {
        if (!root.hasNonNull("paymentMethod")) {
            return PaymentMethod.MOCK_PAYMENT;
        }
        String raw = root.get("paymentMethod").asText().trim().toUpperCase();
        if ("WALLET".equals(raw)) {
            return PaymentMethod.WALLET;
        }
        if ("MOCK_PAYMENT".equals(raw) || "MOCKPAYMENT".equals(raw)) {
            return PaymentMethod.MOCK_PAYMENT;
        }
        try {
            return PaymentMethod.valueOf(raw);
        } catch (IllegalArgumentException ex) {
            return PaymentMethod.MOCK_PAYMENT;
        }
    }

    private void saveInboxRecordSafely(UUID eventId, String eventType) {
        try {
            PaymentInboxEntity inboxRecord = PaymentInboxEntity.builder()
                    .id(UUID.randomUUID())
                    .eventId(eventId)
                    .eventType(eventType)
                    .processedAt(LocalDateTime.now())
                    .build();
            inboxRepository.saveAndFlush(inboxRecord);
        } catch (DataIntegrityViolationException ex) {
            log.info("Inbox record already exists for eventId={}, skipping duplicate insert.", eventId);
        }
    }
}
