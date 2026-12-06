using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Application.Contracts.Auth;
using QuickBite.Identity.Claims;

namespace QuickBite.Identity.Controllers;

/// <summary>
/// Exposes scoped permissions for the authenticated caller, supporting overage-claim fallback.
/// </summary>
[Authorize]
[Route("api/auth/my-permissions")]
public class MyPermissionsController : IdentityController
{
    private readonly IScopedPermissionResolver _scopedPermissionResolver;

    public MyPermissionsController(IScopedPermissionResolver scopedPermissionResolver)
    {
        _scopedPermissionResolver = scopedPermissionResolver;
    }

    [HttpGet]
    public async Task<MyPermissionsDto> GetAsync([FromQuery] string? group = null)
    {
        var sub = User.FindFirst("sub")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? string.Empty;

        var clientId = User.FindFirst("azp")?.Value
            ?? User.FindFirst("client_id")?.Value;

        var scopes = User.FindAll("oi_scp")
            .Select(c => c.Value)
            .Concat(User.FindAll("scope")
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var result = await _scopedPermissionResolver.ResolveAsync(User, clientId, scopes, group);

        return new MyPermissionsDto
        {
            Sub = sub,
            ClientId = clientId,
            Pver = result.PermissionVersion,
            Permissions = result.GrantedPermissions.ToList()
        };
    }
}
