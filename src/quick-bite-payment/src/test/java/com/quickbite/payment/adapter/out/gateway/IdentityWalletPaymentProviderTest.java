package com.quickbite.payment.adapter.out.gateway;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderOutcome;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import java.math.BigDecimal;
import java.util.UUID;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.http.HttpMethod;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.test.web.client.MockRestServiceServer;
import org.springframework.web.client.RestClient;

import static org.junit.jupiter.api.Assertions.*;
import static org.springframework.test.web.client.match.MockRestRequestMatchers.*;
import static org.springframework.test.web.client.response.MockRestResponseCreators.*;

class IdentityWalletPaymentProviderTest {

    private MockRestServiceServer tokenServer;
    private MockRestServiceServer walletServer;
    private IdentityWalletPaymentProvider provider;

    @BeforeEach
    void setUp() {
        IdentityOAuth2Properties props = new IdentityOAuth2Properties();
        props.setBaseUrl("https://identity.test");
        props.setClientId("quickbite_payment_service");
        props.setClientSecret("secret");
        props.setScope("Wallet");

        RestClient.Builder tokenBuilder = RestClient.builder();
        tokenServer = MockRestServiceServer.bindTo(tokenBuilder).build();
        IdentityOAuth2TokenManager tokenManager = new IdentityOAuth2TokenManager(props, tokenBuilder.build());

        RestClient.Builder walletBuilder = RestClient.builder();
        walletServer = MockRestServiceServer.bindTo(walletBuilder).build();
        provider = new IdentityWalletPaymentProvider(props, tokenManager, new ObjectMapper(), walletBuilder.build());
    }

    @Test
    void charge_ShouldFetchTokenOnce_SendIdempotencyKey_AndReturnSucceeded() {
        UUID customerId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();
        UUID orderId = UUID.randomUUID();
        UUID walletTxId = UUID.randomUUID();

        tokenServer.expect(requestTo("https://identity.test/connect/token"))
                .andExpect(method(HttpMethod.POST))
                .andRespond(withSuccess("{\"access_token\":\"tok-1\",\"expires_in\":3600}", MediaType.APPLICATION_JSON));

        walletServer.expect(requestTo("https://identity.test/api/wallet/users/" + customerId + "/deduct-credit"))
                .andExpect(method(HttpMethod.POST))
                .andExpect(header("Authorization", "Bearer tok-1"))
                .andExpect(header("Idempotency-Key", "pay-charge:" + paymentId))
                .andRespond(withSuccess("{\"transactionId\":\"" + walletTxId + "\",\"isIdempotentReplay\":false,\"creditBalanceAfter\":50000}", MediaType.APPLICATION_JSON));

        ProviderChargeResult result = provider.charge(new ProviderChargeRequest(
                paymentId, UUID.randomUUID(), orderId, "QB-1", customerId,
                BigDecimal.valueOf(50000), "VND", "pay-charge:" + paymentId));

        assertEquals(ProviderOutcome.SUCCEEDED, result.outcome());
        assertEquals(walletTxId.toString(), result.providerTransactionId());
        tokenServer.verify();
        walletServer.verify();
    }

