# Application Localization Implementation Plan

**Feature ID:** LOC-001  
**Status:** Proposed — planning only  
**Module:** Web Application / Shared UI

## 1. Objective and planning basis

Plan the approved bilingual UI localization for the existing ASP.NET Core MVC application. The implementation will support `ar-EG` and `en-US`, default first-time requests to Arabic, persist a server-managed language preference cookie, switch RTL/LTR layout, and localize the complete in-scope Web UI without changing Identity, authorization, persistence, business entities, or business data.

Source of truth:

- `docs/specs/LOC-001-Application-Localization/spec.md`
- `docs/specs/AUTH-001-Identity-Foundation/spec.md` and `plan.md`
- `docs/specs/AUTH-002-Initial-Admin-Provisioning/spec.md` and `plan.md`
- `docs/specs/AUTH-003-Login-Logout/spec.md` and `plan.md`
- Existing Web project, tests, assets, and MVC conventions

This plan does not authorize implementation. It identifies files and responsibilities for later reviewed task breakdowns.

## 2. Existing architecture and findings

### 2.1 Solution and project boundaries

- `ClothingStoreERP.Web` is the MVC composition root and owns views, layout, MVC models, controllers, static assets, middleware registration, and global antiforgery configuration.
- `ClothingStoreERP.Application` owns application workflows but no localization presentation concern is required there unless a future workflow returns UI resources.
- `ClothingStoreERP.Infrastructure` owns Identity and persistence. No localization service or database localization mechanism belongs here.
- `ClothingStoreERP.Domain` owns business entities and must not receive language fields or translated copies.
- `ClothingStoreERP.UnitTests` and `ClothingStoreERP.IntegrationTests` are the existing xUnit hosts for localization unit and Web integration testing.

No localization package, resource provider, or culture middleware is currently registered. No application code currently uses `IStringLocalizer`, `IHtmlLocalizer`, `IViewLocalizer`, `AddLocalization`, or `UseRequestLocalization`.

### 2.2 Existing Web configuration and pipeline

`src/ClothingStoreERP.Web/Program.cs` currently:

- Calls `AddInfrastructure(connectionString)`.
- Configures authentication, `AdminOnly`, MVC controllers/views, global MVC antiforgery, session for initial setup, HTTPS, exception handling, HSTS, static files, routing, status-code re-execution, rate limiting, authentication, and authorization.
- Registers conventional MVC routes.
- Does not apply migrations or execute Seed automatically.

The proposed middleware order follows the actual pipeline:

1. Configure exception/HSTS handling based on environment.
2. Retain `UseMiddleware<InitialSetupSecurityHeadersMiddleware>`.
3. Retain `UseHttpsRedirection`.
4. Add `UseRequestLocalization` immediately after HTTPS redirection and before `UseStaticFiles`.
5. Retain `UseStaticFiles`; static assets remain culture-neutral and do not require culture resolution semantics.
6. Retain `UseRouting`.
7. Retain `UseStatusCodePagesWithReExecute("/Account/AccessDenied")`.
8. Retain `UseRateLimiter`.
9. Retain `UseSession`.
10. Retain `UseMiddleware<InitialSetupAuthorizationMiddleware>`.
11. Retain `UseAuthentication`.
12. Retain `UseAuthorization`.
13. Retain static-asset and MVC route mapping.

This placement establishes culture before MVC routing/MVC execution, model binding, DataAnnotation validation, controller execution, and Razor rendering. Static requests may pass through culture middleware but remain non-localized assets and require no static-file resource lookup. It does not move or redesign the existing security middleware; `UseAuthentication` continues to precede `UseAuthorization`.

### 2.3 Existing Razor and UI

Relevant existing files:

- `Views/Shared/_Layout.cshtml`: fixed `<html lang="en">`, English navigation, English footer, minimal-shell support, local Bootstrap/LTR assets, jQuery, Bootstrap JS, and site JS.
- `Views/Account/Login.cshtml`: English hard-coded marketing text, labels supplied by `LoginViewModel`, password toggle strings, and validation partial.
- `Views/Account/AccessDenied.cshtml`: English status text and return link.
- `Views/InitialSetup/Index.cshtml`: English setup copy and form fields.
- `Views/Shared/Error.cshtml`: English development/error copy.
- `Views/Home/Index.cshtml` and `Views/Home/Privacy.cshtml`: English page text and titles.
- `Views/_ViewImports.cshtml`: imports models and MVC tag helpers; no localization services.
- `Views/_ViewStart.cshtml`: shared layout selection.
- `Views/Shared/_ValidationScriptsPartial.cshtml`: loads jQuery Validation and jQuery Unobtrusive Validation from existing assets.

All hard-coded UI strings in these views and controllers require resource lookup or removal before localization is complete.

### 2.4 Existing ViewModels and validation

Existing ViewModels:

- `Models/LoginViewModel.cs`
- `Models/InitialSetupViewModel.cs`
- `Models/ErrorViewModel.cs`

