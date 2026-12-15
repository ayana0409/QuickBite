package com.quickbite.payment.adapter.out.messaging;

import com.quickbite.payment.adapter.out.persistence.PaymentOutboxEntity;
import com.quickbite.payment.adapter.out.persistence.SpringDataPaymentOutboxRepository;
import java.time.LocalDateTime;
import java.util.List;
import java.util.concurrent.TimeUnit;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.context.annotation.Lazy;
import org.springframework.data.domain.PageRequest;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Transactional;

/**
 * Scheduler worker reading ready PENDING messages from payment_outbox_messages
 * and publishing them synchronously to Kafka with exponential backoff on failures.
 */
@Slf4j
@Component
@Lazy(false)
@RequiredArgsConstructor
public class PaymentOutboxScheduler {

    private static final long KAFKA_SEND_TIMEOUT_SECONDS = 10L;

    private final SpringDataPaymentOutboxRepository outboxRepository;
    private final KafkaTemplate<String, String> kafkaTemplate;

    @Value("${app.kafka.topics.publish:fulfillment-events}")
    private String topicName;

    @Scheduled(initialDelay = 15000, fixedDelay = 3000)
    @Transactional
    public void processOutboxMessages() {
        LocalDateTime now = LocalDateTime.now();
        List<PaymentOutboxEntity> pendingMessages =
                outboxRepository.findPendingReadyForPublish(now, PageRequest.of(0, 50));
        if (pendingMessages.isEmpty()) {
            return;
        }

        log.info("Processing {} pending Outbox messages...", pendingMessages.size());

        for (PaymentOutboxEntity message : pendingMessages) {
            try {
                // Wait for Kafka broker ACK synchronously before marking PROCESSED
                kafkaTemplate.send(topicName, message.getMessageKey(), message.getPayload())
                        .get(KAFKA_SEND_TIMEOUT_SECONDS, TimeUnit.SECONDS);

                message.setStatus("PROCESSED");
                message.setProcessedAt(LocalDateTime.now());
                message.setLastError(null);
                outboxRepository.save(message);
                log.info("Outbox message eventId={} ({}) published to topic={}",
                        message.getEventId(), message.getEventType(), topicName);
            } catch (Exception e) {
                int nextRetryCount = message.getRetryCount() + 1;
                int maxRetries = message.getMaxRetries() > 0 ? message.getMaxRetries() : 10;
                message.setRetryCount(nextRetryCount);
                message.setLastError(e.getMessage());

                if (nextRetryCount >= maxRetries) {
                    message.setStatus("DEAD_LETTER");
                    message.setNextRetryAt(null);
                    log.error("Outbox message eventId={} moved to DEAD_LETTER after {} retries.",
                            message.getEventId(), nextRetryCount, e);
                } else {
                    long delaySeconds = Math.min(300L, (long) (5 * Math.pow(3, Math.min(nextRetryCount - 1, 4))));
                    message.setNextRetryAt(LocalDateTime.now().plusSeconds(delaySeconds));
                    log.warn("Failed to publish Outbox eventId={} (attempt {}/{}). Retrying in {}s.",
                            message.getEventId(), nextRetryCount, maxRetries, delaySeconds, e);
                }
                outboxRepository.save(message);
            }
        }
    }
}
