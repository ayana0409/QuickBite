using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuickBite.Order.Domain.Orders.Billing;
using Volo.Abp;

namespace QuickBite.Order.Infrastructure.Billing;

/// <summary>
/// HTTP client integration for QuickSign Go Crypto Engine (PDF signing and signed document download).
/// </summary>
public class QuickSignHttpClient : IQuickSignClient
{
    private const string ApiKeyHeaderName = "X-API-Key";
    private const string DocumentIdHeaderName = "X-Document-Id";
    private const string DocumentCodeHeaderName = "X-Document-Code";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Default coordinate placement matching the reserved bottom-right footer zone of QuestPdfOrderBillGenerator
    private static readonly string DefaultAppearanceJson = JsonSerializer.Serialize(new
    {
        paperSize = "A4_PORTRAIT",
        mode = "COORDINATE",
        coordinate = new
        {
            pageTarget = "LAST",
            xRatio = 0.60,
            yRatio = 0.05,
            widthPt = 200,
            heightPt = 60
        },
        includeVerifyLink = true
    });

    private readonly HttpClient _httpClient;
    private readonly QuickSignOptions _options;
    private readonly ILogger<QuickSignHttpClient> _logger;

    public QuickSignHttpClient(
        HttpClient httpClient,
        IOptions<QuickSignOptions> options,
        ILogger<QuickSignHttpClient> logger)
    {
        _httpClient = httpClient;
        _options = options?.Value ?? new QuickSignOptions();
        _logger = logger;
    }

