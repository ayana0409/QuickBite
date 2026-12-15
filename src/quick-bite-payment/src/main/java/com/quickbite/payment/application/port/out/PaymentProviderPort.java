package com.quickbite.payment.application.port.out;

import com.quickbite.payment.application.port.out.provider.ProviderChargeRequest;
import com.quickbite.payment.application.port.out.provider.ProviderChargeResult;
import com.quickbite.payment.application.port.out.provider.ProviderRefundRequest;
import com.quickbite.payment.application.port.out.provider.ProviderRefundResult;
import com.quickbite.payment.domain.model.PaymentExecutionMode;
import com.quickbite.payment.domain.model.PaymentMethod;

/**
 * Strategy port implemented by each payment provider adapter (Mock Card, Identity Wallet, future VNPay/SePay).
 */
public interface PaymentProviderPort {
    PaymentMethod supportedMethod();

    PaymentExecutionMode executionMode();

    String providerName();

    ProviderChargeResult charge(ProviderChargeRequest request);

    ProviderRefundResult refund(ProviderRefundRequest request);
}
