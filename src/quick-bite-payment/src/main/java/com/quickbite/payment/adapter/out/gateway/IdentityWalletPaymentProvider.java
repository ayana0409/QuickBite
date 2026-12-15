package com.quickbite.payment.adapter.out.gateway;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;
import java.math.BigDecimal;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.UUID;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.http.client.SimpleClientHttpRequestFactory;
import org.springframework.stereotype.Component;
import org.springframework.web.client.HttpStatusCodeException;
import org.springframework.web.client.RestClient;
import org.springframework.web.client.RestClientException;

/**
 * PaymentProviderPort implementation backed by QuickBite.Identity Wallet APIs.
 */
@Slf4j
@Component
public class IdentityWalletPaymentProvider implements PaymentProviderPort {

    public static final String PROVIDER_NAME = "IDENTITY_WALLET";
    private static final String IDEMPOTENCY_HEADER = "Idempotency-Key";

    private final IdentityOAuth2Properties properties;
    private final IdentityOAuth2TokenManager tokenManager;
    private final ObjectMapper objectMapper;
    private final RestClient restClient;

    @Autowired
    public IdentityWalletPaymentProvider(
            IdentityOAuth2Properties properties,
            IdentityOAuth2TokenManager tokenManager,
            ObjectMapper objectMapper) {
        this(properties, tokenManager, objectMapper, buildRestClient(properties));
    }

    // Constructor exposed for unit tests using MockRestServiceServer
    public IdentityWalletPaymentProvider(
            IdentityOAuth2Properties properties,
            IdentityOAuth2TokenManager tokenManager,
            ObjectMapper objectMapper,
            RestClient restClient) {
        this.properties = properties;
        this.tokenManager = tokenManager;
        this.objectMapper = objectMapper;
        this.restClient = restClient;
    }

    private static RestClient buildRestClient(IdentityOAuth2Properties properties) {
        SimpleClientHttpRequestFactory requestFactory = new SimpleClientHttpRequestFactory();
        requestFactory.setConnectTimeout(properties.getConnectTimeoutMs());
        requestFactory.setReadTimeout(properties.getReadTimeoutMs());
        return RestClient.builder().requestFactory(requestFactory).build();
    }

    @Override
    public PaymentMethod supportedMethod() {
        return PaymentMethod.WALLET;
    }

    @Override
    public PaymentExecutionMode executionMode() {
        return PaymentExecutionMode.SERVER_TO_SERVER_SYNC;
    }

    @Override
    public String providerName() {
        return PROVIDER_NAME;
    }

    @Override
    public ProviderChargeResult charge(ProviderChargeRequest request) {
        String url = String.format("%s/api/wallet/users/%s/deduct-credit",
                properties.resolvedBaseUrl(), request.customerId());

        Map<String, Object> body = new LinkedHashMap<>();
        body.put("amount", request.amount());
        body.put("referenceType", "ORDER");
        body.put("referenceId", request.orderCode() != null && !request.orderCode().isBlank()
                ? request.orderCode()
                : request.orderId().toString());
        body.put("reason", "Payment for QuickBite order " + (request.orderCode() != null ? request.orderCode() : request.orderId()));

        try {
            String responseJson = executeWithTokenRefresh(url, request.idempotencyKey(), body);
            WalletOperationResponse parsed = objectMapper.readValue(responseJson, WalletOperationResponse.class);
            String txId = parsed.transactionId() != null ? parsed.transactionId().toString() : null;
            return ProviderChargeResult.succeeded(PROVIDER_NAME, txId, "200", responseJson);
        } catch (HttpStatusCodeException ex) {
            return mapChargeHttpException(ex);
        } catch (RestClientException ex) {
            log.warn("Transient error calling Identity deduct-credit for order {}: {}", request.orderId(), ex.getMessage());
            return ProviderChargeResult.retryableError(PROVIDER_NAME, "NETWORK_ERROR", ex.getMessage(), null);
        } catch (Exception ex) {
            log.error("Unexpected error parsing Identity deduct-credit response for order {}", request.orderId(), ex);
            return ProviderChargeResult.retryableError(PROVIDER_NAME, "CLIENT_ERROR", ex.getMessage(), null);
        }
    }

