package com.quickbite.payment.config;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.nimbusds.jose.JOSEObjectType;
import com.nimbusds.jose.proc.DefaultJOSEObjectTypeVerifier;
import com.quickbite.payment.adapter.in.web.dto.common.ApiResponse;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.io.IOException;
import java.util.ArrayList;
import java.util.Collection;
import java.util.List;
import java.util.Set;
import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.security.config.Customizer;
import org.springframework.security.config.annotation.web.builders.HttpSecurity;
import org.springframework.security.config.annotation.web.configuration.EnableWebSecurity;
import org.springframework.security.config.annotation.web.configurers.AbstractHttpConfigurer;
import org.springframework.security.config.http.SessionCreationPolicy;
import org.springframework.security.core.GrantedAuthority;
import org.springframework.security.core.authority.SimpleGrantedAuthority;
import org.springframework.security.oauth2.core.DelegatingOAuth2TokenValidator;
import org.springframework.security.oauth2.core.OAuth2Error;
import org.springframework.security.oauth2.core.OAuth2TokenValidator;
import org.springframework.security.oauth2.core.OAuth2TokenValidatorResult;
import org.springframework.security.oauth2.jose.jws.SignatureAlgorithm;
import org.springframework.security.oauth2.jwt.Jwt;
import org.springframework.security.oauth2.jwt.JwtDecoder;
import org.springframework.security.oauth2.jwt.JwtTimestampValidator;
import org.springframework.security.oauth2.jwt.NimbusJwtDecoder;
import org.springframework.security.oauth2.server.resource.authentication.JwtAuthenticationConverter;
import org.springframework.security.web.SecurityFilterChain;

/**
 * Stateless OAuth2 Resource Server configuration validating RS256 JWT tokens against Identity JWKS.
 */
@Slf4j
@Configuration
@EnableWebSecurity
@RequiredArgsConstructor
public class SecurityConfig {

    private final SecurityJwtProperties jwtProperties;
    private final ObjectMapper objectMapper;

    @Bean
    public SecurityFilterChain securityFilterChain(HttpSecurity http, JwtDecoder jwtDecoder) throws Exception {
        http
                .csrf(AbstractHttpConfigurer::disable)
                .cors(Customizer.withDefaults())
                .sessionManagement(sm -> sm.sessionCreationPolicy(SessionCreationPolicy.STATELESS))
                .authorizeHttpRequests(auth -> auth
                        .requestMatchers(HttpMethod.OPTIONS, "/**").permitAll()
                        .requestMatchers("/", "/health", "/health/**", "/api/health", "/api/v1/health", "/v1/health", "/v1/api-docs/**", "/swagger-ui/**", "/swagger-ui.html").permitAll()
                        .requestMatchers("/api/payments/admin/**", "/v1/payments/admin/**", "/payments/admin/**")
                        .hasAnyRole("ADMIN", "SUB-ADMIN", "MANAGER")
                        .requestMatchers("/api/payments/**", "/v1/payments/**", "/payments/**").authenticated()
                        .anyRequest().authenticated()
                )
                .oauth2ResourceServer(oauth2 -> oauth2
                        .jwt(jwt -> jwt
                                .decoder(jwtDecoder)
                                .jwtAuthenticationConverter(jwtAuthenticationConverter()))
                        .authenticationEntryPoint((req, res, ex) -> {
                                log.warn("JWT authentication failed for {} {}: {}", req.getMethod(), req.getRequestURI(), ex.getMessage());
                                writeErrorResponse(req, res, HttpServletResponse.SC_UNAUTHORIZED, "Unauthorized: valid Bearer token is required.");
                        })
                )
                .exceptionHandling(ex -> ex
                        .authenticationEntryPoint((req, res, authEx) -> {
                                log.warn("JWT authentication failed for {} {}: {}", req.getMethod(), req.getRequestURI(), authEx.getMessage());
                                writeErrorResponse(req, res, HttpServletResponse.SC_UNAUTHORIZED, "Unauthorized: valid Bearer token is required.");
                        })
                        .accessDeniedHandler((req, res, accessEx) ->
                                writeErrorResponse(req, res, HttpServletResponse.SC_FORBIDDEN, "Forbidden: you do not have permission to access this resource."))
                );

        return http.build();
    }

    @Bean
    public JwtDecoder jwtDecoder() {
        NimbusJwtDecoder decoder = NimbusJwtDecoder.withJwkSetUri(jwtProperties.getJwkSetUri())
                .jwsAlgorithm(SignatureAlgorithm.RS256)
                // Accept OpenIddict RFC 9068 access token header type (at+jwt) as well as standard JWT
                .jwtProcessorCustomizer(processor -> processor.setJWSTypeVerifier(
                        new DefaultJOSEObjectTypeVerifier<>(
                                new JOSEObjectType("at+jwt"),
                                JOSEObjectType.JWT,
                                null)))
                .build();

        Set<String> validIssuers = jwtProperties.resolvedIssuers();
        Set<String> allowedClients = jwtProperties.resolvedAllowedClientIds();

        OAuth2TokenValidator<Jwt> issuerAndClientValidator = jwt -> {
            String iss = jwt.getIssuer() != null ? jwt.getIssuer().toString() : jwt.getClaimAsString("iss");
            if (iss == null || !validIssuers.contains(iss.trim())) {
                return OAuth2TokenValidatorResult.failure(
                        new OAuth2Error("invalid_token", "Untrusted JWT issuer.", null));
            }

            Object rawClient = jwt.getClaim("azp") != null ? jwt.getClaim("azp") : jwt.getClaim("client_id");
            String clientId = rawClient != null ? rawClient.toString().trim().toLowerCase() : "";
            if (clientId.isEmpty() || !allowedClients.contains(clientId)) {
                return OAuth2TokenValidatorResult.failure(
                        new OAuth2Error("invalid_token", "Token client_id is not allowed.", null));
            }

            return OAuth2TokenValidatorResult.success();
        };

        decoder.setJwtValidator(new DelegatingOAuth2TokenValidator<>(
                new JwtTimestampValidator(),
                issuerAndClientValidator));
        return decoder;
    }

    @Bean
    public JwtAuthenticationConverter jwtAuthenticationConverter() {
        JwtAuthenticationConverter converter = new JwtAuthenticationConverter();
        converter.setJwtGrantedAuthoritiesConverter(jwt -> {
            List<GrantedAuthority> authorities = new ArrayList<>();
            extractRoleClaims(jwt.getClaim("role"), authorities);
            extractRoleClaims(jwt.getClaim("roles"), authorities);
            return authorities;
        });
        return converter;
    }

    private void extractRoleClaims(Object rawClaim, List<GrantedAuthority> target) {
        if (rawClaim instanceof String single && !single.isBlank()) {
            target.add(new SimpleGrantedAuthority("ROLE_" + single.trim().toUpperCase()));
        } else if (rawClaim instanceof Collection<?> items) {
            for (Object item : items) {
                if (item != null && !item.toString().isBlank()) {
                    target.add(new SimpleGrantedAuthority("ROLE_" + item.toString().trim().toUpperCase()));
                }
            }
        }
    }

    private void writeErrorResponse(HttpServletRequest request, HttpServletResponse response, int status, String message)
            throws IOException {
        response.setStatus(status);
        response.setContentType(MediaType.APPLICATION_JSON_VALUE);
        response.setCharacterEncoding("UTF-8");
        ApiResponse<Object> body = ApiResponse.error(message, status, null, request.getRequestURI());
        response.getWriter().write(objectMapper.writeValueAsString(body));
    }
}
