using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

public sealed class LoginViewModel
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Login_RequiredIdentifier))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Login_IdentifierLabel))]
    public string Identifier { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Login_RequiredPassword))]
    [DataType(DataType.Password)]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Login_PasswordLabel))]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}
