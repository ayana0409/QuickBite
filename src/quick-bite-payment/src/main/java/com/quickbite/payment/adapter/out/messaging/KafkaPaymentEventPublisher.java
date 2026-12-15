package com.quickbite.payment.adapter.out.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.quickbite.payment.adapter.out.persistence.PaymentOutboxEntity;
import com.quickbite.payment.adapter.out.persistence.SpringDataPaymentOutboxRepository;
import com.quickbite.payment.application.dto.PaymentCompletedEto;
import com.quickbite.payment.application.dto.PaymentFailedEto;
import com.quickbite.payment.application.dto.PaymentRefundFailedEto;
import com.quickbite.payment.application.dto.PaymentRefundedEto;
import com.quickbite.payment.application.port.out.PaymentEventPublisherPort;
import com.quickbite.payment.domain.model.Payment;
import com.quickbite.payment.domain.model.PaymentTransaction;
import java.time.LocalDateTime;
import java.util.UUID;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Component;

/**
 * Outbox implementation of PaymentEventPublisherPort.
 * Saves outbox messages to Database in the same transaction as Payment/Ledger updates.
 */
@Slf4j
@Component
@RequiredArgsConstructor
public class KafkaPaymentEventPublisher implements PaymentEventPublisherPort {

    private final SpringDataPaymentOutboxRepository outboxRepository;
    private final ObjectMapper objectMapper;

    @Override
    public void publishPaymentCompleted(Payment payment, PaymentTransaction transaction) {
        UUID eventId = UUID.randomUUID();
        UUID correlationId = payment.getCorrelationId() != null ? payment.getCorrelationId() : payment.getOrderId();
        String txId = transaction != null ? transaction.getId().toString() : payment.getTransactionId();
        String providerTxId = transaction != null && transaction.getProviderTransactionId() != null
                ? transaction.getProviderTransactionId()
                : payment.getTransactionId();

        PaymentCompletedEto eto = PaymentCompletedEto.builder()
                .eventId(eventId)
                .paymentId(payment.getId())
                .orderId(payment.getOrderId())
                .customerId(payment.getCustomerId())
                .amount(payment.getAmount())
                .paymentMethod(payment.getMethod() != null ? payment.getMethod().name() : null)
                .transactionId(txId)
                .providerTransactionId(providerTxId)
                .eventType("payment.authorized")
                .correlationId(correlationId)
                .occurredAt(LocalDateTime.now())
                .build();

        saveOutboxMessage(eventId, "payment.authorized", payment.getOrderId().toString(), eto);
        log.info("Saved payment.authorized to Outbox for paymentId={}, orderId={}", payment.getId(), payment.getOrderId());
    }

    @Override
    public void publishPaymentFailed(Payment payment, PaymentTransaction transaction, String errorCode) {
        UUID eventId = UUID.randomUUID();
        UUID correlationId = payment.getCorrelationId() != null ? payment.getCorrelationId() : payment.getOrderId();
        String resolvedCode = errorCode != null
                ? errorCode
                : (transaction != null ? transaction.getGatewayResponseCode() : null);

        PaymentFailedEto eto = PaymentFailedEto.builder()
                .eventId(eventId)
                .paymentId(payment.getId())
                .orderId(payment.getOrderId())
                .customerId(payment.getCustomerId())
                .amount(payment.getAmount())
                .paymentMethod(payment.getMethod() != null ? payment.getMethod().name() : null)
                .errorCode(resolvedCode)
                .reason(payment.getFailureReason())
                .eventType("payment.failed")
                .correlationId(correlationId)
                .occurredAt(LocalDateTime.now())
                .build();

        saveOutboxMessage(eventId, "payment.failed", payment.getOrderId().toString(), eto);
        log.info("Saved payment.failed to Outbox for paymentId={}, orderId={}", payment.getId(), payment.getOrderId());
    }

    @Override
    public void publishPaymentRefunded(Payment payment, PaymentTransaction refundTransaction) {
        UUID eventId = UUID.randomUUID();
        UUID correlationId = payment.getCorrelationId() != null ? payment.getCorrelationId() : payment.getOrderId();

        PaymentRefundedEto eto = PaymentRefundedEto.builder()
                .eventId(eventId)
                .eventType("payment.refunded")
                .orderId(payment.getOrderId())
                .paymentId(payment.getId())
                .refundTransactionId(refundTransaction != null ? refundTransaction.getId().toString() : null)
                .providerRefundTransactionId(refundTransaction != null ? refundTransaction.getProviderTransactionId() : null)
                .paymentMethod(payment.getMethod() != null ? payment.getMethod().name() : null)
                .refundedAmount(refundTransaction != null ? refundTransaction.getAmount() : payment.getRefundedAmount())
                .currency(payment.getCurrency() != null ? payment.getCurrency() : "VND")
                .reason(payment.getFailureReason())
                .correlationId(correlationId)
                .occurredAt(LocalDateTime.now())
                .build();

        saveOutboxMessage(eventId, "payment.refunded", payment.getOrderId().toString(), eto);
        log.info("Saved payment.refunded to Outbox for paymentId={}, orderId={}", payment.getId(), payment.getOrderId());
    }

    @Override
    public void publishPaymentRefundFailed(Payment payment, PaymentTransaction refundTransaction) {
        UUID eventId = UUID.randomUUID();
        UUID correlationId = payment.getCorrelationId() != null ? payment.getCorrelationId() : payment.getOrderId();

        PaymentRefundFailedEto eto = PaymentRefundFailedEto.builder()
                .eventId(eventId)
                .eventType("payment.refund-failed")
                .orderId(payment.getOrderId())
                .paymentId(payment.getId())
                .refundTransactionId(refundTransaction != null ? refundTransaction.getId().toString() : null)
                .paymentMethod(payment.getMethod() != null ? payment.getMethod().name() : null)
                .errorCode(refundTransaction != null ? refundTransaction.getGatewayResponseCode() : null)
                .reason(refundTransaction != null ? refundTransaction.getFailureReason() : payment.getFailureReason())
                .correlationId(correlationId)
                .occurredAt(LocalDateTime.now())
                .build();

        saveOutboxMessage(eventId, "payment.refund-failed", payment.getOrderId().toString(), eto);
        log.info("Saved payment.refund-failed to Outbox for paymentId={}, orderId={}", payment.getId(), payment.getOrderId());
    }

    private void saveOutboxMessage(UUID eventId, String eventType, String messageKey, Object payloadObject) {
        try {
            String jsonPayload = objectMapper.writeValueAsString(payloadObject);
            PaymentOutboxEntity outboxMessage = PaymentOutboxEntity.builder()
                    .id(UUID.randomUUID())
                    .eventId(eventId)
                    .eventType(eventType)
                    .messageKey(messageKey)
                    .payload(jsonPayload)
                    .status("PENDING")
                    .retryCount(0)
                    .maxRetries(10)
                    .createdAt(LocalDateTime.now())
                    .build();
            outboxRepository.save(outboxMessage);
        } catch (Exception e) {
            throw new IllegalStateException("Failed to serialize and persist Outbox event " + eventType, e);
        }
    }
}
