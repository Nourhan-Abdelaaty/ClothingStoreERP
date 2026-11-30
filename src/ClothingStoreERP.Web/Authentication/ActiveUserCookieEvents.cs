using System.Globalization;
using System.Security.Claims;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.Web.Authentication;

public sealed class ActiveUserCookieEvents : CookieAuthenticationEvents
{
    private const string StampValidationIssuedUtcKey = ".Identity.SecurityStampIssuedUtc";

    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<ActiveUserCookieEvents> _logger;
    private readonly SecurityStampValidatorOptions _securityStampOptions;
    private readonly TimeProvider _timeProvider;

    public ActiveUserCookieEvents(
        ApplicationDbContext dbContext,
        ILogger<ActiveUserCookieEvents> logger,
        IOptions<SecurityStampValidatorOptions> securityStampOptions)
    {
        _dbContext = dbContext;
        _logger = logger;
        _securityStampOptions = securityStampOptions.Value;
        _timeProvider = _securityStampOptions.TimeProvider ?? TimeProvider.System;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    public override Task SigningIn(CookieSigningInContext context)
    {
        var issuedUtc = context.Properties.IssuedUtc ?? _timeProvider.GetUtcNow();
        context.Properties.Items[StampValidationIssuedUtcKey] = issuedUtc.ToString("O", CultureInfo.InvariantCulture);
        return base.SigningIn(context);
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (context.Principal?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var properties = context.Properties;
        var actualIssuedUtc = properties.IssuedUtc;
        var stampReference = actualIssuedUtc;
        var hasReference = false;
        if (properties.Items.TryGetValue(StampValidationIssuedUtcKey, out var savedReference)
            && DateTimeOffset.TryParseExact(
                savedReference,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsedReference))
        {
            stampReference = parsedReference;
            hasReference = true;
        }

        properties.IssuedUtc = stampReference;
        try
        {
            await SecurityStampValidator.ValidatePrincipalAsync(context);
        }
        finally
        {
            properties.IssuedUtc = actualIssuedUtc;
        }

        if (context.Principal is null)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        if (!hasReference || stampReference is null || now - stampReference.Value > _securityStampOptions.ValidationInterval)
        {
            properties.Items[StampValidationIssuedUtcKey] = now.ToString("O", CultureInfo.InvariantCulture);
        }

        if (IsProtectedEndpoint(context.HttpContext))
        {
            var userId = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
            {
                await RejectAndSignOutAsync(context);
                return;
            }

            bool? isActive;
            try
            {
                isActive = await _dbContext.Users
                    .AsNoTracking()
                    .Where(user => user.Id == userId)
                    .Select(user => (bool?)user.IsActive)
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
            }
            catch (Exception exception)
            {
                if (context.HttpContext.RequestAborted.IsCancellationRequested)
                {
                    throw;
                }

                _logger.LogError(
                    "Current account status could not be verified; rejecting the request. Failure type: {FailureType}",
                    exception.GetType().Name);
                await RejectAndSignOutAsync(context);
                return;
            }

            if (isActive != true)
            {
                await RejectAndSignOutAsync(context);
                return;
            }
        }

        context.ShouldRenew = true;
    }

    private static bool IsProtectedEndpoint(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        return endpoint is not null
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
            && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0;
    }

    private static async Task RejectAndSignOutAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
    }
}