`LoginViewModel` and `InitialSetupViewModel` use `System.ComponentModel.DataAnnotations` with English display names and hard-coded English `ErrorMessage` values. `InitialSetupController` and `AccountController` also return hard-coded English validation, status, generic failure, and setup messages.

The plan will preserve server-side validation and replace hard-coded strings with resource-backed display names, validation attributes, model-state messages, and controller/resource lookup. Password masking and password clearing behavior must remain unchanged.

### 2.5 Existing assets and styles

- The project uses Bootstrap 5.3.3 locally.
- `wwwroot/lib/bootstrap/dist/css/bootstrap.min.css` is the LTR stylesheet.
- `wwwroot/lib/bootstrap/dist/css/bootstrap.rtl.min.css` is the existing RTL stylesheet.
- `bootstrap.bundle.min.js` is shared and does not require locale-specific replacement.
- `wwwroot/css/site.css` contains the custom authentication and layout styles.
- `wwwroot/js/site.js` contains password-toggle behavior with hard-coded English strings.
- jQuery is available at `wwwroot/lib/jquery/dist/jquery.min.js`.
- jQuery Validation and jQuery Unobtrusive Validation are present and loaded only from `_ValidationScriptsPartial.cshtml`.

No Bootstrap package upgrade or unrelated JavaScript package is needed.

### 2.6 Existing tests

- Unit tests use xUnit and currently include `LoginViewModelTests` and authentication workflow tests.
- Integration tests use `Microsoft.AspNetCore.Mvc.Testing` and a `WebApplicationFactory<Program>`-based factory.
- Existing AUTH-003 UI integration tests assert English text and `<html lang="en">`; these assertions must become culture-aware under the testing and acceptance scenarios in Section 3.15.
- Integration tests already cover antiforgery, Login markup, return URLs, 403 behavior, assets, and navigation in the scoped host.
- Any SQL-backed localization test will reuse existing approved database gates and must not add database writes for localization alone.

## 3. Architecture decisions and implementation areas

### 3.1 Culture resolution and middleware configuration

**Planned modifications**

- `src/ClothingStoreERP.Web/Program.cs`
  - Register MVC localization services and an explicit `RequestLocalizationOptions` instance.
  - Define `ar-EG` and `en-US` as the only supported cultures and supported UI cultures.
  - Set `ar-EG` as both default culture and default UI culture.
  - Configure exactly one custom `RequestCultureProvider` that reads only the dedicated language cookie.
  - Do not register query-string, route, or `Accept-Language` providers.
  - Register `UseRequestLocalization` immediately after HTTPS redirection and before static files/routing.

**New files**

- `Localization/SupportedCultures.cs`: the two supported values and the Arabic default constants.
- `Localization/LanguageCookieRequestCultureProvider.cs`: a small custom provider owned by the Web project.
- Unit tests for provider resolution and cookie validation under `tests/ClothingStoreERP.UnitTests/Localization/`.

**Custom provider decision**

Use a small custom `RequestCultureProvider` rather than the built-in cookie provider. The built-in provider expects its own serialized culture format and does not provide the exact plain-value allowlist and raw duplicate-cookie detection required here. The dedicated language cookie must contain exactly one plain value: `ar-EG` or `en-US`.

The custom provider must:

- Inspect the raw `Cookie` request headers to identify occurrences of the dedicated language cookie name.
- Treat a missing cookie as `ar-EG`.
- Treat malformed, unsupported, or non-exact cookie values as `ar-EG`; do not trim, normalize, decode aliases, or accept a culture family such as `ar` or `en`.
- If the dedicated cookie name occurs more than once across the raw `Cookie` headers, resolve to `ar-EG`.
- Never silently select the first or last duplicate value.
- Return a validated `RequestCultureResult` containing the same approved culture value for both culture and UI culture; do not assign `CultureInfo.CurrentCulture` or `CultureInfo.CurrentUICulture` directly inside the provider. `UseRequestLocalization` will establish those request cultures.
- Return no culture from any query-string, route-value, `Accept-Language`, authentication cookie, or session source.
- Have no dependency on Identity, authentication principal state, authorization, or account data.

**Architectural dependencies**

- Uses ASP.NET Core request-localization infrastructure and MVC resources.
- Middleware must execute before controller/model binding and Razor localization.
- No Application, Domain, or Infrastructure dependency is required.

**Potential risks**

- Provider ordering could allow unsupported browser culture to override the Arabic default.
- Middleware placement could expose validation or Razor rendering to the wrong culture.
- Cookie parsing could accept malformed or duplicate values.
- A custom provider must remain isolated from authentication cookies and authentication state.

**Testing strategy**

- Unit-test provider resolution for missing, valid, invalid, malformed, duplicate, and unsupported cookie values.
- Integration-test the response culture indirectly via `<html lang>`, `<html dir>`, resource text, and formatting behavior.

### 3.2 Supported cultures and Arabic default behavior

**Planned modifications**

