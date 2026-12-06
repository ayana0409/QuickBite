using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using QuickBite.Identity.OpenIddict;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;

namespace QuickBite.Identity.Claims;

/// <summary>
/// Resolves user/client permissions filtered by requested OAuth2 scopes (with ClientId fallback),
/// strips built-in ABP permissions unless explicitly enabled, and computes the permission version hash.
/// </summary>
public class ScopedPermissionResolver : IScopedPermissionResolver, ITransientDependency
{
    private static readonly HashSet<string> StandardOidcScopes = new(StringComparer.OrdinalIgnoreCase)
    {
        "openid",
        "profile",
        "email",
        "phone",
        "address",
        "roles",
        "offline_access"
    };

    private const string GenericIdentityScope = "Identity";

    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IConfiguration _configuration;
    private readonly OpenIddictTokenOptimizationOptions _options;

    public ScopedPermissionResolver(
        IPermissionDefinitionManager permissionDefinitionManager,
        IPermissionChecker permissionChecker,
        IConfiguration configuration,
        IOptions<OpenIddictTokenOptimizationOptions> options)
    {
        _permissionDefinitionManager = permissionDefinitionManager;
        _permissionChecker = permissionChecker;
        _configuration = configuration;
        _options = options.Value;
    }

    public async Task<ScopedPermissionResult> ResolveAsync(
        ClaimsPrincipal principal,
        string? clientId,
        IEnumerable<string> scopes,
        string? groupFilter = null)
    {
        var scopeConfigs = _configuration
            .GetSection("OpenIddict:Scopes")
            .Get<List<OpenIddictScopeConfig>>() ?? new List<OpenIddictScopeConfig>();

        var clientConfigs = _configuration
            .GetSection("OpenIddict:Applications:Clients")
            .Get<List<OpenIddictClientConfig>>() ?? new List<OpenIddictClientConfig>();

        var clientConfig = !string.IsNullOrWhiteSpace(clientId)
            ? clientConfigs.FirstOrDefault(c => string.Equals(c.ClientId, clientId, StringComparison.OrdinalIgnoreCase))
            : null;

        var customScopes = (scopes ?? Array.Empty<string>())
            .Where(s => !string.IsNullOrWhiteSpace(s) && !StandardOidcScopes.Contains(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var allowedGroups = ResolveAllowedGroups(customScopes, scopeConfigs, clientConfig);
        var abpBuiltInSet = new HashSet<string>(_options.AbpBuiltInGroups, StringComparer.OrdinalIgnoreCase);
        var includeAbpBuiltIn = clientConfig?.IncludeAbpBuiltInPermissions == true;

        var groups = await _permissionDefinitionManager.GetGroupsAsync();

        var candidateNames = groups
            .Where(group => IsGroupAllowed(group.Name, allowedGroups, abpBuiltInSet, includeAbpBuiltIn, groupFilter))
            .SelectMany(group => group.GetPermissionsWithChildren())
            .Select(permission => permission.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var grantedPermissions = new List<string>();
        if (candidateNames.Length > 0)
        {
            // Single batch check avoids N+1 permission store queries per token issuance
            var checkResult = await _permissionChecker.IsGrantedAsync(principal, candidateNames);
            grantedPermissions = checkResult.Result
                .Where(kv => kv.Value == PermissionGrantResult.Granted)
                .Select(kv => kv.Key)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
        }

        var permissionVersion = ComputePermissionVersion(principal, grantedPermissions);
        var maxInline = clientConfig?.MaxInlinePermissions ?? _options.DefaultMaxInlinePermissions;
        var isOverage = maxInline > 0 && grantedPermissions.Count > maxInline;

        return new ScopedPermissionResult(grantedPermissions, permissionVersion, isOverage);
    }

    private static HashSet<string>? ResolveAllowedGroups(
        IReadOnlyList<string> customScopes,
        IReadOnlyList<OpenIddictScopeConfig> scopeConfigs,
        OpenIddictClientConfig? clientConfig)
    {
        // 1. Prefer project-specific scopes (excluding the shared generic "Identity" scope)
        var specificScopeGroups = scopeConfigs
            .Where(sc => !string.IsNullOrWhiteSpace(sc.Name)
                && !string.Equals(sc.Name, GenericIdentityScope, StringComparison.OrdinalIgnoreCase)
                && customScopes.Contains(sc.Name, StringComparer.OrdinalIgnoreCase)
                && sc.AllowedPermissionGroups.Count > 0)
            .SelectMany(sc => sc.AllowedPermissionGroups)
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (specificScopeGroups.Count > 0)
        {
            return specificScopeGroups;
        }

        // 2. Fallback to ClientId configuration when only generic "Identity" scope (or no specific scope) is requested
        if (clientConfig != null && clientConfig.AllowedPermissionGroups.Count > 0)
        {
            return clientConfig.AllowedPermissionGroups
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        // 3. Fallback to generic "Identity" scope mapping if configured and client has no explicit groups
        var identityScopeGroups = scopeConfigs
            .Where(sc => string.Equals(sc.Name, GenericIdentityScope, StringComparison.OrdinalIgnoreCase)
                && customScopes.Contains(sc.Name, StringComparer.OrdinalIgnoreCase)
                && sc.AllowedPermissionGroups.Count > 0)
            .SelectMany(sc => sc.AllowedPermissionGroups)
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (identityScopeGroups.Count > 0)
        {
            return identityScopeGroups;
        }

        // 4. Null means allow all non-built-in custom groups for unconfigured clients
        return null;
    }

    private static bool IsGroupAllowed(
        string groupName,
        HashSet<string>? allowedGroups,
        HashSet<string> abpBuiltInSet,
        bool includeAbpBuiltIn,
        string? groupFilter)
    {
        if (!string.IsNullOrWhiteSpace(groupFilter) &&
            !string.Equals(groupName, groupFilter.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (abpBuiltInSet.Contains(groupName))
        {
            return includeAbpBuiltIn;
        }

        return allowedGroups == null || allowedGroups.Contains(groupName);
    }

    private static string ComputePermissionVersion(ClaimsPrincipal principal, IReadOnlyList<string> grantedPermissions)
    {
        var securityStamp = principal.FindFirst("AspNet.Identity.SecurityStamp")?.Value
            ?? principal.FindFirst("security_stamp")?.Value
            ?? string.Empty;

        var payload = $"{securityStamp}|{string.Join(",", grantedPermissions)}";
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hashBytes[..4]).ToLowerInvariant();
    }
}
