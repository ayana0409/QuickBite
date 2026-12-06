using System.Collections.Generic;

namespace QuickBite.Identity.Application.Contracts.Auth;

/// <summary>
/// Response payload for GET /api/auth/my-permissions used when JWT triggers perm_overage.
/// </summary>
public class MyPermissionsDto
{
    public string Sub { get; set; } = string.Empty;
    public string? ClientId { get; set; }
    public string Pver { get; set; } = string.Empty;
    public List<string> Permissions { get; set; } = new();
}