- `Program.cs` supported-culture lists.
- `_Layout.cshtml` to consume the active culture for `lang` and `dir`.
- Shared resource fallback configuration, if required, to prevent partial resource leaks.

**New files**

- No feature-specific culture module is required beyond the constants/provider files above.

**Architectural dependencies**

- `CultureInfo`/`RequestCulture` in ASP.NET Core.
- Resource lookup must use `CurrentUICulture`.
- Formatting must use `CurrentCulture`.

**Potential risks**

- Treating `CurrentCulture` and `CurrentUICulture` as identical could unintentionally change business currency or formatting.
- Using neutral cultures or browser fallback can create a culture outside the two approved values.

**Testing strategy**

- Verify no-cookie and invalid-cookie requests resolve to `ar-EG`.
- Verify only `ar-EG` and `en-US` can become active cultures.

### 3.3 Language cookie configuration and validation

**Planned modifications**

- `Program.cs` for a dedicated cookie provider and cookie options used by the language switch action.
- New language switch controller action or dedicated culture controller in the Web project.

**New files**

- `Controllers/CultureController.cs`, or a concise localization endpoint in an existing Web controller if later task review identifies a clearer convention.
- Localization cookies/constants file.
- Unit/integration tests for POST, cookie attributes, invalid values, and safe return URLs.

**Required cookie behavior**

- A dedicated non-authentication cookie, with a stable implementation-time name.
- A persistent cookie lifetime/expiry explicitly selected during implementation review; the exact name and lifetime remain implementation uncertainties.
- Server validation accepts only exactly `ar-EG` or `en-US`.
- Missing, invalid, unsupported, malformed, or duplicate values fall back to `ar-EG`.
- `HttpOnly = true`.
- `SameSite=Lax` is recommended for the persistent language preference cookie because top-level navigation should preserve the language choice when returning to the application. The value must be set explicitly rather than left to framework defaults.
- `Secure=Always` is recommended in Production HTTPS.
- Local development and testing must use an explicit environment-aware policy that supports HTTP and HTTPS testing without weakening Production: Development may permit HTTP for an explicitly HTTP local host, while Production must retain `Secure=Always`.
- A one-year persistent lifetime is proposed for explicit approval before implementation.
- No JavaScript cookie access.
- No use of the language cookie for authorization or Identity claims.
- Separate name and lifecycle from authentication and setup cookies.

**Architectural dependencies**

- MVC antiforgery filter.
- MVC `Url.IsLocalUrl` or equivalent checked by the switch endpoint.
- ASP.NET Core cookie APIs.

**Potential risks**

- Cookie replay or duplicate cookie headers could select an unintended culture.
- Persistent cookie settings could create inconsistency across HTTP/HTTPS development environments.
- Cookie deletion or unsupported values could still be overridden by browser culture if providers are ordered incorrectly.
- JavaScript should not be given cookie access or responsible for culture switching.

**Testing strategy**

- Verify valid, invalid, missing, and unsupported cookie values.
- Verify `HttpOnly`, `Secure` in HTTPS, `SameSite`, and persistence attributes in rendered Set-Cookie behavior.
- Verify authentication cookies and language cookies have independent names and lifecycles.

### 3.4 Safe antiforgery-protected POST language switching

**Planned modifications**

- New culture switch MVC action and anti-forgery form.
- Shared layout to render the switch form in normal and minimal-shell layouts.
- Existing global antiforgery behavior remains unchanged.

**New files**

- Culture switch view model only if it improves field/return-binding safety; otherwise a small action parameter plus hidden field is sufficient.
- Unit/integration tests for GET/POST and local redirects.

**Behavior**

- Language changes require POST and the existing MVC antiforgery token.
- GET, missing token, and invalid token must not change culture preference.
- The submitted culture must be checked against an allowlist server-side.
- The `returnUrl` must be checked with `Url.IsLocalUrl` and rejected if external, protocol-relative, malformed, or otherwise unsafe.
- A safe current page is preserved where possible. Rejected values fall back to the application approved default or a local safe page.
- Successful switching must set culture cookie and return a redirect or culture-updated response without issuing or invalidating an authentication cookie.

**Architectural dependencies**

- Existing global `AutoValidateAntiforgeryTokenAttribute`.
- MVC local-URL validation.
- Request localization provider and culture cookie provider.

**Potential risks**

- Hidden or form-provided `returnUrl` might be used for an open redirect.
- POST requests may change culture on a JSON/API request unexpectedly if not scoped to MVC UI.
- Switching through a challenge or Access Denied page could inadvertently lose the safe return path or authentication state.

**Testing strategy**

- Missing/invalid antiforgery POST rejects with HTTP 400 and does not set the cookie.
- GET cannot set the cookie.
- External/protocol-relative/malformed return URLs cannot emit external `Location`.
- Authentication session remains unchanged.

### 3.5 CurrentCulture and CurrentUICulture handling

**Planned modifications**

- `Program.cs` culture provider configuration.
- Any existing Razor date/number presentation may use the active culture, but no new currency formatter is introduced.

