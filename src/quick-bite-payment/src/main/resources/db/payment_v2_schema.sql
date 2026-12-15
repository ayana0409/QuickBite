-- QuickBite Payment Service v2 Schema (Idempotent PostgreSQL Migration)
-- Adds dual-method ledger (payment_transactions), optimistic locking, and outbox retry tracking.

ALTER TABLE payments
    ADD COLUMN IF NOT EXISTS order_code VARCHAR(64),
    ADD COLUMN IF NOT EXISTS currency VARCHAR(10) NOT NULL DEFAULT 'VND',
    ADD COLUMN IF NOT EXISTS correlation_id UUID,
    ADD COLUMN IF NOT EXISTS refunded_amount NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    ADD COLUMN IF NOT EXISTS cancel_requested BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 0;

CREATE UNIQUE INDEX IF NOT EXISTS uq_payments_order_id
    ON payments (order_id);

CREATE INDEX IF NOT EXISTS idx_payments_customer_created
    ON payments (customer_id, created_at DESC);

CREATE TABLE IF NOT EXISTS payment_transactions (
    id                      UUID PRIMARY KEY,
    payment_id              UUID NOT NULL REFERENCES payments(id),
    order_id                UUID NOT NULL,
    order_code              VARCHAR(64),
    customer_id             UUID NOT NULL,
    type                    VARCHAR(20) NOT NULL,
    method                  VARCHAR(32) NOT NULL,
    amount                  NUMERIC(18, 2) NOT NULL CHECK (amount > 0),
    currency                VARCHAR(10) NOT NULL DEFAULT 'VND',
    status                  VARCHAR(32) NOT NULL,
    idempotency_key         VARCHAR(128) NOT NULL UNIQUE,
    provider_name           VARCHAR(64) NOT NULL,
    provider_transaction_id VARCHAR(128),
    original_transaction_id UUID REFERENCES payment_transactions(id),
    gateway_response_code   VARCHAR(64),
    failure_reason          TEXT,
    retry_count             INT NOT NULL DEFAULT 0,
    max_retries             INT NOT NULL DEFAULT 5,
    next_retry_at           TIMESTAMP,
    raw_metadata            TEXT,
    created_at              TIMESTAMP NOT NULL,
    updated_at              TIMESTAMP NOT NULL,
    completed_at            TIMESTAMP
);

CREATE INDEX IF NOT EXISTS idx_pay_tx_customer_created
    ON payment_transactions (customer_id, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_pay_tx_customer_filters
    ON payment_transactions (customer_id, type, status, method, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_pay_tx_payment_type
    ON payment_transactions (payment_id, type);

CREATE INDEX IF NOT EXISTS idx_pay_tx_order_id
    ON payment_transactions (order_id);

CREATE INDEX IF NOT EXISTS idx_pay_tx_retry_queue
    ON payment_transactions (status, next_retry_at)
    WHERE status = 'PROCESSING' AND next_retry_at IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_pay_tx_provider_ref
    ON payment_transactions (provider_name, provider_transaction_id)
    WHERE provider_transaction_id IS NOT NULL;

ALTER TABLE payment_outbox_messages
    ADD COLUMN IF NOT EXISTS retry_count INT NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS max_retries INT NOT NULL DEFAULT 10,
    ADD COLUMN IF NOT EXISTS next_retry_at TIMESTAMP,
    ADD COLUMN IF NOT EXISTS last_error TEXT;
