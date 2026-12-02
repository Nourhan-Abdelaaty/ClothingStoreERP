using System.Security.Cryptography;
using System.Text;

namespace ClothingStoreERP.Web.Authentication;

public sealed class InitialSetupAuthorizationMiddleware
{
    public const string SessionKey = "InitialSetup:Authorized";
    private const string TokenQueryParameter = "token";
    private const int MaximumTokenLength = 4096;
    private readonly RequestDelegate _next;
    private readonly IConfiguration _configuration;

    public InitialSetupAuthorizationMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _configuration = configuration;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/seed", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (!context.Request.IsHttps)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Initial setup requires HTTPS.");
            return;
        }

        if (context.Request.Method == HttpMethods.Get
            && context.Request.Query.TryGetValue(TokenQueryParameter, out var suppliedToken))
        {
            if (suppliedToken.Count != 1 || !IsValidToken(suppliedToken[0], _configuration["InitialSetup:AccessToken"]))
            {
                await RejectRequestAsync(context);
                return;
            }

            context.Session.SetString(SessionKey, "1");
            context.Response.Redirect("/seed");
            return;
        }

        if (!string.Equals(context.Session.GetString(SessionKey), "1", StringComparison.Ordinal))
        {
            await RejectRequestAsync(context);
            return;
        }

        await _next(context);
    }

    private static async Task RejectRequestAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("Initial setup authorization is required.");
    }

    private static bool IsValidToken(string? suppliedToken, string? configuredToken)
    {
        if (string.IsNullOrEmpty(suppliedToken)
            || string.IsNullOrEmpty(configuredToken)
            || suppliedToken.Length > MaximumTokenLength
            || configuredToken.Length > MaximumTokenLength)
        {
            return false;
        }

        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedToken);
        var configuredBytes = Encoding.UTF8.GetBytes(configuredToken);
        var suppliedHash = SHA256.HashData(suppliedBytes);
        var configuredHash = SHA256.HashData(configuredBytes);
        try
        {
            return CryptographicOperations.FixedTimeEquals(suppliedHash, configuredHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(suppliedBytes);
            CryptographicOperations.ZeroMemory(configuredBytes);
            CryptographicOperations.ZeroMemory(suppliedHash);
            CryptographicOperations.ZeroMemory(configuredHash);
        }
    }
}
