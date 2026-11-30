using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Web.Models;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class LoginViewModelTests
{
    [Fact]
    public void MissingIdentifierIsRejectedWithFieldSpecificValidation()
    {
        var model = new LoginViewModel { Password = "Correct-Pass123" };

        var results = Validate(model);

        Assert.Contains(results, result => result.MemberNames.Contains(nameof(LoginViewModel.Identifier)));
    }

    [Fact]
    public void MissingPasswordIsRejectedWithFieldSpecificValidation()
    {
        var model = new LoginViewModel { Identifier = "admin" };

        var results = Validate(model);

        Assert.Contains(results, result => result.MemberNames.Contains(nameof(LoginViewModel.Password)));
    }

    [Fact]
    public void MissingCredentialsAreRejectedIndependently()
    {
        var results = Validate(new LoginViewModel());

        Assert.Contains(results, result => result.MemberNames.Contains(nameof(LoginViewModel.Identifier)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(LoginViewModel.Password)));
    }

    [Fact]
    public void ValidCredentialsPassRequiredFieldValidation()
    {
        var results = Validate(new LoginViewModel
        {
            Identifier = "admin@example.test",
            Password = "Correct-Pass123"
        });

        Assert.Empty(results);
    }

    [Fact]
    public void ValidationMessagesDoNotEchoSubmittedPassword()
    {
        const string password = "Sensitive-Example123";
        var results = Validate(new LoginViewModel { Password = password });

        Assert.DoesNotContain(password, string.Join(' ', results.Select(result => result.ErrorMessage)));
    }

    private static List<ValidationResult> Validate(LoginViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }
}
