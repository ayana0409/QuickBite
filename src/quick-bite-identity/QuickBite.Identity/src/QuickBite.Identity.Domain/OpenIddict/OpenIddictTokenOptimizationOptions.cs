using System.Collections.Generic;

namespace QuickBite.Identity.OpenIddict;

/// <summary>
/// Configuration options controlling JWT claim filtering, destination separation,
/// and permission overage behavior in OpenIddict.
/// </summary>
public class OpenIddictTokenOptimizationOptions
{
    public const string SectionName = "OpenIddict:TokenOptimization";

    /// <summary>
    /// Maximum number of permissions embedded inline in an access token.
    /// Set to 0 or negative to disable overage mode (always inline).
    /// </summary>
    public int DefaultMaxInlinePermissions { get; set; } = 0;

    /// <summary>
    /// Built-in ABP permission group names excluded by default unless
    /// a client explicitly sets IncludeAbpBuiltInPermissions = true.
    /// </summary>
    public List<string> AbpBuiltInGroups { get; set; } = new()
    {
        "AbpIdentity",
        "SettingManagement",
        "FeatureManagement",
        "TenantManagement",
        "AbpTenantManagement",
        "AuditLogging"
    };

    /// <summary>
    /// Profile claim types stripped from access_token (kept in id_token and /connect/userinfo).
    /// </summary>
    public List<string> AccessTokenExcludedClaims { get; set; } = new()
    {
        "phone_number",
        "phone_number_verified",
        "address",
        "given_name",
        "family_name",
        "name"
    };
}
