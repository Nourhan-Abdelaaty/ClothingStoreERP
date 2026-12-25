using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Web;

public sealed class AccountAndUsersControllerTests
{
    private const string CurrentAdminId = "admin-current";

    private static IStringLocalizer<SharedResource> CreateLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<SharedResource>>();
    }

    private static (UsersController Controller, DefaultHttpContext Http) CreateUsersController(IUserManagementWorkflow workflow)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, CurrentAdminId),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                "Test"))
        };

        var controller = new UsersController(workflow, CreateLocalizer())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, new TestTempDataProvider())
        };
        return (controller, http);
    }

    private static AccountController CreateAccountController(IUserManagementWorkflow workflow)
    {
        var auth = Proxy.Create<IAuthenticationWorkflow>((_, _) => throw new NotSupportedException());
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, CurrentAdminId),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                "Test"))
        };

        return new AccountController(auth, workflow, CreateLocalizer())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, new TestTempDataProvider())
        };
    }

    [Fact]
    public void UsersController_EnforcesScreenPermission_AntiForgery_AndNoDeleteOrRegistration()
    {
        var type = typeof(UsersController);
        var authorize = type.GetCustomAttribute<ClothingStoreERP.Web.Authentication.HasScreenPermissionAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal(ScreenPermissions.AdminUsers, authorize!.ScreenKey);

        var postMethods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<HttpPostAttribute>() is not null)
            .ToList();
        Assert.NotEmpty(postMethods);
        Assert.All(postMethods, m => Assert.NotNull(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()));

        var declaredMethods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.DoesNotContain(declaredMethods, m => m.Name.Contains("Delete", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(declaredMethods, m => m.Name.Contains("Register", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(declaredMethods, m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null);
    }

    [Fact]
    public void AccountController_ChangePassword_RequiresAuthorize_AndAntiForgery()
    {
        var methods = typeof(AccountController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.Name == nameof(AccountController.ChangePassword))
            .ToList();

        Assert.Equal(2, methods.Count);
        Assert.All(methods, m => Assert.NotNull(m.GetCustomAttribute<AuthorizeAttribute>()));

        var post = methods.Single(m => m.GetCustomAttribute<HttpPostAttribute>() is not null);
        Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    [Fact]
    public void AddInfrastructure_RegistersDefaultTokenProviders_AndUserManagementWorkflow()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddInfrastructure("Server=(localdb)\\mssqllocaldb;Database=UnusedForDiCheck;Trusted_Connection=True;");

        Assert.Contains(services, d => d.ServiceType == typeof(IUserManagementWorkflow));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var tokenOptions = scope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>()
            .Value.Tokens;
        Assert.Contains(TokenOptions.DefaultProvider, tokenOptions.ProviderMap.Keys);
        var providerDescriptor = tokenOptions.ProviderMap[TokenOptions.DefaultProvider];
        Assert.Equal(typeof(DataProtectorTokenProvider<ApplicationUser>), providerDescriptor.ProviderType);
    }

    [Fact]
    public async Task ChangePassword_Failure_ClearsAllPasswordFields_AndAddsModelError()
    {
        var workflow = Proxy.Create<IUserManagementWorkflow>((m, _) => m?.Name switch
        {
            nameof(IUserManagementWorkflow.ChangeOwnPasswordAsync) => Task.FromResult(
                UserManagementResult.Validation(new UserManagementError("PasswordMismatch", "CurrentPassword"))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateAccountController(workflow);
        var model = new ChangePasswordViewModel
        {
            CurrentPassword = "WrongPassword1",
            NewPassword = "ValidNewPassword123",
            ConfirmPassword = "ValidNewPassword123"
        };

        var result = await controller.ChangePassword(model, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var returned = Assert.IsType<ChangePasswordViewModel>(view.Model);
        Assert.Empty(returned.CurrentPassword);
        Assert.Empty(returned.NewPassword);
        Assert.Empty(returned.ConfirmPassword);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task ResetPassword_SelfTarget_RedirectsToChangePassword()
    {
        var workflow = Proxy.Create<IUserManagementWorkflow>((_, _) => throw new NotSupportedException("Should not hit workflow for self-reset GET/POST."));
        var (controller, _) = CreateUsersController(workflow);

        var getResult = await controller.ResetPassword(CurrentAdminId, CancellationToken.None);
        var getRedirect = Assert.IsType<RedirectToActionResult>(getResult);
        Assert.Equal("ChangePassword", getRedirect.ActionName);
        Assert.Equal("Account", getRedirect.ControllerName);

        var postResult = await controller.ResetPassword(new ResetUserPasswordViewModel
        {
            UserId = CurrentAdminId,
            NewPassword = "ValidPassword123",
            ConfirmPassword = "ValidPassword123"
        }, CancellationToken.None);
        var postRedirect = Assert.IsType<RedirectToActionResult>(postResult);
        Assert.Equal("ChangePassword", postRedirect.ActionName);
        Assert.Equal("Account", postRedirect.ControllerName);
    }

    [Fact]
    public async Task CreateUser_PasswordPolicyFailure_ClearsPasswords_AndMapsField()
    {
        var workflow = Proxy.Create<IUserManagementWorkflow>((m, _) => m?.Name switch
        {
            nameof(IUserManagementWorkflow.GetRolesForSelectionAsync) => Task.FromResult<IReadOnlyList<RoleOptionResult>>([]),
            nameof(IUserManagementWorkflow.CreateAdminUserAsync) => Task.FromResult(
                UserManagementResult<string>.Validation(new UserManagementError("PasswordPolicy", "NewPassword"))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var (controller, _) = CreateUsersController(workflow);
        var model = new CreateUserViewModel
        {
            UserName = "manager",
            Email = "manager@example.com",
            Password = "short",
            ConfirmPassword = "short"
        };

        var result = await controller.Create(model, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var returned = Assert.IsType<CreateUserViewModel>(view.Model);
        Assert.Empty(returned.Password);
        Assert.Empty(returned.ConfirmPassword);
        Assert.True(controller.ModelState.ContainsKey(nameof(CreateUserViewModel.Password)));
    }

    [Theory]
    [InlineData("SelfDeactivation")]
    [InlineData("LastActiveAdmin")]
    public async Task SetActive_BlockedRule_SetsErrorTempData(string errorCode)
    {
        var workflow = Proxy.Create<IUserManagementWorkflow>((m, _) => m?.Name switch
        {
            nameof(IUserManagementWorkflow.SetUserActiveAsync) => Task.FromResult(
                UserManagementResult.ForbiddenRule(errorCode)),
            _ => throw new NotSupportedException(m?.Name)
        });

        var (controller, _) = CreateUsersController(workflow);
        var result = await controller.SetActive("target-user", false, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(UsersController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Theory]
    [InlineData("LockTimeout")]
    [InlineData("UnlockFailed")]
    public async Task ResetPassword_And_SetActive_MapNewErrorCodesToLocalizedMessages(string errorCode)
    {
        var workflow = Proxy.Create<IUserManagementWorkflow>((m, _) => m?.Name switch
        {
            nameof(IUserManagementWorkflow.SetUserActiveAsync) => Task.FromResult(UserManagementResult.Conflict(errorCode)),
            nameof(IUserManagementWorkflow.ResetPasswordAsync) => Task.FromResult(UserManagementResult.Failure(errorCode)),
            nameof(IUserManagementWorkflow.GetUserAsync) => Task.FromResult(
                UserManagementResult<UserSummaryResult>.Success(new UserSummaryResult("other", "other", "o@e.com", true, true, DateTimeOffset.UtcNow.AddMinutes(10), true))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var (controller, _) = CreateUsersController(workflow);
        if (errorCode == "LockTimeout")
        {
            var r = await controller.SetActive("other", false, CancellationToken.None);
            Assert.IsType<RedirectToActionResult>(r);
            Assert.Contains("concurrent", controller.TempData["Error"]!.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            var r = await controller.ResetPassword(new ResetUserPasswordViewModel
            {
                UserId = "other",
                NewPassword = "ValidPassword123",
                ConfirmPassword = "ValidPassword123",
                UnlockAccount = true
            }, CancellationToken.None);
            Assert.IsType<ViewResult>(r);
            Assert.False(controller.ModelState.IsValid);
        }
    }

    [Fact]
    public void UserViewModels_AllowBlankEmail_RequireUserName_AndValidateEmailFormatWhenProvided()
    {
        var createValid = new CreateUserViewModel
        {
            UserName = "cashier1",
            Email = null,
            RoleId = "role-1",
            Password = "ValidPassword123",
            ConfirmPassword = "ValidPassword123"
        };
        var createResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            createValid,
            new System.ComponentModel.DataAnnotations.ValidationContext(createValid),
            createResults,
            validateAllProperties: true));

        var createMissingUserName = new CreateUserViewModel
        {
            UserName = "",
            Email = null,
            RoleId = "role-1",
            Password = "ValidPassword123",
            ConfirmPassword = "ValidPassword123"
        };
        var missingUserResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            createMissingUserName,
            new System.ComponentModel.DataAnnotations.ValidationContext(createMissingUserName),
            missingUserResults,
            validateAllProperties: true));
        Assert.Contains(missingUserResults, r => r.MemberNames.Contains(nameof(CreateUserViewModel.UserName)));

        var createInvalidEmail = new CreateUserViewModel
        {
            UserName = "cashier1",
            Email = "not-an-email",
            RoleId = "role-1",
            Password = "ValidPassword123",
            ConfirmPassword = "ValidPassword123"
        };
        var invalidEmailResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            createInvalidEmail,
            new System.ComponentModel.DataAnnotations.ValidationContext(createInvalidEmail),
            invalidEmailResults,
            validateAllProperties: true));
        Assert.Contains(invalidEmailResults, r => r.MemberNames.Contains(nameof(CreateUserViewModel.Email)));

        var editValid = new EditUserViewModel
        {
            UserId = "user-1",
            UserName = "cashier1",
            Email = null,
            RoleId = "role-1"
        };
        var editResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            editValid,
            new System.ComponentModel.DataAnnotations.ValidationContext(editValid),
            editResults,
            validateAllProperties: true));
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _data = new();
        public IDictionary<string, object?> LoadTempData(HttpContext context) => new Dictionary<string, object?>(_data);
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _data = new(values);
    }

    public class Proxy : DispatchProxy
    {
        private Func<MethodInfo?, object?[]?, object?>? _handler;

        public static T Create<T>(Func<MethodInfo?, object?[]?, object?> handler) where T : class
        {
            var proxy = DispatchProxy.Create<T, Proxy>();
            ((Proxy)(object)proxy)._handler = handler;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            _handler?.Invoke(targetMethod, args);
    }
}
