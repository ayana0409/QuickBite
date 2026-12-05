using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace QuickBite.Identity.Claims;

/// <summary>
/// Result of resolving scoped permissions for a principal and OAuth2 client/scope context.
/// </summary>
public sealed record ScopedPermissionResult(
    IReadOnlyList<string> GrantedPermissions,
    string PermissionVersion,
    bool IsOverage
);

/// <summary>
/// Resolves granted permissions filtered by OAuth2 scope/client policy and computes permission version.
/// </summary>
public interface IScopedPermissionResolver
{
    Task<ScopedPermissionResult> ResolveAsync(
        ClaimsPrincipal principal,
        string? clientId,
        IEnumerable<string> scopes,
        string? groupFilter = null);
}
