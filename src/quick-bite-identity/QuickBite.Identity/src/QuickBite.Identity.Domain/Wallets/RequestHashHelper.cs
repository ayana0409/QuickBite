using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Volo.Abp;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Provides idempotency key validation and canonical SHA-256 request fingerprinting.
/// </summary>
public static class RequestHashHelper
{
    private static readonly Regex IdempotencyKeyRegex = new(
        WalletConsts.IdempotencyKeyPattern,
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Validates the required Idempotency-Key header format and returns its trimmed value.
    /// </summary>
    public static string ValidateAndNormalizeIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new BusinessException(IdentityDomainErrorCodes.MissingIdempotencyKey);
        }

        var normalized = idempotencyKey.Trim();
        if (!IdempotencyKeyRegex.IsMatch(normalized))
        {
            throw new BusinessException(IdentityDomainErrorCodes.MissingIdempotencyKey);
        }

        return normalized;
    }

    /// <summary>
    /// Computes a deterministic lowercase 64-char SHA-256 hex digest of normalized financial operation parameters.
    /// </summary>
    public static string ComputeHash(
        string operationName,
        Guid userId,
        string? assetType,
        decimal? amount,
        long? points,
        Guid? originalTransactionId = null,
        string? referenceType = null,
        string? referenceId = null)
    {
        var canonical = string.Join("|",
            operationName.Trim().ToUpperInvariant(),
            userId.ToString("D", CultureInfo.InvariantCulture),
            assetType?.Trim().ToUpperInvariant() ?? string.Empty,
            amount.HasValue ? amount.Value.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty,
            points.HasValue ? points.Value.ToString(CultureInfo.InvariantCulture) : string.Empty,
            originalTransactionId.HasValue ? originalTransactionId.Value.ToString("D", CultureInfo.InvariantCulture) : string.Empty,
            referenceType?.Trim().ToUpperInvariant() ?? string.Empty,
            referenceId?.Trim() ?? string.Empty);

        var bytes = Encoding.UTF8.GetBytes(canonical);
        var hashBytes = SHA256.HashData(bytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
