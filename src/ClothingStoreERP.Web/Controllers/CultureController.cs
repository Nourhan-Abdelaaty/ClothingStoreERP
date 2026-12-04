using ClothingStoreERP.Web.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.Web.Controllers;

[AllowAnonymous]
public sealed class CultureController : Controller
{
    private readonly IWebHostEnvironment _environment;

    public CultureController(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    [HttpPost]
    public IActionResult Switch(string? culture, string? returnUrl)
    {
        if (LanguageCookie.IsSupported(culture))
        {
            var secure = !_environment.IsDevelopment() || Request.IsHttps;
            var cookieOptions = LanguageCookie.CreateOptions(
                secure,
                DateTimeOffset.UtcNow);

            Response.Cookies.Append(LanguageCookie.CookieName, culture!, cookieOptions);
        }

        if (Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl!);
        }

        return LocalRedirect("/");
    }
}
