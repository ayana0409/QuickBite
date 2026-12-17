namespace QuickBite.Order.Domain.Orders.Billing;

/// <summary>
/// Configuration options for integrating with the QuickSign digital signature platform.
/// </summary>
public class QuickSignOptions
{
    public const string SectionName = "QuickSign";

    public string BaseUrl { get; set; } = "http://localhost:5001";

    public string ApiKey { get; set; } = string.Empty;

    public string? CertificateId { get; set; }

    public int TimeoutSeconds { get; set; } = 30;

    public int DownloadRetryCount { get; set; } = 3;

    public int MaxRetryAfterSeconds { get; set; } = 5;

    public string DefaultReason { get; set; } = "QuickBite Electronic Receipt";

    public string DefaultLocation { get; set; } = "Vietnam";
}
