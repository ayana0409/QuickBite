package com.quickbite.payment.adapter.out.gateway;

import com.fasterxml.jackson.annotation.JsonProperty;
import java.time.Instant;
import java.util.concurrent.locks.ReentrantLock;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.http.MediaType;
import org.springframework.http.client.SimpleClientHttpRequestFactory;
import org.springframework.stereotype.Component;
import org.springframework.util.LinkedMultiValueMap;
import org.springframework.util.MultiValueMap;
import org.springframework.web.client.RestClient;

/**
 * Thread-safe OAuth2 client_credentials token manager for calling QuickBite.Identity Wallet APIs.
 */
@Slf4j
@Component
public class IdentityOAuth2TokenManager {

    private static final long REFRESH_BUFFER_SECONDS = 60L;

    private final IdentityOAuth2Properties properties;
    private final RestClient restClient;
    private final ReentrantLock lock = new ReentrantLock();

    private volatile String cachedAccessToken;
    private volatile Instant expiresAt = Instant.EPOCH;

    @Autowired
    public IdentityOAuth2TokenManager(IdentityOAuth2Properties properties) {
        this(properties, buildRestClient(properties));
    }

    // Constructor exposed for unit tests using MockRestServiceServer
    public IdentityOAuth2TokenManager(IdentityOAuth2Properties properties, RestClient restClient) {
        this.properties = properties;
        this.restClient = restClient;
    }

    private static RestClient buildRestClient(IdentityOAuth2Properties properties) {
        SimpleClientHttpRequestFactory requestFactory = new SimpleClientHttpRequestFactory();
        requestFactory.setConnectTimeout(properties.getConnectTimeoutMs());
        requestFactory.setReadTimeout(properties.getReadTimeoutMs());
        return RestClient.builder().requestFactory(requestFactory).build();
    }

    /**
     * Returns a valid cached Bearer token or fetches a fresh one if missing/expiring within 60 seconds.
     */
    public String getAccessToken() {
        properties.validateRequired();

        String token = cachedAccessToken;
        if (token != null && Instant.now().plusSeconds(REFRESH_BUFFER_SECONDS).isBefore(expiresAt)) {
            return token;
        }

        lock.lock();
        try {
            if (cachedAccessToken != null && Instant.now().plusSeconds(REFRESH_BUFFER_SECONDS).isBefore(expiresAt)) {
                return cachedAccessToken;
            }

            MultiValueMap<String, String> formData = new LinkedMultiValueMap<>();
            formData.add("grant_type", "client_credentials");
            formData.add("client_id", properties.getClientId());
            formData.add("client_secret", properties.getClientSecret());
            formData.add("scope", properties.getScope());

            TokenResponse response = restClient.post()
                    .uri(properties.resolvedTokenUrl())
                    .contentType(MediaType.APPLICATION_FORM_URLENCODED)
                    .body(formData)
                    .retrieve()
                    .body(TokenResponse.class);

            if (response == null || response.accessToken() == null || response.accessToken().isBlank()) {
                throw new IllegalStateException("Identity token endpoint returned an empty access_token.");
            }

            long expiresIn = response.expiresIn() > 0 ? response.expiresIn() : 300L;
            cachedAccessToken = response.accessToken();
            expiresAt = Instant.now().plusSeconds(expiresIn);
            log.debug("Acquired new Identity Wallet OAuth2 access token (expiresIn={}s).", expiresIn);
            return cachedAccessToken;
        } finally {
            lock.unlock();
        }
    }

    /**
     * Clears cached token after a 401 response so the next call fetches a fresh token.
     */
    public void invalidateToken() {
        lock.lock();
        try {
            cachedAccessToken = null;
            expiresAt = Instant.EPOCH;
        } finally {
            lock.unlock();
        }
    }

    public record TokenResponse(
            @JsonProperty("access_token") String accessToken,
            @JsonProperty("expires_in") long expiresIn,
            @JsonProperty("token_type") String tokenType
    ) {
    }
}
