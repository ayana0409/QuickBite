package com.quickbite.payment.application.port.out.provider;

public record ProviderChargeResult(
        ProviderOutcome outcome,
        String providerName,
        String providerTransactionId,
        String paymentUrl,
        String gatewayResponseCode,
        String failureReason,
        String rawMetadata
) {
    public static ProviderChargeResult pending(String providerName, String paymentUrl) {
        return new ProviderChargeResult(
                ProviderOutcome.PENDING, providerName, null, paymentUrl, "PENDING", null, null);
    }

    public static ProviderChargeResult succeeded(
            String providerName, String providerTransactionId, String gatewayResponseCode, String rawMetadata) {
        return new ProviderChargeResult(
                ProviderOutcome.SUCCEEDED, providerName, providerTransactionId, null, gatewayResponseCode, null, rawMetadata);
    }

    public static ProviderChargeResult permanentFailure(
            String providerName, String gatewayResponseCode, String failureReason, String rawMetadata) {
        return new ProviderChargeResult(
                ProviderOutcome.PERMANENT_FAILURE, providerName, null, null, gatewayResponseCode, failureReason, rawMetadata);
    }

    public static ProviderChargeResult retryableError(
            String providerName, String gatewayResponseCode, String failureReason, String rawMetadata) {
        return new ProviderChargeResult(
                ProviderOutcome.RETRYABLE_ERROR, providerName, null, null, gatewayResponseCode, failureReason, rawMetadata);
    }
}
