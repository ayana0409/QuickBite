package com.quickbite.payment.adapter.out.gateway;

import com.quickbite.payment.application.port.out.PaymentProviderPort;
import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;
import java.util.UUID;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/**
 * Mock card provider adapter simulating an interactive redirect payment gateway (Sandbox) and instant refund.
 */
@Component
public class MockCardPaymentProvider implements PaymentProviderPort {

    public static final String PROVIDER_NAME = "MOCK_SANDBOX";

    @Value("${app.payment.frontend-sandbox-url:https://fe-demo.com/sandbox-payment}")
    private String sandboxUrl;

    @Override
    public PaymentMethod supportedMethod() {
        return PaymentMethod.MOCK_PAYMENT;
    }

    @Override
    public PaymentExecutionMode executionMode() {
        return PaymentExecutionMode.REDIRECT_INTERACTIVE;
    }

    @Override
    public String providerName() {
        return PROVIDER_NAME;
    }

    @Override
    public ProviderChargeResult charge(ProviderChargeRequest request) {
        String paymentUrl = String.format("%s?paymentId=%s&orderId=%s&amount=%s",
                sandboxUrl, request.paymentId(), request.orderId(), request.amount());
        return ProviderChargeResult.pending(PROVIDER_NAME, paymentUrl);
    }

    @Override
    public ProviderRefundResult refund(ProviderRefundRequest request) {
        String refundRef = "MOCK-REFUND-" + UUID.randomUUID().toString().substring(0, 8).toUpperCase();
        return ProviderRefundResult.succeeded(PROVIDER_NAME, refundRef, "200", null);
    }
}
