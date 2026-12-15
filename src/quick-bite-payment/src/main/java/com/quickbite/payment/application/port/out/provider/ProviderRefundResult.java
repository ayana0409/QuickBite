package com.quickbite.payment.application.port.out.provider;

public record ProviderRefundResult(
        ProviderOutcome outcome,
        String providerName,
        String providerTransactionId,
        String gatewayResponseCode,
        String failureReason,
        String rawMetadata
) {
    public static ProviderRefundResult succeeded(
            String providerName, String providerTransactionId, String gatewayResponseCode, String rawMetadata) {
        return new ProviderRefundResult(
                ProviderOutcome.SUCCEEDED, providerName, providerTransactionId, gatewayResponseCode, null, rawMetadata);
    }

    public static ProviderRefundResult permanentFailure(
            String providerName, String gatewayResponseCode, String failureReason, String rawMetadata) {
        return new ProviderRefundResult(
                ProviderOutcome.PERMANENT_FAILURE, providerName, null, gatewayResponseCode, failureReason, rawMetadata);
    }

    public static ProviderRefundResult retryableError(
            String providerName, String gatewayResponseCode, String failureReason, String rawMetadata) {
        return new ProviderRefundResult(
                ProviderOutcome.RETRYABLE_ERROR, providerName, null, gatewayResponseCode, failureReason, rawMetadata);
    }
}
