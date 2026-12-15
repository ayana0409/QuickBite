package com.quickbite.payment.config;

import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.boot.ApplicationArguments;
import org.springframework.boot.ApplicationRunner;
import org.springframework.core.Ordered;
import org.springframework.core.annotation.Order;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;

/**
 * Synchronizes PostgreSQL CHECK constraints on the payments table with the current
 * PaymentStatus and PaymentMethod enums, because Hibernate ddl-auto=update does not
 * alter existing CHECK constraints when new enum constants are added.
 */
@Slf4j
@Component
@Order(Ordered.HIGHEST_PRECEDENCE)
@RequiredArgsConstructor
public class PaymentSchemaConstraintInitializer implements ApplicationRunner {

    private final JdbcTemplate jdbcTemplate;

    @Override
    public void run(ApplicationArguments args) {
        try {
            jdbcTemplate.execute("ALTER TABLE payments DROP CONSTRAINT IF EXISTS payments_status_check");
            jdbcTemplate.execute(
                    "ALTER TABLE payments ADD CONSTRAINT payments_status_check CHECK ("
                            + "status IN ('PENDING','PROCESSING','SUCCESS','FAILED','CANCELLED','REFUND_PENDING','REFUNDED','REFUND_FAILED')"
                            + ")");

            jdbcTemplate.execute("ALTER TABLE payments DROP CONSTRAINT IF EXISTS payments_method_check");
            jdbcTemplate.execute(
                    "ALTER TABLE payments ADD CONSTRAINT payments_method_check CHECK ("
                            + "method IN ('MOCK_PAYMENT','WALLET','COD','CREDIT_CARD','MOMO')"
                            + ")");

            log.info("Synchronized PostgreSQL check constraints on payments table.");
        } catch (Exception ex) {
            log.warn("Could not synchronize payments check constraints at startup: {}", ex.getMessage());
        }
    }
}