**New files**

- No EGP formatting helper or currency service.
- Unit tests for culture separation and the EGP/culture-switch invariant.

**Behavior**

- `CurrentUICulture` controls resources and UI text.
- `CurrentCulture` controls date, number, and presentation formatting.
- Both cultures must be explicitly assigned in the request culture pair.
- English UI must not set or imply a USD/other currency context.
- EGP must remain the stored and presented business currency.

**Architectural dependencies**

- `CultureInfo.DefaultThreadCurrentCulture`, request culture middleware, and Razor rendering.
- No Domain or EF property change.

**Potential risks**

- Setting only `CurrentUICulture` or only `CurrentCulture` can create inconsistent resource/format behavior.
- .NET `en-US` can imply an unintentional default currency in a generic formatter.
- Numeric parsing and posting in Arabic/English cultures can change decimal parsing if no explicit decimal strategy exists.

**Technical uncertainty**

- The project has no current currency fields or currency-display helper. Detailed money parsing and formatting are intentionally deferred to the feature that introduces a concrete currency-display requirement. LOC-001 only requires that culture switching cannot imply USD or another currency and does not add a business currency model or entity field.

**Testing strategy**

- Assert `CultureInfo.CurrentCulture` and `CurrentUICulture` are assigned from the same validated allowlist culture.
- Assert the culture-switch invariant leaves stored values unchanged and does not introduce USD or another currency.

### 3.6 Shared resource files and naming conventions

**Planned modifications**

- `_ViewImports.cshtml` may need localization namespaces for `IHtmlLocalizer`/`IViewLocalizer` if view injection is used.
- All in-scope views and controllers.
- DataAnnotation resources.

**New files**

- `src/ClothingStoreERP.Web/Resources/SharedResource.resx`: neutral English resource file.
- `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx`: Arabic translations for the same resource keys.
- No separate view, model, or controller `.resx` resource set is planned; this avoids multiple fallback and naming mechanisms.

**Neutral English and Arabic access**

- Create one public/shared resource class for `SharedResource` corresponding to the `.resx` files.
- Razor views access the shared keys through `IStringLocalizer<SharedResource>` or `IHtmlLocalizer<SharedResource>` injection and do not introduce page-specific resource systems.
- MVC controllers and existing initial-setup/account controllers access `IStringLocalizer<SharedResource>` through existing Web-layer constructor DI and use the same keys.
- DataAnnotation `[Display]`, `[Required]`, `[StringLength]`, `[Compare]`, and other resource-backed attributes reference public shared resource properties or resource keys exposed by `SharedResource`.
- JavaScript-visible text must use resource keys/server-rendered strings through Razor, not a separate JavaScript localization library.

**Naming convention**

- Use stable PascalCase keys such as `Login_Title`, `Login_IdentifierLabel`, `Login_PasswordLabel`, `Login_Submit`, `Login_GenericFailure`, `Validation_Required`, `Validation_ComparePasswords`, `Navigation_Home`, `Navigation_Login`, `Navigation_Logout`, `AccessDenied_Title`, `Error_GeneralTitle`, and `Language_Arabic`.
- Use shared keys for repeated text such as brand, navigation, validation, and common buttons.
- Do not key resources by culture or embed text in code branches.
- View-specific keys are permitted only for copy that is not shared; model keys must be distinct from view-only copy.
- Resource fallback must not intentionally allow an English string to leak into the Arabic UI for completed in-scope pages.
- The English neutral file is not a runtime fallback test bypass: test resource completeness by comparing each key from `SharedResource.resx` against `SharedResource.ar-EG.resx` and fail missing Arabic keys.
- Rendering tests for Arabic pages must additionally assert known English fallback text is absent.

**Architectural dependencies**

- ASP.NET Core resource localization APIs.
- A single shared resource abstraction may be used through injected `IStringLocalizer` or `IHtmlLocalizer`.
- Razor views and controllers must use resource keys consistently.

**Potential risks**

- Multiple resource patterns can create missing keys or inconsistent fallback behavior.
- DataAnnotation resource names require public resource classes and strongly typed keys or correctly exposed resource properties.
- Controller hard-coded messages may be missed if localization scans only views.
- JavaScript-visible strings need a server-provided resource mechanism.

**Testing strategy**

- Unit-test resource completeness by enumerating every key in `SharedResource.resx` and asserting the matching key exists in `SharedResource.ar-EG.resx`; the test must fail if an Arabic key is missing.
- Integration-test each page and form for absence of known English fallback text on an Arabic response.

### 3.7 Razor Views and ViewModels localization

**Existing files to modify**

- `Views/Shared/_Layout.cshtml`
- `Views/Account/Login.cshtml`
- `Views/Account/AccessDenied.cshtml`
- `Views/InitialSetup/Index.cshtml`
- `Views/Shared/Error.cshtml`
- `Views/Home/Index.cshtml`
- `Views/Home/Privacy.cshtml`
- `Views/_ViewImports.cshtml` only if shared localizer injection is needed
- `Models/LoginViewModel.cs`
- `Models/InitialSetupViewModel.cs`
- `Models/ErrorViewModel.cs` only if user-facing labels/request text are added
- `Controllers/AccountController.cs`
- `Controllers/InitialSetupController.cs`
- `Controllers/HomeController.cs`

