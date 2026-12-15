package com.quickbite.payment.config;

import jakarta.validation.constraints.NotBlank;
import java.util.Arrays;
import java.util.LinkedHashSet;
import java.util.Set;
import java.util.stream.Collectors;
import lombok.Data;
import org.springframework.boot.context.properties.ConfigurationProperties;
import org.springframework.stereotype.Component;
import org.springframework.validation.annotation.Validated;

/**
 * Configuration properties for validating incoming Identity JWT tokens via JWKS.
 */
@Data
@Validated
@Component
@ConfigurationProperties(prefix = "app.security.jwt")
public class SecurityJwtProperties {

    @NotBlank(message = "Missing required property 'app.security.jwt.jwk-set-uri'.")
    private String jwkSetUri;

    @NotBlank(message = "Missing required property 'app.security.jwt.issuers'.")
    private String issuers;

    @NotBlank(message = "Missing required property 'app.security.jwt.allowed-client-ids'.")
    private String allowedClientIds;

    public Set<String> resolvedIssuers() {
        if (issuers == null || issuers.isBlank()) {
            return Set.of();
        }
        Set<String> result = new LinkedHashSet<>();
        for (String raw : issuers.split(",")) {
            String trimmed = raw.trim().replaceAll("/+$", "");
            if (!trimmed.isEmpty()) {
                result.add(trimmed);
                result.add(trimmed + "/");
            }
        }
        return result;
    }

    public Set<String> resolvedAllowedClientIds() {
        if (allowedClientIds == null || allowedClientIds.isBlank()) {
            return Set.of();
        }
        return Arrays.stream(allowedClientIds.split(","))
                .map(String::trim)
                .filter(s -> !s.isEmpty())
                .map(String::toLowerCase)
                .collect(Collectors.toSet());
    }
}
