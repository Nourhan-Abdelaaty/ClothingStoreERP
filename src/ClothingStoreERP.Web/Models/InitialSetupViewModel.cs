using System.ComponentModel.DataAnnotations;

namespace ClothingStoreERP.Web.Models;

public sealed class InitialSetupViewModel
{
    [Required(ErrorMessage = "Username is required.")]
    [StringLength(256, ErrorMessage = "Username cannot exceed 256 characters.")]
    [Display(Name = "Username")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm Password is required.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Password and confirmation do not match.")]
    [Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public bool CanCreateAdmin { get; set; }

    public string? StatusMessage { get; set; }
}
