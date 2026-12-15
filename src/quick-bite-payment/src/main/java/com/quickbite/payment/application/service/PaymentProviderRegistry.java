package com.quickbite.payment.application.service;

import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.domain.model.PaymentMethod;
import java.util.EnumMap;
import java.util.List;
import java.util.Map;
import org.springframework.stereotype.Component;

/**
 * Registry resolving the concrete PaymentProviderPort for a given PaymentMethod.
 */
@Component
public class PaymentProviderRegistry {

    private final Map<PaymentMethod, PaymentProviderPort> providersByMethod = new EnumMap<>(PaymentMethod.class);

    public PaymentProviderRegistry(List<PaymentProviderPort> providers) {
        for (PaymentProviderPort provider : providers) {
            providersByMethod.put(provider.supportedMethod(), provider);
        }
    }

    public PaymentProviderPort getProvider(PaymentMethod method) {
        PaymentMethod resolved = method != null ? method : PaymentMethod.MOCK_PAYMENT;
        PaymentProviderPort provider = providersByMethod.get(resolved);
        if (provider == null) {
            throw new IllegalArgumentException("Unsupported payment method: " + resolved);
        }
        return provider;
    }
}