    @Test
    void charge_When401Unauthorized_ShouldRefreshTokenAndRetryOnce() {
        UUID customerId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();
        UUID walletTxId = UUID.randomUUID();

        tokenServer.expect(requestTo("https://identity.test/connect/token"))
                .andRespond(withSuccess("{\"access_token\":\"stale-tok\",\"expires_in\":3600}", MediaType.APPLICATION_JSON));
        tokenServer.expect(requestTo("https://identity.test/connect/token"))
                .andRespond(withSuccess("{\"access_token\":\"fresh-tok\",\"expires_in\":3600}", MediaType.APPLICATION_JSON));

        walletServer.expect(requestTo("https://identity.test/api/wallet/users/" + customerId + "/deduct-credit"))
                .andExpect(header("Authorization", "Bearer stale-tok"))
                .andRespond(withUnauthorizedRequest());
        walletServer.expect(requestTo("https://identity.test/api/wallet/users/" + customerId + "/deduct-credit"))
                .andExpect(header("Authorization", "Bearer fresh-tok"))
                .andRespond(withSuccess("{\"transactionId\":\"" + walletTxId + "\",\"isIdempotentReplay\":false}", MediaType.APPLICATION_JSON));

        ProviderChargeResult result = provider.charge(new ProviderChargeRequest(
                paymentId, UUID.randomUUID(), UUID.randomUUID(), "QB-2", customerId,
                BigDecimal.valueOf(25000), "VND", "pay-charge:" + paymentId));

        assertEquals(ProviderOutcome.SUCCEEDED, result.outcome());
        tokenServer.verify();
        walletServer.verify();
    }

    @Test
    void charge_When400BusinessError_ShouldReturnPermanentFailure() {
        UUID customerId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();

        tokenServer.expect(requestTo("https://identity.test/connect/token"))
                .andRespond(withSuccess("{\"access_token\":\"tok-1\",\"expires_in\":3600}", MediaType.APPLICATION_JSON));

        walletServer.expect(requestTo("https://identity.test/api/wallet/users/" + customerId + "/deduct-credit"))
                .andRespond(withStatus(HttpStatus.BAD_REQUEST)
                        .contentType(MediaType.APPLICATION_JSON)
                        .body("{\"error\":{\"code\":\"Wallet:InsufficientCreditBalance\",\"message\":\"Insufficient credit\"}}"));

        ProviderChargeResult result = provider.charge(new ProviderChargeRequest(
                paymentId, UUID.randomUUID(), UUID.randomUUID(), "QB-3", customerId,
                BigDecimal.valueOf(200000), "VND", "pay-charge:" + paymentId));

        assertEquals(ProviderOutcome.PERMANENT_FAILURE, result.outcome());
        assertEquals("Wallet:InsufficientCreditBalance", result.gatewayResponseCode());
        assertEquals("Insufficient credit", result.failureReason());
    }

    @Test
    void refund_When503_ShouldReturnRetryableError() {
        UUID customerId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();
        UUID originalTxId = UUID.randomUUID();

        tokenServer.expect(requestTo("https://identity.test/connect/token"))
                .andRespond(withSuccess("{\"access_token\":\"tok-1\",\"expires_in\":3600}", MediaType.APPLICATION_JSON));

        walletServer.expect(requestTo("https://identity.test/api/wallet/users/" + customerId + "/refund-credit"))
                .andExpect(header("Idempotency-Key", "pay-refund:" + paymentId + ":full"))
                .andRespond(withStatus(HttpStatus.SERVICE_UNAVAILABLE).body("Gateway timeout"));

        ProviderRefundResult result = provider.refund(new ProviderRefundRequest(
                paymentId, UUID.randomUUID(), UUID.randomUUID(), "QB-4", customerId,
                BigDecimal.valueOf(50000), "VND", originalTxId.toString(),
                "pay-refund:" + paymentId + ":full", "Cancelled"));

        assertEquals(ProviderOutcome.RETRYABLE_ERROR, result.outcome());
    }

    @Test
    void tokenManager_WhenClientSecretMissing_ShouldFailFastWithoutFallback() {
        IdentityOAuth2Properties incompleteProps = new IdentityOAuth2Properties();
        incompleteProps.setBaseUrl("https://identity.test");
        incompleteProps.setClientId("quickbite_payment_service");
        incompleteProps.setScope("Wallet");

        IdentityOAuth2TokenManager manager = new IdentityOAuth2TokenManager(
                incompleteProps, RestClient.builder().build());

        IllegalStateException ex = assertThrows(IllegalStateException.class, manager::getAccessToken);
        assertTrue(ex.getMessage().contains("app.identity.client-secret"));
    }
}
