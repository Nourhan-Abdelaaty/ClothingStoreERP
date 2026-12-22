using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

public sealed class InitialSetupViewModel
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.InitialSetup_RequiredUsername))]
    [StringLength(256, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.InitialSetup_StringLengthUsername))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.InitialSetup_UsernameLabel))]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.InitialSetup_RequiredPassword))]
    [DataType(DataType.Password)]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.InitialSetup_PasswordLabel))]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.InitialSetup_RequiredConfirmPassword))]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_ComparePasswords))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.InitialSetup_ConfirmPasswordLabel))]
    public string ConfirmPassword { get; set; } = string.Empty;

    public bool CanCreateAdmin { get; set; }

    public string? StatusMessage { get; set; }

    public bool CanProvisionDefaultWarehouse { get; set; }

    public string? DefaultWarehouseStatusMessage { get; set; }

    public bool DefaultWarehouseIsError { get; set; }

    public bool DefaultWarehouseIsSuccess { get; set; }

    public bool CanProvisionAccountingSeed { get; set; }

    public string? AccountingSeedStatusMessage { get; set; }

    public bool AccountingSeedIsError { get; set; }

    public bool AccountingSeedIsSuccess { get; set; }
}