**New files**

- `SharedResource.resx` and `SharedResource.ar-EG.resx` only.
- Shared localization models/constants where useful.
- Culture switch form/partial.

**Behavior**

- Replace every in-scope hard-coded title, heading, label, button, link, alert, and aria-label with resource output.
- Preserve brand names only where they are not required to be translated by an approved policy.
- ViewModel display names and validation text use resources.
- Preserve password clearing and safe identifier/return behavior.

**Potential risks**

- `<script>` and accessible labels can be missed in hard-coded scans.
- `asp-for` tag helpers can expose ViewModel resource names inconsistently.
- Minimal-shell layouts could show no language switch or inconsistent switch markup.

**Testing strategy**

- Add rendered-HTML assertions for both cultures.
- Compare resource coverage and ensure no known English-only copy remains in Arabic UI.

### 3.8 Server-side and client-side validation localization

**Existing files**

- `Models/LoginViewModel.cs`
- `Models/InitialSetupViewModel.cs`
- `Controllers/AccountController.cs`
- `Controllers/InitialSetupController.cs`
- `Views/Shared/_ValidationScriptsPartial.cshtml`
- Existing jQuery and jQuery Unobtrusive assets

**New files**

- Resource-backed DataAnnotations display names and validation messages in `SharedResource.resx` and `SharedResource.ar-EG.resx`.
- No new JavaScript locale library or package is planned.

**Behavior**

- Server-side MVC model validation remains authoritative.
- ViewModel `[Required]`, `[StringLength]`, `[Compare]`, `[Display]`, and any future DataAnnotation attributes must resolve resource properties for both cultures.
- Generic authentication, setup, and model-state messages must use server-side resources.
- jQuery Validation and jQuery Unobtrusive Validation must receive the same localized rule/message result.
- Standard unobtrusive `data-val-*` attributes should be generated from resource-backed attributes.
- Existing `_ValidationScriptsPartial.cshtml` remains reused and loaded only on pages that need client validation.
- Inspect the current JavaScript confirms no custom `jQuery.validator.addMethod`, `$.validator`, or other custom validation rule exists outside the standard assets. Therefore no custom JavaScript validation localization or new locale package is required in the current scope.
- If a later concrete custom rule is added, it must be resource-backed and tested with the existing jQuery Validation setup; no locale library is to be assumed in this plan.

**Potential risks**

- Resource-backed validation attributes require public static resource access patterns.
- MVC-generated server messages and jQuery generated client messages can drift.
- Custom validation rules may remain English or lack `data-msg-*` attributes.
- Password fields must never appear in validation output or model state.

**Testing strategy**

- Unit-test both cultures' validation messages and ensure passwords are not echoed.
- Integration-test missing Login/setup fields in both cultures.
- Integration-test rendered `data-val-*` attributes and unobtrusive message values.
- Verify invalid server submissions in Arabic and English return localized, field-associated messages.

### 3.9 Bootstrap 5.3.3 RTL/LTR asset selection

**Existing files**

- `Views/Shared/_Layout.cshtml`
- `wwwroot/lib/bootstrap/dist/css/bootstrap.min.css`
- `wwwroot/lib/bootstrap/dist/css/bootstrap.rtl.min.css`
- `wwwroot/lib/bootstrap/dist/js/bootstrap.bundle.min.js`
- `wwwroot/css/site.css`
- `_Layout.cshtml.css`

**New files**

- Direction-aware custom resource override CSS only if needed, not a second framework or package.

**Behavior**

- Arabic response selects `bootstrap.rtl.min.css`.
- English response selects `bootstrap.min.css`.
- Bootstrap 5.3.3 is reused; no upgrade or package change.
- Shared Bootstrap JavaScript bundle remains the same in both directions.
- Set `<html dir="rtl">`/`dir="ltr"` consistently with `lang`.
- Replace or review physical CSS choices for logical behavior.

**Layout coverage**

- Navbar, collapse, brand, authentication navigation, footer.
- Forms, input groups, labels, validation, password controls.
- Tables and future grids.
- Margins, padding, alignment, buttons, dropdowns, dialogs, menus, cards, and responsive breakpoints.
- Icons and directional indicators.

**Potential risks**

- The existing custom CSS includes physical `right` and `border-left`/`padding-left` declarations that can remain wrong in RTL.
- Bootstrap `.rtl.css` and custom `.ltr.css` utilities may conflict.
- Reusing only LTR classes or physical utility classes can visually reverse incorrectly.
- CSS isolation can add selectors that do not account for document direction.

**Testing strategy**

- Integration-test chosen CSS filename per culture.
- Render representative Login, Access Denied, setup, navigation, and error pages in both directions.
- Responsive check at narrow and desktop widths for overflow and clipped controls.

