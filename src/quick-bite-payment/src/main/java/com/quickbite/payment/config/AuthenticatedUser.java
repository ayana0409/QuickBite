package com.quickbite.payment.config;

import java.util.Set;
import java.util.UUID;

/**
 * Authenticated principal extracted from a verified Identity JWT.
 */
public record AuthenticatedUser(UUID userId, Set<String> roles) {

    public boolean isAdmin() {
        return roles.contains("ADMIN") || roles.contains("SUB-ADMIN") || roles.contains("MANAGER");
    }

    public boolean isMerchantOrAdmin() {
        return isAdmin() || roles.contains("MERCHANT");
    }
}
