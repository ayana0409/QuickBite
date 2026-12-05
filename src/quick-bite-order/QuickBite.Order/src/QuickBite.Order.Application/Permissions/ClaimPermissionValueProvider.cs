using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Security.Claims;

namespace QuickBite.Order.Permissions;

/// <summary>
/// Resolves Order permissions from JWT claims or falls back to Identity's
/// /api/auth/my-permissions endpoint when perm_overage is enabled.
/// </summary>
public class ClaimPermissionValueProvider : PermissionValueProvider
{
    public const string ProviderName = "Claim";
    private static readonly TimeSpan PermissionCacheTtl = TimeSpan.FromMinutes(5);

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ClaimPermissionValueProvider> _logger;

    public override string Name => ProviderName;

    public ClaimPermissionValueProvider(
        IPermissionStore permissionStore,
        IHttpContextAccessor httpContextAccessor,
        IHttpClientFactory httpClientFactory,
        IMemoryCache memoryCache,
        IConfiguration configuration,
        ILogger<ClaimPermissionValueProvider> logger)
        : base(permissionStore)
    {
        _httpContextAccessor = httpContextAccessor;
        _httpClientFactory = httpClientFactory;
        _memoryCache = memoryCache;
        _configuration = configuration;
        _logger = logger;
    }

    public override async Task<PermissionGrantResult> CheckAsync(PermissionValueCheckContext context)
    {
        var principal = context.Principal;
        if (principal == null || principal.Identity?.IsAuthenticated != true)
        {
            return PermissionGrantResult.Undefined;
        }

        // 1. If user is in Admin role, automatically grant permission
        if (IsAdminPrincipal(principal))
        {
            return PermissionGrantResult.Granted;
        }

        // 2. Resolve permissions from inline claims or overage endpoint
        var grantedList = await ResolveGrantedPermissionsAsync(principal);
        if (grantedList.Contains(context.Permission.Name))
        {
            return PermissionGrantResult.Granted;
        }

        return PermissionGrantResult.Undefined;
    }

    public override async Task<MultiplePermissionGrantResult> CheckAsync(PermissionValuesCheckContext context)
    {
        var result = new MultiplePermissionGrantResult();
        var principal = context.Principal;

        if (principal == null || principal.Identity?.IsAuthenticated != true)
        {
            foreach (var permission in context.Permissions)
            {
                result.Result.Add(permission.Name, PermissionGrantResult.Undefined);
            }
            return result;
        }

        var isAdmin = IsAdminPrincipal(principal);
        var grantedList = isAdmin
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : await ResolveGrantedPermissionsAsync(principal);

        foreach (var permission in context.Permissions)
        {
            if (isAdmin || grantedList.Contains(permission.Name))
            {
                result.Result.Add(permission.Name, PermissionGrantResult.Granted);
            }
            else
            {
                result.Result.Add(permission.Name, PermissionGrantResult.Undefined);
            }
        }

        return result;
    }

    private static bool IsAdminPrincipal(ClaimsPrincipal principal)
    {
        return principal.IsInRole("Admin")
            || principal.IsInRole("admin")
            || principal.HasClaim(c =>
                (c.Type == ClaimTypes.Role || c.Type == "role" || c.Type == "roles" || c.Type == AbpClaimTypes.Role)
                && string.Equals(c.Value, "Admin", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<HashSet<string>> ResolveGrantedPermissionsAsync(ClaimsPrincipal principal)
    {
        var isOverage = principal.HasClaim(c =>
            c.Type == "perm_overage" &&
            string.Equals(c.Value, "true", StringComparison.OrdinalIgnoreCase));

        if (isOverage)
        {
            return await ResolveOveragePermissionsAsync(principal);
        }

        var grantedList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var permissionsClaim = principal.FindFirst("permissions")?.Value;
        if (!string.IsNullOrWhiteSpace(permissionsClaim))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(permissionsClaim);
                if (parsed != null)
                {
                    foreach (var p in parsed)
                    {
                        grantedList.Add(p);
                    }
                }
            }
            catch
            {
                // Ignore malformed JSON permission claim
            }
        }

        foreach (var claim in principal.FindAll("permission"))
        {
            grantedList.Add(claim.Value);
        }

        return grantedList;
    }

    private async Task<HashSet<string>> ResolveOveragePermissionsAsync(ClaimsPrincipal principal)
    {
        var sub = principal.FindFirst("sub")?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? "anon";
        var pver = principal.FindFirst("pver")?.Value ?? "v0";
        var cacheKey = $"order:perms:{sub}:{pver}";

        if (_memoryCache.TryGetValue<HashSet<string>>(cacheKey, out var cached) && cached != null)
        {
            return cached;
        }

        var authHeader = _httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var identityBaseUrl = (
            _configuration["Identity:Url"]
            ?? _configuration["AuthServer:Authority"]
            ?? Environment.GetEnvironmentVariable("IDENTITY_URL")
            ?? principal.FindFirst("iss")?.Value
            ?? "http://localhost:44391"
        ).TrimEnd('/');

        try
        {
            var client = _httpClientFactory.CreateClient();
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{identityBaseUrl}/api/auth/my-permissions?group=Order");
            request.Headers.TryAddWithoutValidation("Authorization", authHeader);

            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Failed to resolve overage permissions from {IdentityUrl}: {StatusCode}",
                    identityBaseUrl,
                    response.StatusCode);
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var json = await response.Content.ReadAsStringAsync();
            var dto = JsonSerializer.Deserialize<MyPermissionsResponse>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            var resolved = new HashSet<string>(
                dto?.Permissions ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            _memoryCache.Set(cacheKey, resolved, PermissionCacheTtl);
            return resolved;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error resolving overage permissions from Identity service");
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed class MyPermissionsResponse
    {
        public List<string> Permissions { get; set; } = new();
    }
}