### 3.10 HTML lang and dir attributes

**Existing files**

- `_Layout.cshtml`.

**New files**

- None.

**Behavior**

- Set `lang="ar-EG" dir="rtl"` for Arabic.
- Set `lang="en-US" dir="ltr"` for English.
- Ensure culture and direction are derived from the same request result, not independent page branches.
- Apply to every page using the layout, including minimal-shell authentication pages.

**Potential risks**

- Error/status pages rendered outside `_Layout.cshtml` or status re-execution could lack attributes.
- Culture changes may update resources but not the layout direction.

**Testing strategy**

- Assert exact `lang`/`dir` combinations on normal and minimal-shell responses.
- Include `StatusCodePages` and exception/error responses.

### 3.11 Language switcher placement and behavior

**Existing files**

- `_Layout.cshtml`.
- `wwwroot/css/site.css` and `_Layout.cshtml.css` for placement.
- `AccountController`/new culture controller.

**New files**

- Culture switch partial or dedicated culture switch view component.
- Culture switch action/form resources.

**Behavior**

- Place the switch in the shared layout for normal pages and in the minimal-shell layout for authentication/setup pages.
- Show `العربية` and `English` clearly and indicate the current selection/accessibly.
- Use a server-rendered POST form and existing antiforgery token.
- Keyboard and assistive-technology labels must be localized.
- Preserve a safe current/return URL and never expose external destinations.

**Potential risks**

- Minimal-shell login layout may visually crowd the language switch.
- A switch in fixed/header content could not have a clear RTL position.
- A GET-based switch would violate security requirements.

**Testing strategy**

- Assert switch availability on anonymous/authenticated/minimal-shell pages.
- Verify POST and antiforgery, culture cookie, local return, and authentication-state behavior.

### 3.12 Authentication and error page localization

**Existing files**

- `Login.cshtml`
- `AccessDenied.cshtml`
- `InitialSetup/Index.cshtml`
- `AccountController.cs`
- `InitialSetupController.cs`
- `Error.cshtml`
- `HomeController.cs`
- `Program.cs` exception/status pipeline

**Behavior**

- Localize Login, Logout, Access Denied, setup, setup success/failure, generic authentication failures, navigation, validation, and error text.
- Preserve generic authentication security behavior and no credential disclosure.
- Preserve HTTP challenge/403 behavior, route destinations, cookie behavior, lockout, active-account, and `AdminOnly` policies.
- Localize the `InitialSetup/Index.cshtml` Web page and all MVC-returned setup status/message text, validation, and navigation copy.
- The separate `ClothingStoreERP.Seed` console project is outside LOC-001 and no Seed console resource, output, or project task belongs in this feature.
- Localized setup and error pages must not expose secrets or internal details.

**Potential risks**

- Redirect responses may lose culture if culture middleware has not run or redirect loses the cookie.
- StatusCodePages re-execution could bypass culture resolution/provider context.
- Development error details could unintentionally remain English or expose sensitive details.

**Testing strategy**

- Test all AUTH-003 endpoints in both cultures.
- Test setup and error/status responses where they are present.
- Reuse existing AUTH-003 security status and redirect assertions without changing their security meaning.

### 3.13 EGP currency preservation

**Existing files**

- None currently contains currency business logic.

**New files**

- No currency helper or localization-specific currency service is planned.

**Behavior**

- EGP remains the only business currency in both cultures.
- Switching UI culture must never set USD or another currency.
- Generic `en-US` currency formatting must not silently imply USD; current and future currency presentation must remain EGP.
- No detailed numeric or money formatting is implemented here. Detailed formatting belongs to the future feature that introduces concrete currency fields and display requirements.
- Numeric presentation must not mutate stored decimals or price values.

**Potential risks**

- Framework formatting under `en-US` could use USD conventions.
- Arabic currency parsing could normalize or mutate persisted values.
- `CurrentCulture` and `CurrentUICulture` could be conflated.

**Testing strategy**

- Unit-test that any future/formatted value remains presentation-only and cannot change the stored value or currency.
- Integration-test future concrete currency output only within the feature that introduces currency fields; no database/business model change is needed for LOC-001.

### 3.14 Business data integrity

**Existing/new files**

- No business entity or persistence file is planned.
- Existing MVC ViewModels and POST forms must preserve raw posted business values.

**Behavior**

- Culture changes only affect resource and presentation formatting.
- No automatic translation, transliteration, normalization, or storage rewrite.
- Form posting must not round-trip localized displayed business text back as stored text unless future parsing is explicitly specified.
- SKUs, barcodes, names, addresses, notes, and identifiers remain as entered.

**Potential risks**

- Culture-sensitive model binders or numeric formatters can parse Arabic or English input differently.
- Display formatting can accidentally be reused as a write string.
- Automatic EF value conversion or model binding for localization would add persistence risk.

**Testing strategy**

