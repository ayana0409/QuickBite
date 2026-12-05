using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using QuickBite.Identity.Claims;
using QuickBite.Identity.OpenIddict;

namespace QuickBite.Identity.Web.OpenIddict;

/// <summary>
/// OpenIddict ProcessSignIn handler that separates access/id token claim destinations
/// and attaches scope/client-filtered permissions (or overage claims) to access tokens.
/// </summary>
public sealed class ScopedPermissionOpenIddictHandler
    : IOpenIddictServerHandler<OpenIddictServerEvents.ProcessSignInContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; }
        = OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.ProcessSignInContext>()
            .UseScopedHandler<ScopedPermissionOpenIddictHandler>()
            // Must run BEFORE PrepareAccessTokenPrincipal / GenerateAccessToken so claim edits & destinations take effect
            .SetOrder(OpenIddictServerHandlers.PrepareAccessTokenPrincipal.Descriptor.Order - 100)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    private readonly IScopedPermissionResolver _scopedPermissionResolver;
    private readonly OpenIddictTokenOptimizationOptions _options;

    public ScopedPermissionOpenIddictHandler(
        IScopedPermissionResolver scopedPermissionResolver,
        IOptions<OpenIddictTokenOptimizationOptions> options)
    {
        _scopedPermissionResolver = scopedPermissionResolver;
        _options = options.Value;
    }

    public async ValueTask HandleAsync(OpenIddictServerEvents.ProcessSignInContext context)
    {
        if (context.Principal?.Identity is not ClaimsIdentity identity)
        {
            return;
        }

        // 1. Strip excluded profile claims from access_token while preserving id_token / userinfo
        var excludedClaims = new HashSet<string>(_options.AccessTokenExcludedClaims, StringComparer.OrdinalIgnoreCase);
        if (excludedClaims.Count > 0)
        {
            foreach (var claim in context.Principal.Claims)
            {
                if (!excludedClaims.Contains(claim.Type))
                {
                    continue;
                }

                var remainingDestinations = claim.GetDestinations()
                    .Where(d => !string.Equals(d, OpenIddictConstants.Destinations.AccessToken, StringComparison.Ordinal))
                    .ToArray();

                claim.SetDestinations(remainingDestinations);
            }
        }

        // 2. Remove stale permission/overage claims (important for refresh_token flows)
        RemoveClaims(identity, "permissions", "perm_overage", "pver");

        // 3. Resolve scoped permissions based on request ClientId and granted Scopes
        var clientId = context.Request?.ClientId
            ?? context.Principal.GetClaim(OpenIddictConstants.Claims.AuthorizedParty)
            ?? context.Principal.GetClaim("client_id");

        var scopes = context.Principal.GetScopes();
        var result = await _scopedPermissionResolver.ResolveAsync(context.Principal, clientId, scopes);

        var pverClaim = new Claim("pver", result.PermissionVersion);
        pverClaim.SetDestinations(OpenIddictConstants.Destinations.AccessToken);
        identity.AddClaim(pverClaim);

        if (result.IsOverage)
        {
            var overageClaim = new Claim("perm_overage", "true", ClaimValueTypes.Boolean);
            overageClaim.SetDestinations(OpenIddictConstants.Destinations.AccessToken);
            identity.AddClaim(overageClaim);
        }
        else
        {
            // Keep serialized JSON array format for 100% backward compatibility with existing consumers
            var permissionsClaim = new Claim("permissions", JsonSerializer.Serialize(result.GrantedPermissions));
            permissionsClaim.SetDestinations(OpenIddictConstants.Destinations.AccessToken);
            identity.AddClaim(permissionsClaim);
        }
    }

    private static void RemoveClaims(ClaimsIdentity identity, params string[] claimTypes)
    {
        var toRemove = claimTypes
            .SelectMany(identity.FindAll)
            .ToList();

        foreach (var claim in toRemove)
        {
            identity.RemoveClaim(claim);
        }
    }
}