    public async Task<QuickSignPdfResult> SignPdfAsync(
        QuickSignPdfRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureConfigured();

        if (request.PdfBytes == null || request.PdfBytes.Length == 0)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
                message: "Cannot send an empty PDF payload to QuickSign.");
        }

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(request.PdfBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var fileName = string.IsNullOrWhiteSpace(request.FileName) ? "order_bill.pdf" : request.FileName;
        form.Add(fileContent, "file", fileName);

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? _options.DefaultReason : request.Reason.Trim();
        var location = string.IsNullOrWhiteSpace(request.Location) ? _options.DefaultLocation : request.Location.Trim();
        form.Add(new StringContent(reason, Encoding.UTF8), "reason");
        form.Add(new StringContent(location, Encoding.UTF8), "location");

        var certificateId = !string.IsNullOrWhiteSpace(request.CertificateId)
            ? request.CertificateId.Trim()
            : _options.CertificateId?.Trim();
        if (!string.IsNullOrWhiteSpace(certificateId))
        {
            form.Add(new StringContent(certificateId, Encoding.UTF8), "certificateId");
        }

        var appearance = string.IsNullOrWhiteSpace(request.AppearanceJson)
            ? DefaultAppearanceJson
            : request.AppearanceJson;
        form.Add(new StringContent(appearance, Encoding.UTF8), "appearance");

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/v1/sign/pdf")
        {
            Content = form
        };
        httpRequest.Headers.TryAddWithoutValidation(ApiKeyHeaderName, _options.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogError(ex, "Failed to connect to QuickSign while signing PDF {FileName}", fileName);
            throw new BusinessException(
                code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
                message: "QuickSign service is currently unavailable.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                await ThrowMappedQuickSignErrorAsync(response, isDownloadOperation: false, cancellationToken);
            }

            var documentId = TryGetHeader(response, DocumentIdHeaderName);
            var documentCode = TryGetHeader(response, DocumentCodeHeaderName);
            var signedBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(documentCode))
            {
                _logger.LogError(
                    "QuickSign /api/v1/sign/pdf response missed X-Document-Code header. DocumentId={DocumentId}",
                    documentId);
                throw new BusinessException(
                    code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
                    message: "QuickSign returned an incomplete signing response.");
            }

            if (string.IsNullOrWhiteSpace(documentId))
            {
                _logger.LogWarning(
                    "QuickSign /api/v1/sign/pdf response did not include X-Document-Id header. Falling back to DocumentCode={DocumentCode}.",
                    documentCode);
            }

            return new QuickSignPdfResult(documentId ?? string.Empty, documentCode, signedBytes, fileName);
        }
    }

    public Task<QuickSignDownloadedFile> DownloadDocumentByIdAsync(
        string documentId,
        CancellationToken cancellationToken = default)
    {
        Check.NotNullOrWhiteSpace(documentId, nameof(documentId));
        var relativePath = $"api/v1/documents/{Uri.EscapeDataString(documentId.Trim())}/download";
        return DownloadWithRetryAsync(relativePath, documentId.Trim(), string.Empty, cancellationToken);
    }

    public Task<QuickSignDownloadedFile> DownloadDocumentByCodeAsync(
        string documentCode,
        CancellationToken cancellationToken = default)
    {
        Check.NotNullOrWhiteSpace(documentCode, nameof(documentCode));
        var normalizedCode = documentCode.Trim().ToUpperInvariant();
        var relativePath = $"api/v1/documents/code/{Uri.EscapeDataString(normalizedCode)}/download";
        return DownloadWithRetryAsync(relativePath, string.Empty, normalizedCode, cancellationToken);
    }

    private async Task<QuickSignDownloadedFile> DownloadWithRetryAsync(
        string relativePath,
        string fallbackDocumentId,
        string fallbackDocumentCode,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var maxRetries = Math.Max(0, _options.DownloadRetryCount);
        for (int attempt = 0; attempt <= maxRetries; attempt++)
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, relativePath);
            httpRequest.Headers.TryAddWithoutValidation(ApiKeyHeaderName, _options.ApiKey);

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogError(ex, "Failed to connect to QuickSign while downloading {Path}", relativePath);
                throw new BusinessException(
                    code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
                    message: "QuickSign service is currently unavailable.");
            }

            using (response)
            {
                // QuickSign returns 503 with Retry-After during the async S3 upload window right after signing
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < maxRetries)
                {
                    var delay = ResolveRetryDelay(response);
                    _logger.LogWarning(
                        "QuickSign returned 503 for {Path} (attempt {Attempt}/{MaxAttempts}). Retrying in {DelayMs}ms.",
                        relativePath,
                        attempt + 1,
                        maxRetries + 1,
                        delay.TotalMilliseconds);

                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, cancellationToken);
                    }
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    await ThrowMappedQuickSignErrorAsync(response, isDownloadOperation: true, cancellationToken);
                }

                var contentBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                var docId = TryGetHeader(response, DocumentIdHeaderName) ?? fallbackDocumentId;
                var docCode = TryGetHeader(response, DocumentCodeHeaderName) ?? fallbackDocumentCode;
                var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/pdf";
                var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                    ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                    ?? $"{(string.IsNullOrWhiteSpace(docCode) ? "QuickBite_Bill" : docCode)}.pdf";

                return new QuickSignDownloadedFile(docId, docCode, fileName, contentType, contentBytes);
            }
        }

        throw new BusinessException(
            code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
            message: "QuickSign document storage is temporarily unavailable.");
    }

    private TimeSpan ResolveRetryDelay(HttpResponseMessage response)
    {
        var maxSeconds = Math.Max(0, _options.MaxRetryAfterSeconds);
        if (maxSeconds == 0)
            return TimeSpan.Zero;

        if (response.Headers.RetryAfter?.Delta is TimeSpan delta && delta > TimeSpan.Zero)
        {
            var clampedSeconds = Math.Min(delta.TotalSeconds, maxSeconds);
            return TimeSpan.FromSeconds(clampedSeconds);
        }

        return TimeSpan.FromSeconds(Math.Min(2, maxSeconds));
    }

    private async Task ThrowMappedQuickSignErrorAsync(
        HttpResponseMessage response,
        bool isDownloadOperation,
        CancellationToken cancellationToken)
    {
        var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);
        QuickSignErrorResponse? errorPayload = null;
        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                errorPayload = JsonSerializer.Deserialize<QuickSignErrorResponse>(rawBody, JsonOptions);
            }
            catch
            {
                // Ignore non-JSON error bodies
            }
        }

        _logger.LogWarning(
            "QuickSign request failed with HTTP {StatusCode}. ErrorCode={ErrorCode}, TraceId={TraceId}",
            (int)response.StatusCode,
            errorPayload?.ErrorCode,
            errorPayload?.TraceId);

        if (isDownloadOperation && response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.BillNotIssued,
                message: "Signed electronic bill could not be found in QuickSign.");
        }

        throw new BusinessException(
            code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
            message: $"QuickSign operation failed ({errorPayload?.ErrorCode ?? response.StatusCode.ToString()}).")
            .WithData("QuickSignErrorCode", errorPayload?.ErrorCode ?? string.Empty)
            .WithData("QuickSignTraceId", errorPayload?.TraceId ?? string.Empty);
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.QuickSignServiceUnavailable,
                message: "QuickSign API key is not configured.");
        }
    }

    private static string? TryGetHeader(HttpResponseMessage response, string headerName)
    {
        if (response.Headers.TryGetValues(headerName, out var values))
        {
            return values.FirstOrDefault()?.Trim();
        }
        return null;
    }
}