- Unit/integration-test data remains unchanged across switching and culture formatting.
- No EF migration or entity change is allowed.

### 3.15 Unit and integration testing

**Unit tests**

Add localized unit coverage for:

- Valid/invalid culture resolution.
- First-time Arabic fallback.
- Cookie value allowlist and fallback behavior.
- Culture pair separation for `CurrentCulture` and `CurrentUICulture`.
- Shared resource key completeness in both cultures.
- ViewModel DataAnnotation server validation in both cultures.
- Passwords absent from validation output.
- No-currency-change invariant: culture switching does not imply USD or alter stored business values.
- Safe `Url.IsLocalUrl` behavior for language switching.

**Integration tests**

Add or modify existing tests for:

- No-cookie first request: Arabic, RTL, `lang="ar-EG"`, Arabic resources.
- Valid English cookie: English, LTR, `lang="en-US"`, English resources.
- English/Arabic cookie persistence across requests.
- Invalid/unsupported/duplicate cookie fallback to Arabic.
- POST-only culture switch and antiforgery behavior.
- GET switch and missing/invalid antiforgery do not set preference.
- External/protocol-relative/malformed return URL fallback.
- Authentication state does not change after culture switch.
- Login, Logout navigation, setup, Access Denied, Home, Privacy, and error pages in both cultures.
- Local LTR/RTL Bootstrap stylesheet selection.
- Local assets remain served.
- Form server validation and rendered unobtrusive validation in both cultures.
- Authentication status codes and destinations remain unchanged.
- EGP remains the business-currency rule and business values remain unchanged; no currency conversion or persistence change occurs.

**Database tests**

No SQL fixture is required solely for localization. Any shared WebApplicationFactory test that changes authentication fixtures must continue to follow existing approved database gates; localization tests must not accidentally provision or write account data.

### 3.16 Accessibility and responsive verification

**Existing files**

- `_Layout.cshtml`
- Authentication and error views
- `wwwroot/css/site.css`
- `_Layout.cshtml.css`
- `wwwroot/js/site.js`

**Verification**

- Verify `<html lang>` and `<html dir>` match the active culture.
- Verify language switch accessibility name, current selection, focus, and keyboard operability.
- Verify RTL logical reading/tab order and LTR behavior.
- Verify labels, validation associations, live regions, and password toggle names in both languages.
- Verify contrast, text sizing, zoom/reflow, and no clipped controls or unintended horizontal scrolling.
- Verify navigation, forms, tables, input groups, dropdowns, cards, icons, and validation feedback in both directions.
- Verify mixed Arabic/English text and LTR identifiers/brands remain readable.
- Follow WCAG 2.2 Level AA; do not claim conformance solely from static inspection.

**Potential risks**

- Hidden visual RTL issues may remain if only markup text is translated.
- Custom CSS physical directions and icon placement may conflict with RTL stylesheet.
- Password-toggle JavaScript accessible text must not remain in English.

## 4. Middleware and resource ordering

The implementation must follow the actual existing pipeline order below:

1. Service registration: keep Infrastructure, Identity, application cookie, `AdminOnly`, antiforgery, session, rate-limiter, and MVC registration unchanged; add localization services and an explicit request-culture options instance.
2. Build the application.
3. Configure exception handling/HSTS for non-development environments.
4. Retain `UseMiddleware<InitialSetupSecurityHeadersMiddleware>`.
5. Retain `UseHttpsRedirection`.
6. Add `UseRequestLocalization` immediately after HTTPS redirection and before static files/routing. It establishes culture before model binding, DataAnnotation validation, controller execution, and Razor rendering.
7. Retain `UseStaticFiles`; static assets remain culture-neutral.
8. Retain `UseRouting`.
9. Retain `UseStatusCodePagesWithReExecute("/Account/AccessDenied")`.
10. Retain `UseRateLimiter`.
11. Retain `UseSession`.
12. Retain `UseMiddleware<InitialSetupAuthorizationMiddleware>`.
13. Retain `UseAuthentication`, then `UseAuthorization`; this order is not changed.
14. Retain `MapStaticAssets` and the conventional MVC route.

Culture resolution must happen before:

- MVC model binding and DataAnnotation validation.
- Controller-localized server messages.
- Razor and resource lookup.
- `<html lang>`/`dir` and Bootstrap CSS selection.
- jQuery/Unobtrusive validation response rendering.

## 5. Files likely to change

### Existing files

