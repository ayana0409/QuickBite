using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using MassTransit;
using Microsoft.Extensions.Logging;
using QuickBite.Order.Domain.Shared.Event;
using QuickBite.Order.Domain.Shared.Event.External;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Uow;

namespace QuickBite.Order.Infrastructure.MassTransit.Consumers;

/// <summary>
/// A single Kafka consumer for topic "fulfillment-events" that reads raw JSON strings,
/// inspects the "eventType" field, and routes to the correct local handler.
/// Wrapped in an ABP UnitOfWork to ensure OrderDbContext is not disposed during processing.
/// </summary>
public class FulfillmentRawConsumer : IConsumer<FulfillmentRawMessage>
{
    private readonly ILocalEventBus _localEventBus;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILogger<FulfillmentRawConsumer> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    };

    public FulfillmentRawConsumer(
        ILocalEventBus localEventBus,
        IUnitOfWorkManager unitOfWorkManager,
        ILogger<FulfillmentRawConsumer> logger)
    {
        _localEventBus = localEventBus;
        _unitOfWorkManager = unitOfWorkManager;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<FulfillmentRawMessage> context)
    {
        using var uow = _unitOfWorkManager.Begin();

        try
        {
            var raw = context.Message;
            if (raw == null || raw.OrderId == Guid.Empty)
            {
                _logger.LogWarning("[FulfillmentRawConsumer] Skipping invalid message with empty OrderId or null payload.");
                await uow.CompleteAsync();
                return;
            }

            var eventType = raw.EventType?.ToLower()?.Trim();

            _logger.LogInformation("[FulfillmentRawConsumer] Received event '{EventType}' for OrderId: {OrderId}",
                eventType, raw.OrderId);

            var occurredAt = raw.OccurredAt ?? DateTime.UtcNow;

            switch (eventType)
            {
                case "stock.reserved":
                    var reserved = new StockReservedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(reserved);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched StockReservedEto for OrderId: {OrderId}", raw.OrderId);
                    break;

                case "stock.rejected":
                    var rejected = new StockRejectedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        FoodItemId = raw.FoodItemId,
                        Quantity = raw.Quantity,
                        Status = raw.Status,
                        Reason = raw.Reason,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(rejected);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched StockRejectedEto for OrderId: {OrderId}, Reason: {Reason}",
                        raw.OrderId, raw.Reason);
                    break;

                case "payment.authorized":
                    var authorized = new PaymentAuthorizedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        PaymentId = raw.PaymentId ?? Guid.Empty,
                        PaymentMethod = raw.PaymentMethod,
                        TransactionId = raw.TransactionId,
                        ProviderTransactionId = raw.ProviderTransactionId,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(authorized);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched PaymentAuthorizedEto for OrderId: {OrderId}", raw.OrderId);
                    break;

                case "payment.failed":
                    var failed = new PaymentFailedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        Reason = raw.Reason,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(failed);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched PaymentFailedEto for OrderId: {OrderId}, Reason: {Reason}",
                        raw.OrderId, raw.Reason);
                    break;

                case "payment.refunded":
                    var refunded = new PaymentRefundedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        PaymentId = raw.PaymentId,
                        RefundTransactionId = raw.RefundTransactionId,
                        ProviderRefundTransactionId = raw.ProviderRefundTransactionId,
                        PaymentMethod = raw.PaymentMethod,
                        RefundedAmount = raw.RefundedAmount,
                        Currency = raw.Currency,
                        Reason = raw.Reason,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(refunded);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched PaymentRefundedEto for OrderId: {OrderId}", raw.OrderId);
                    break;

                case "payment.refund-failed":
                    var refundFailed = new PaymentRefundFailedEto
                    {
                        EventId = raw.EventId,
                        OrderId = raw.OrderId,
                        PaymentId = raw.PaymentId,
                        RefundTransactionId = raw.RefundTransactionId,
                        PaymentMethod = raw.PaymentMethod,
                        ErrorCode = raw.ErrorCode,
                        Reason = raw.Reason,
                        CorrelationId = raw.CorrelationId,
                        OccurredAt = occurredAt
                    };
                    await _localEventBus.PublishAsync(refundFailed);
                    _logger.LogInformation("[FulfillmentRawConsumer] Dispatched PaymentRefundFailedEto for OrderId: {OrderId}, Reason: {Reason}",
                        raw.OrderId, raw.Reason);
                    break;

                default:
                    _logger.LogWarning("[FulfillmentRawConsumer] Unknown eventType '{EventType}', skipping.", eventType);
                    break;
            }

            await uow.CompleteAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[FulfillmentRawConsumer] Error consuming message for OrderId: {OrderId}", context.Message?.OrderId);
            throw; // Re-throw to trigger MassTransit retry policy
        }
    }
}

/// <summary>
/// Envelope DTO for raw fulfillment-events messages.
/// Contains all possible fields from stock.reserved, stock.rejected, payment.authorized, payment.failed.
/// </summary>
public class FulfillmentRawMessage
{
    [JsonPropertyName("eventId")]
    public Guid EventId { get; set; }

    [JsonPropertyName("eventType")]
    public string EventType { get; set; } = string.Empty;

    [JsonPropertyName("orderId")]
    public Guid OrderId { get; set; }

    [JsonPropertyName("paymentId")]
    public Guid? PaymentId { get; set; }

    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }

    [JsonPropertyName("transactionId")]
    public string? TransactionId { get; set; }

    [JsonPropertyName("providerTransactionId")]
    public string? ProviderTransactionId { get; set; }

    [JsonPropertyName("refundTransactionId")]
    public string? RefundTransactionId { get; set; }

    [JsonPropertyName("providerRefundTransactionId")]
    public string? ProviderRefundTransactionId { get; set; }

    [JsonPropertyName("refundedAmount")]
    public decimal? RefundedAmount { get; set; }

    [JsonPropertyName("currency")]
    public string? Currency { get; set; }

    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }

    [JsonPropertyName("foodItemId")]
    public Guid? FoodItemId { get; set; }

    [JsonPropertyName("quantity")]
    public int? Quantity { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("correlationId")]
    public Guid CorrelationId { get; set; }

    [JsonPropertyName("occurredAt")]
    public DateTime? OccurredAt { get; set; }
}
