using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

public sealed class RoleListViewModel
{
    public IReadOnlyList<RoleSummaryResult> Roles { get; set; } = [];
    public int TotalScreensCount { get; set; } = ScreenPermissionCatalog.AllKeys.Count;
}

public sealed class RoleFormViewModel
{
    public string? RoleId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Users_Error_ValidationRequired))]
    [StringLength(256)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    public bool IsSystemRole { get; set; }

    public List<string> SelectedScreens { get; set; } = [];

    public IReadOnlyList<ScreenGroupDefinition> ScreenGroups { get; set; } = ScreenPermissionCatalog.Groups;
}
