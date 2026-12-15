package com.quickbite.payment.config;

import java.util.LinkedHashSet;
import java.util.Set;
import java.util.UUID;
import org.springframework.security.access.AccessDeniedException;
import org.springframework.security.core.Authentication;
import org.springframework.security.core.GrantedAuthority;
import org.springframework.security.core.context.SecurityContextHolder;
import org.springframework.security.oauth2.jwt.Jwt;
import org.springframework.stereotype.Component;

/**
 * Extracts verified user identity and roles from Spring SecurityContextHolder.
 */
@Component
public class SecurityContextHelper {

    public AuthenticatedUser requireAuthenticatedUser() {
        Authentication authentication = SecurityContextHolder.getContext().getAuthentication();
        if (authentication == null || !authentication.isAuthenticated()) {
            throw new AccessDeniedException("Authentication is required.");
        }

        String subject = null;
        if (authentication.getPrincipal() instanceof Jwt jwt) {
            subject = jwt.getSubject();
        } else if (authentication.getName() != null && !authentication.getName().isBlank()) {
            subject = authentication.getName();
        }

        if (subject == null || subject.isBlank()) {
            throw new AccessDeniedException("Token is missing subject (sub) claim.");
        }

        UUID userId;
        try {
            userId = UUID.fromString(subject.trim());
        } catch (IllegalArgumentException ex) {
            throw new AccessDeniedException("Token subject (sub) is not a valid UUID.");
        }

        Set<String> roles = new LinkedHashSet<>();
        for (GrantedAuthority authority : authentication.getAuthorities()) {
            String name = authority.getAuthority();
            if (name != null && name.startsWith("ROLE_")) {
                roles.add(name.substring(5).toUpperCase());
            }
        }

        return new AuthenticatedUser(userId, roles);
    }
}
