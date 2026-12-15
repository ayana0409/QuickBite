package com.quickbite.payment.adapter.out.gateway;

import jakarta.validation.constraints.NotBlank;
import lombok.Data;
import org.springframework.boot.context.properties.ConfigurationProperties;
import org.springframework.stereotype.Component;
import org.springframework.validation.annotation.Validated;

/**
 * Configuration properties for Identity OAuth2 confidential client credentials.
 * Fails fast on startup or token acquisition if required properties are missing.
 */
@Data
@Validated
@Component
@ConfigurationProperties(prefix = "app.identity")
public class IdentityOAuth2Properties {

    @NotBlank(message = "Missing required property 'app.identity.base-url'.")
    private String baseUrl;

    private String tokenUrl;

    @NotBlank(message = "Missing required property 'app.identity.client-id'.")
    private String clientId;

    @NotBlank(message = "Missing required property 'app.identity.client-secret'.")
    private String clientSecret;

    @NotBlank(message = "Missing required property 'app.identity.scope'.")
    private String scope;

    private int connectTimeoutMs = 5000;
    private int readTimeoutMs = 10000;

    public void validateRequired() {
        if (baseUrl == null || baseUrl.isBlank()) {
            throw new IllegalStateException("Missing required configuration: app.identity.base-url");
        }
        if (clientId == null || clientId.isBlank()) {
            throw new IllegalStateException("Missing required configuration: app.identity.client-id");
        }
        if (clientSecret == null || clientSecret.isBlank()) {
            throw new IllegalStateException("Missing required configuration: app.identity.client-secret");
        }
        if (scope == null || scope.isBlank()) {
            throw new IllegalStateException("Missing required configuration: app.identity.scope");
        }
    }

    public String resolvedTokenUrl() {
        if (tokenUrl != null && !tokenUrl.isBlank()) {
            return tokenUrl.trim();
        }
        return resolvedBaseUrl() + "/connect/token";
    }

    public String resolvedBaseUrl() {
        if (baseUrl == null || baseUrl.isBlank()) {
            throw new IllegalStateException("Missing required configuration: app.identity.base-url");
        }
        return baseUrl.trim().replaceAll("/+$", "");
    }
}
