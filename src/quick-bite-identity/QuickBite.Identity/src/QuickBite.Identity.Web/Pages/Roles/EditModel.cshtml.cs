using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Validation;
using AbpIdentityPermissions = Volo.Abp.Identity.IdentityPermissions;

namespace QuickBite.Identity.Web.Pages.Roles;

[Authorize(AbpIdentityPermissions.Roles.Default)]
public class EditModel : AbpPageModel
{
    private readonly IIdentityRoleAppService _roleService;
    private readonly IPermissionAppService _permissionAppService;

    public EditModel(
        IIdentityRoleAppService roleService,
        IPermissionAppService permissionAppService)
    {
        _roleService = roleService;
        _permissionAppService = permissionAppService;
    }

    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; }

    [BindProperty]
    public IdentityRoleUpdateDto Information { get; set; } = new();

    [BindProperty]
    public List<string> SelectedPermissions { get; set; } = new();

    public List<PermissionGroupDto> PermissionGroups { get; set; } = new();

    public bool CanUpdate { get; private set; }
    public bool CanManagePermissions { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        CanUpdate = await AuthorizationService.IsGrantedAsync(AbpIdentityPermissions.Roles.Update);
        CanManagePermissions = await AuthorizationService.IsGrantedAsync(AbpIdentityPermissions.Roles.ManagePermissions);

        if (!CanUpdate && !CanManagePermissions)
        {
            return Redirect("/access-denied");
        }

        await LoadInformationAsync();

        if (CanManagePermissions)
        {
            await LoadPermissionsAsync();
        }

        return Page();
    }

    private async Task LoadInformationAsync()
    {
        var role = await _roleService.GetAsync(Id);
        Information = new IdentityRoleUpdateDto
        {
            Name = role.Name,
            IsDefault = role.IsDefault,
            IsPublic = role.IsPublic
        };
    }

    private async Task LoadPermissionsAsync()
    {
        var role = await _roleService.GetAsync(Id);

        var result = await _permissionAppService.GetAsync(
            "R",
            role.Name
        );

        PermissionGroups = result.Groups.ToList();

        SelectedPermissions = result.Groups
            .SelectMany(x => x.Permissions)
            .Where(x => x.IsGranted)
            .Select(x => x.Name)
            .ToList();
    }

    // ==================== TAB INFORMATION ====================
    public async Task<IActionResult> OnPostInformationAsync()
    {
        await AuthorizationService.CheckAsync(AbpIdentityPermissions.Roles.Update);
        CanUpdate = true;
        CanManagePermissions = await AuthorizationService.IsGrantedAsync(AbpIdentityPermissions.Roles.ManagePermissions);

        if (!ModelState.IsValid)
        {
            if (CanManagePermissions)
            {
                await LoadPermissionsAsync();
            }
            return Page();
        }

        try
        {
            await _roleService.UpdateAsync(Id, Information);
            Alerts.Success("Role information updated successfully.");
            return RedirectToPage(new { id = Id });
        }
        catch (AbpValidationException ex)
        {
            foreach (var error in ex.ValidationErrors)
            {
                ModelState.AddModelError($"Information.{error.MemberNames}", error.ErrorMessage ?? "Validation error");
            }
            if (CanManagePermissions)
            {
                await LoadPermissionsAsync();
            }
            return Page();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            if (CanManagePermissions)
            {
                await LoadPermissionsAsync();
            }
            return Page();
        }
    }

    // ==================== TAB PERMISSIONS ====================
    public async Task<IActionResult> OnPostPermissionsAsync()
    {
        await AuthorizationService.CheckAsync(AbpIdentityPermissions.Roles.ManagePermissions);
        CanUpdate = await AuthorizationService.IsGrantedAsync(AbpIdentityPermissions.Roles.Update);
        CanManagePermissions = true;

        try
        {
            // Retrieve role information
            var role = await _roleService.GetAsync(Id);

            // Load all permissions for the role
            var permissionResult = await _permissionAppService.GetAsync(
                RolePermissionValueProvider.ProviderName,
                role.Name
            );

            // Map to permission update DTO
            var updateDto = new UpdatePermissionsDto
            {
                Permissions = permissionResult.Groups
                    .SelectMany(g => g.Permissions)
                    .Select(p => new UpdatePermissionDto
                    {
                        Name = p.Name,
                        IsGranted = SelectedPermissions.Contains(p.Name)
                    })
                    .ToArray()
            };

            // Update role permissions
            await _permissionAppService.UpdateAsync(
                RolePermissionValueProvider.ProviderName,
                role.Name,
                updateDto
            );

            Alerts.Success("Permissions updated successfully.");

            return RedirectToPage(new { id = Id });
        }
        catch (AbpValidationException ex)
        {
            foreach (var error in ex.ValidationErrors)
            {
                ModelState.AddModelError(
                    string.Empty,
                    error.ErrorMessage ?? "Validation error"
                );
            }

            await LoadInformationAsync();
            await LoadPermissionsAsync();

            return Page();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(
                string.Empty,
                ex.Message
            );

            await LoadInformationAsync();
            await LoadPermissionsAsync();

            return Page();
        }
    }
}