- `src/ClothingStoreERP.Web/Program.cs`
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml`
- `src/ClothingStoreERP.Web/Views/Shared/_ValidationScriptsPartial.cshtml`
- `src/ClothingStoreERP.Web/Views/Account/Login.cshtml`
- `src/ClothingStoreERP.Web/Views/Account/AccessDenied.cshtml`
- `src/ClothingStoreERP.Web/Views/InitialSetup/Index.cshtml`
- `src/ClothingStoreERP.Web/Views/Shared/Error.cshtml`
- `src/ClothingStoreERP.Web/Views/Home/Index.cshtml`
- `src/ClothingStoreERP.Web/Views/Home/Privacy.cshtml`
- `src/ClothingStoreERP.Web/Views/_ViewImports.cshtml` if injection is used
- `src/ClothingStoreERP.Web/Models/LoginViewModel.cs`
- `src/ClothingStoreERP.Web/Models/InitialSetupViewModel.cs`
- `src/ClothingStoreERP.Web/Models/ErrorViewModel.cs` only if needed
- `src/ClothingStoreERP.Web/Controllers/AccountController.cs`
- `src/ClothingStoreERP.Web/Controllers/InitialSetupController.cs`
- `src/ClothingStoreERP.Web/Controllers/HomeController.cs`
- `src/ClothingStoreERP.Web/wwwroot/css/site.css`
- `src/ClothingStoreERP.Web/wwwroot/js/site.js`
- `_Layout.cshtml.css` if RTL/layout scoped styles require correction
- Existing AUTH-003 UI integration tests and unit ViewModel tests

### New files

- Web localization service/provider/constants files.
- Culture switch MVC controller/partial/model as justified by implementation review.
- `SharedResource.resx` and `SharedResource.ar-EG.resx`.
- One public `SharedResource` class corresponding to the two `.resx` files.
- No additional localized JavaScript validation file or locale package.
- No EGP formatting helper or currency implementation.
- Unit and integration localization test files.

No new project or package is required unless concrete implementation testing proves a framework asset is missing.

## 6. Risk register

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Culture provider accepts browser or unsupported culture | Medium | High | Allowlist providers and resolve only valid cookie values; Arabic default for missing/invalid values. |
| Culture resolution runs after MVC validation/rendering | Low/Medium | High | Place `UseRequestLocalization` before routing/MVC execution and add middleware-order integration tests. |
| English UI implies USD or another currency | Medium | High | Preserve the existing EGP business-currency rule; do not introduce generic currency formatting or currency conversion in LOC-001. |
| Resource coverage is incomplete | Medium | High | Shared key convention, resource completeness tests, and rendered-page checks in both cultures. |
| DataAnnotation/server and jQuery/client messages differ | Medium | Medium | Resource-backed attributes and unobtrusive data attributes; integration assertions for same rule/message. |
| RTL stylesheet conflicts with physical custom CSS | High | Medium | Use Bootstrap RTL and logical utilities; review all existing physical direction declarations. |
| Language cookie can be used outside the server switch | Medium | High | HttpOnly, server validation, dedicated name, no JavaScript access, separate lifecycle. |
| Language switching introduces open redirect | Low | High | POST plus antiforgery, allowlist culture, and `Url.IsLocalUrl` or equivalent local-return validation. |
| Authentication or authorization behavior is changed accidentally | Low | High | Localize UI only; preserve middleware, Identity, cookie, AdminOnly, active-account, and redirect rules. |

## 7. Acceptance alignment

Implementation tasks derived from this plan must prove:

- `ar-EG` is the no-cookie default and `en-US` is available only through a validated supported choice.
- Culture resolution runs before MVC validation and Razor rendering.
- Language switching is POST/antiforgery-protected and cannot open redirect or alter authentication state.
- The language cookie is persistent for the proposed approved one-year lifetime, uses `HttpOnly`, recommends `SameSite=Lax` and `Secure=Always` in Production, and remains independent of authentication cookies.
- Arabic and English resources are complete for in-scope UI.
- RTL/LTR assets and document attributes match the active culture.
- Bootstrap 5.3.3 remains unchanged while custom direction behavior is complete.
- Server and jQuery validation are localized consistently.
- EGP remains the business currency and business data is never translated or rewritten.
- AUTH-001, AUTH-002, and AUTH-003 security behavior remains unchanged.
- Unit and integration tests cover culture, cookie, switch, resource, layout, accessibility, and security behavior.

## 8. Technical uncertainties

The implementation decisions below require confirmation during task planning rather than assumption:

1. **Cookie name:** LOC-001 requires a persistent dedicated cookie but does not specify the name. The task breakdown must record an approved implementation name before coding.
2. **Persistent lifetime:** A one-year lifetime is recommended for approval before implementation; an approved name and lifetime must be fixed before code is created.
3. **Environment-aware `Secure` policy:** Production must use `Secure=Always`; local Development may use an explicit HTTP/HTTPS policy for testing, but it must not reuse or weaken the Production policy.
4. **`SameSite` value:** `SameSite=Lax` is recommended to preserve top-level navigation usability. It must be explicitly confirmed before implementation.
5. **No-code accessibility tooling:** The plan requires WCAG 2.2 Level AA verification but does not require adding an accessibility package. Existing tooling and manual/keyboard checks are preferred.

## 9. Implementation boundary

This document authorizes no source, test, project, package, asset, database, migration, or configuration change. Implementation must begin only after a later plan/tasks review. The plan does not change AUTH-001, AUTH-002, or AUTH-003 behavior and does not modify LOC-001 specification requirements.