    @Override
    public ProviderRefundResult refund(ProviderRefundRequest request) {
        if (request.originalProviderTransactionId() == null || request.originalProviderTransactionId().isBlank()) {
            return ProviderRefundResult.permanentFailure(
                    PROVIDER_NAME,
                    "MISSING_ORIGINAL_TRANSACTION_ID",
                    "Original wallet transactionId is required to execute refund.",
                    null);
        }

        UUID originalTxUuid;
        try {
            originalTxUuid = UUID.fromString(request.originalProviderTransactionId().trim());
        } catch (IllegalArgumentException ex) {
            return ProviderRefundResult.permanentFailure(
                    PROVIDER_NAME,
                    "INVALID_ORIGINAL_TRANSACTION_ID",
                    "Original wallet transactionId is not a valid UUID: " + request.originalProviderTransactionId(),
                    null);
        }

        String url = String.format("%s/api/wallet/users/%s/refund-credit",
                properties.resolvedBaseUrl(), request.customerId());

        Map<String, Object> body = new LinkedHashMap<>();
        body.put("originalTransactionId", originalTxUuid);
        body.put("amount", request.amount());
        body.put("referenceType", "ORDER_REFUND");
        body.put("referenceId", request.orderCode() != null && !request.orderCode().isBlank()
                ? request.orderCode()
                : request.orderId().toString());
        body.put("reason", request.reason() != null && !request.reason().isBlank()
                ? request.reason()
                : "Refund for QuickBite order " + request.orderId());

        try {
            String responseJson = executeWithTokenRefresh(url, request.idempotencyKey(), body);
            WalletOperationResponse parsed = objectMapper.readValue(responseJson, WalletOperationResponse.class);
            String txId = parsed.transactionId() != null ? parsed.transactionId().toString() : null;
            return ProviderRefundResult.succeeded(PROVIDER_NAME, txId, "200", responseJson);
        } catch (HttpStatusCodeException ex) {
            return mapRefundHttpException(ex);
        } catch (RestClientException ex) {
            log.warn("Transient error calling Identity refund-credit for order {}: {}", request.orderId(), ex.getMessage());
            return ProviderRefundResult.retryableError(PROVIDER_NAME, "NETWORK_ERROR", ex.getMessage(), null);
        } catch (Exception ex) {
            log.error("Unexpected error parsing Identity refund-credit response for order {}", request.orderId(), ex);
            return ProviderRefundResult.retryableError(PROVIDER_NAME, "CLIENT_ERROR", ex.getMessage(), null);
        }
    }

    private String executeWithTokenRefresh(String url, String idempotencyKey, Map<String, Object> body) {
        String accessToken = tokenManager.getAccessToken();
        try {
            return postJson(url, accessToken, idempotencyKey, body);
        } catch (HttpStatusCodeException ex) {
            if (ex.getStatusCode().value() == 401) {
                // Retry once after refreshing cached access token
                tokenManager.invalidateToken();
                String refreshedToken = tokenManager.getAccessToken();
                return postJson(url, refreshedToken, idempotencyKey, body);
            }
            throw ex;
        }
    }

    private String postJson(String url, String accessToken, String idempotencyKey, Map<String, Object> body) {
        return restClient.post()
                .uri(url)
                .header(HttpHeaders.AUTHORIZATION, "Bearer " + accessToken)
                .header(IDEMPOTENCY_HEADER, idempotencyKey)
                .contentType(MediaType.APPLICATION_JSON)
                .body(body)
                .retrieve()
                .body(String.class);
    }

    private ProviderChargeResult mapChargeHttpException(HttpStatusCodeException ex) {
        int status = ex.getStatusCode().value();
        String responseBody = ex.getResponseBodyAsString();
        AbpErrorInfo errorInfo = parseAbpError(responseBody, String.valueOf(status), ex.getStatusText());

        if (status == 429 || status >= 500 || status == 401) {
            return ProviderChargeResult.retryableError(PROVIDER_NAME, errorInfo.code(), errorInfo.message(), responseBody);
        }
        return ProviderChargeResult.permanentFailure(PROVIDER_NAME, errorInfo.code(), errorInfo.message(), responseBody);
    }

    private ProviderRefundResult mapRefundHttpException(HttpStatusCodeException ex) {
        int status = ex.getStatusCode().value();
        String responseBody = ex.getResponseBodyAsString();
        AbpErrorInfo errorInfo = parseAbpError(responseBody, String.valueOf(status), ex.getStatusText());

        if (status == 429 || status >= 500 || status == 401) {
            return ProviderRefundResult.retryableError(PROVIDER_NAME, errorInfo.code(), errorInfo.message(), responseBody);
        }
        return ProviderRefundResult.permanentFailure(PROVIDER_NAME, errorInfo.code(), errorInfo.message(), responseBody);
    }

    private AbpErrorInfo parseAbpError(String responseBody, String fallbackCode, String fallbackMessage) {
        if (responseBody == null || responseBody.isBlank()) {
            return new AbpErrorInfo(fallbackCode, fallbackMessage);
        }
        try {
            JsonNode root = objectMapper.readTree(responseBody);
            JsonNode errNode = root.has("error") ? root.get("error") : root;
            String code = errNode.hasNonNull("code") ? errNode.get("code").asText() : fallbackCode;
            String message = errNode.hasNonNull("message") ? errNode.get("message").asText() : fallbackMessage;
            return new AbpErrorInfo(code, message);
        } catch (Exception ignored) {
            return new AbpErrorInfo(fallbackCode, responseBody);
        }
    }

    private record AbpErrorInfo(String code, String message) {
    }

    public record WalletOperationResponse(
            UUID transactionId,
            boolean isIdempotentReplay,
            BigDecimal creditBalanceAfter
    ) {
    }
}
