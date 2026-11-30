using ClothingStoreERP.Application.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClothingStoreERP.Infrastructure.Identity;

public sealed class IdentityAuthenticationWorkflow : IAuthenticationWorkflow
{
    private const string AdminRoleName = "Admin";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    public IdentityAuthenticationWorkflow(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
    }

    public async Task<AuthenticationResult> SignInAsync(
        string identifier,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(password))
        {
            return AuthenticationResult.Failure;
        }

        var user = await ResolveUserAsync(identifier, cancellationToken);
        if (user is null)
        {
            return AuthenticationResult.Failure;
        }

        var passwordResult = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!passwordResult.Succeeded)
        {
            return AuthenticationResult.Failure;
        }

        if (!user.IsActive || !await _userManager.IsInRoleAsync(user, AdminRoleName))
        {
            return AuthenticationResult.Failure;
        }

        await _signInManager.SignInAsync(
            user,
            new AuthenticationProperties { IsPersistent = false });

        return AuthenticationResult.Success;
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
        => _signInManager.SignOutAsync();

    private async Task<ApplicationUser?> ResolveUserAsync(string identifier, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByNameAsync(identifier);
        if (user is not null)
        {
            return user;
        }

        var normalizedEmail = _userManager.NormalizeEmail(identifier);
        if (string.IsNullOrEmpty(normalizedEmail))
        {
            return null;
        }

        var matches = await _userManager.Users
            .Where(candidate => candidate.NormalizedEmail == normalizedEmail)
            .Take(2)
            .ToListAsync(cancellationToken);

        return matches.Count == 1 ? matches[0] : null;
    }
}
