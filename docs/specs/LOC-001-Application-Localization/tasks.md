# Application Localization Implementation Tasks

**Feature ID:** LOC-001
**Status:** Approved planning breakdown — not started
**Source of truth:** [LOC-001 specification](spec.md) and [LOC-001 implementation plan](plan.md)

## Execution rule

Execute implementation tasks only after this task breakdown is approved. Do not begin implementation while this planning task is in review. Work one task at a time in order. Mark a task complete only after its own acceptance criteria and required verification pass. These tasks do not authorize database, migration, package, project, authentication, or authorization changes.

## Scope boundaries

- Implement only Web UI localization for `ar-EG` and `en-US`.
- Preserve AUTH-001, AUTH-002, and AUTH-003 authentication and authorization behavior without change.
- Do not create or modify business entities, database schema, migrations, or EF mappings.
- Do not add projects or unrelated packages.
- Do not localize or change the separate `ClothingStoreERP.Seed` console project; only the `/seed` Web UI page and its MVC messages are in scope.
- Do not introduce currency fields, currency entities, currency conversion, or a currency formatter/helper.
- Keep EGP as the business currency and prevent `en-US` UI behavior from implying USD or another currency.
- Preserve Login/Logout destinations, HTTP status codes, redirects, `AdminOnly`, active-account checks, lockout, cookie/session behavior, and antiforgery protections.

## Ordered task checklist

- [x] LOC-001-T01 — Add localization infrastructure and constants
- [x] LOC-001-T02 — Implement and register the custom culture provider
- [x] LOC-001-T03 — Configure the language cookie and switching endpoint
- [x] LOC-001-T04 — Add the shared resource infrastructure
- [x] LOC-001-T05 — Localize shared layout, navigation, language switcher, and document direction
- [x] LOC-001-T06 — Localize authentication and setup views/controllers
- [x] LOC-001-T07 — Localize remaining pages, error UI, JavaScript text, and status messages
- [x] LOC-001-T08 — Implement Bootstrap 5.3.3 RTL/LTR asset selection and direction-aware styles
- [x] LOC-001-T09 — Localize ViewModels, DataAnnotations, server validation, and jQuery validation
- [x] LOC-001-T10 — Verify culture/cookie and language-switch behavior
- [x] LOC-001-T11 — Verify authentication, business-data, accessibility, and responsive behavior
- [x] LOC-001-T12 — Complete comprehensive localization regression verification

---

## LOC-001-T01 — Add localization infrastructure and constants

**Objective**

Register ASP.NET Core MVC localization and deterministic request-culture configuration in the Web project while keeping all existing Identity, session, antiforgery, middleware, and authorization behavior unchanged.

**Dependencies**

- Approved LOC-001 specification and plan.
- No task dependencies before this task.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Program.cs`

**Files expected to be created**

- `src/ClothingStoreERP.Web/Localization/SupportedCultures.cs`

**Implementation steps**

1. Add MVC localization services in `Program.cs` without changing existing service registrations or adding a package/project.
2. Define `ar-EG` and `en-US` as the only supported cultures and supported UI cultures.
3. Set `ar-EG` as the default culture and default UI culture.
4. Register an explicit `RequestLocalizationOptions` configuration that initially establishes only the supported culture mechanism and the custom provider from T02.
5. Prepare the pipeline placement for `UseRequestLocalization` immediately after `UseHttpsRedirection` and before `UseStaticFiles`, `UseRouting`, and MVC execution.
6. Preserve the exact existing exception/HSTS, security-header, HTTPS, static-file, routing, status-code, rate-limiter, session, initial-setup authorization, authentication, authorization, static-asset, and MVC route registrations.
7. Do not register query-string, route, or `Accept-Language` request culture providers.

**Acceptance criteria**

- The Web host registers only `ar-EG` and `en-US` as supported cultures.
- Arabic is the default culture and UI culture.
- `UseRequestLocalization` is positioned early enough to affect model binding, DataAnnotation validation, controller execution, and Razor rendering.
- Static files remain culture-neutral.
- Existing authentication and authorization middleware order remains unchanged, with `UseAuthentication` before `UseAuthorization`.
- No Identity, authorization, database, migration, package, project, or business-model change occurs.

**Required unit/integration tests**

- Unit tests verify the supported-culture constants and Arabic default values.
- Integration tests verify the application host builds and serves existing public and protected routes after localization service registration.
- Reuse existing AUTH-001/AUTH-003 security integration coverage for middleware and redirect behavior.

**Required verification**

- Build the Web project.
- Inspect the `Program.cs` pipeline and confirm the culture middleware position and unchanged security middleware order.
- Run focused unit/integration tests affected by service and host registration.

---

## LOC-001-T02 — Implement and register the custom culture provider

**Objective**

Implement deterministic plain-value language-cookie culture resolution that defaults to Arabic for missing or invalid values and is isolated from authentication and authorization.

**Dependencies**

- LOC-001-T01.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Program.cs`

**Files expected to be created**

- `src/ClothingStoreERP.Web/Localization/LanguageCookieRequestCultureProvider.cs`
- `tests/ClothingStoreERP.UnitTests/Localization/LanguageCookieRequestCultureProviderTests.cs`

**Implementation steps**

1. Implement a small custom `RequestCultureProvider` in the Web project.
2. Read only the dedicated language cookie name and parse exactly one plain culture value: `ar-EG` or `en-US`.
3. Inspect raw `Cookie` request headers and detect every occurrence of the dedicated cookie name.
4. Return Arabic when the cookie is missing, malformed, unsupported, non-exact, or duplicated.
5. If the cookie name occurs more than once, never choose the first or last value.
6. Do not use a serialized `CookieRequestCultureProvider` format.
7. Do not assign `CultureInfo.CurrentCulture` or `CurrentUICulture` inside the provider.
8. Return `RequestCultureResult` with the same validated culture for both culture and UI culture.
9. Do not read query strings, route values, `Accept-Language`, authentication cookies, session state, user claims, or account data.
10. Register exactly this custom provider and no query-string, route, or browser-language provider.

**Acceptance criteria**

- Missing, malformed, unsupported, and duplicate cookie values resolve deterministically to `ar-EG`.
- Exactly `ar-EG` or `en-US` is accepted as a plain value.
- Duplicate cookie names resolve to Arabic rather than selecting a duplicate occurrence.
- The provider never changes `CurrentCulture`/`CurrentUICulture` directly.
- `UseRequestLocalization` establishes both culture properties from the returned request culture.
- The provider has no authentication or authorization dependency.

**Required unit/integration tests**

- Unit tests cover missing cookie, valid Arabic, valid English, unsupported value, malformed value, alias value, duplicate names, and raw Cookie-header edge cases.
- Integration tests verify no-cookie and invalid-cookie requests produce Arabic document resources and RTL metadata.
- Integration tests verify a valid English cookie produces English and LTR metadata.

**Required verification**

- Build Web and unit-test projects.
- Run focused provider/unit tests.
- Run a focused MVC host test for Arabic and English response culture.

---

## LOC-001-T03 — Configure the language cookie and switching endpoint

**Objective**

Add secure persistent server-side language preference storage and a safe antiforgery-protected culture-switch operation.

**Dependencies**

- LOC-001-T01.
- LOC-001-T02.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Program.cs`
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml`
- Existing MVC controller as selected by implementation review

**Files expected to be created**

- `src/ClothingStoreERP.Web/Controllers/CultureController.cs`, or the smallest existing-controller implementation approved by later implementation review
- A culture switch view model/partial only if needed for a safe hidden return URL and posted culture value
- `tests/ClothingStoreERP.UnitTests/Localization/LanguageCookieTests.cs`
- `tests/ClothingStoreERP.IntegrationTests/Localization/LanguageSwitchIntegrationTests.cs`

**Implementation steps**

1. Use the fixed dedicated non-authentication cookie name `ClothingStoreERP.Language`, separate from Identity and setup cookies.
2. Store only plain `ar-EG` or `en-US` cookie values.
3. Configure `HttpOnly=true`, `SameSite=Lax`, and an environment-aware `Secure` policy.
4. Use `Secure=Always` in Production; for local Development, use an explicit policy that supports HTTP and HTTPS testing without weakening Production.
5. Use the fixed one-year persistent lifetime. Cookie name and lifetime decisions are approved and must not be deferred during implementation.
6. Add a POST culture-switch action protected by the existing global MVC antiforgery validation.
7. Reject GET culture changes and missing/invalid antiforgery tokens.
8. Validate submitted culture against the server allowlist.
9. Validate the safe return destination with MVC local-URL rules; reject external, protocol-relative, malformed, or otherwise unsafe values.
10. Return to a safe current/local page or the approved local fallback without issuing or invalidating an authentication cookie.
11. Do not expose the language cookie to JavaScript or use it for authorization.

**Acceptance criteria**

- Valid switch requests persist only `ar-EG` or `en-US` for exactly one year.
- The cookie is named `ClothingStoreERP.Language`, is HttpOnly, independent of authentication cookies, uses the approved environment-aware secure policy, and uses `SameSite=Lax` for top-level navigation.
- Missing/invalid antiforgery and GET requests do not change the culture.
- Invalid culture values do not set a preference.
- External and protocol-relative return URLs cannot cause redirects outside the application.
- Switching culture leaves authentication identity, authorization state, and the application authentication cookie unchanged.

**Required unit/integration tests**

- Unit tests cover cookie name/value configuration, culture allowlist, invalid culture values, and safe return URL behavior.
- Integration tests cover POST success, cookie persistence attributes, GET rejection, missing/invalid antiforgery rejection, external return fallback, and unchanged authentication state.

**Required verification**

- Build Web and test projects.
- Inspect Set-Cookie output in HTTPS and Development/HTTP test scenarios.
- Run focused language-switch security and persistence tests.

---

## LOC-001-T04 — Add the shared resource infrastructure

**Objective**

Create one consistent resource strategy for all localized UI text and validation messages.

**Dependencies**

- LOC-001-T01.
- LOC-001-T02.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Views/_ViewImports.cshtml`, only if localization localizer injection requires it
- `src/ClothingStoreERP.Web/Models/LoginViewModel.cs`
- `src/ClothingStoreERP.Web/Models/InitialSetupViewModel.cs`
- Existing Web controllers and views when resource keys are introduced

**Files expected to be created**

- `src/ClothingStoreERP.Web/Resources/SharedResource.resx`
- `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx`
- `src/ClothingStoreERP.Web/Resources/SharedResource.cs`
- `tests/ClothingStoreERP.UnitTests/Localization/SharedResourceTests.cs`

**Implementation steps**

1. Create neutral English resources in `SharedResource.resx`.
2. Create Arabic translations for the same keys in `SharedResource.ar-EG.resx`.
3. Create one public `SharedResource` class corresponding to both `.resx` files.
4. Use stable PascalCase keys shared across repeated UI concepts.
5. Inject `IStringLocalizer<SharedResource>` or `IHtmlLocalizer<SharedResource>` into Razor views/controllers only through one consistent mechanism.
6. Reference shared resource properties or keys for DataAnnotations and MVC validation.
7. Do not create view-specific or controller-specific `.resx` sets unless a concrete implementation need emerges and remains in the approved scope.
8. Do not add JavaScript localization packages or locale libraries.

**Acceptance criteria**

- Only `SharedResource.resx` and `SharedResource.ar-EG.resx` define shared UI resources.
- Every neutral English key has an exact corresponding Arabic key.
- A resource-completeness test fails when any Arabic key is missing.
- Razor views, MVC controllers, and DataAnnotations use the shared resource mechanism.
- No culture-specific text is branched in application code.

**Required unit/integration tests**

- Unit test inspects the actual Arabic resource file `SharedResource.ar-EG.resx` and verifies that every key required by the application exists in that file, not only in `SharedResource.resx`.
- Unit test verifies that an Arabic lookup missing from `SharedResource.ar-EG.resx` fails the completeness test and is not treated as a passing case because the English neutral resource can supply fallback text.
- Unit test verifies resource lookup for representative keys in both cultures.
- Integration test verifies Arabic response text does not expose known English fallback text for a complete in-scope page.

**Required verification**

- Build Web and unit-test projects.
- Run the shared-resource completeness test.
- Verify no package/project/dependency change.

---

## LOC-001-T05 — Localize shared layout, navigation, language switcher, and document metadata

**Objective**

Convert the shared layout and navigation to bilingual RTL/LTR-aware rendering and expose the language switch in normal and minimal-shell layouts.

**Dependencies**

- LOC-001-T03.
- LOC-001-T04.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml`
- `src/ClothingStoreERP.Web/Views/_ViewStart.cshtml`, only if direction/layout selection requires it
- `src/ClothingStoreERP.Web/wwwroot/css/site.css`
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml.css`, only if scoped RTL fixes are required

**Files expected to be created**

- A culture-switch Razor partial/view component, if implementation review confirms it is the smallest reusable approach
- Unit/integration localization test coverage in existing test projects

**Implementation steps**

1. Replace English hard-coded layout text with shared resources.
2. Set `lang="ar-EG" dir="rtl"` or `lang="en-US" dir="ltr"` from the same validated request culture result.
3. Localize brand/accessibility labels only where translation is approved; preserve a brand name where no separate brand policy requires change.
4. Localize Login, Logout, Home, navigation, footer, and toggler accessible names.
5. Render the culture switch consistently in normal and minimal-shell layouts.
6. Use accessible localized names and expose the current selection.
7. Use Bootstrap logical utilities before custom physical directional overrides.
8. Preserve the existing Login-only-anonymous and Logout-only-authenticated navigation behavior.

**Acceptance criteria**

- Shared layout renders matching `lang`/`dir` for both cultures.
- The navigation, footer, and language switcher are localized in Arabic and English.
- The switch is visible and usable in anonymous, authenticated, and minimal-shell states.
- Existing authentication navigation visibility remains unchanged.
- No language switch can alter authentication session state or authorization visibility by itself.

**Required unit/integration tests**

- Integration tests verify layout language/direction and Arabic/English text.
- Integration tests verify the switch is present in normal and minimal-shell layouts.
- Integration tests verify Login/Logout visibility still follows authentication state.
- Accessibility checks cover focus, accessible names, keyboard operation, and narrow/desktop layouts.

**Required verification**

- Build Web and run affected integration/UI tests.
- Inspect rendered normal and minimal-shell HTML in both cultures.
- Review layout navigation and switch markup manually with keyboard and mobile/desktop viewports.

---

## LOC-001-T06 — Localize authentication and setup views/controllers

**Objective**

Localize all AUTH-003 authentication UI and the in-scope `/seed` Web setup UI without changing security behavior.

**Dependencies**

- LOC-001-T04.
- LOC-001-T05.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Views/Account/Login.cshtml`
- `src/ClothingStoreERP.Web/Views/Account/AccessDenied.cshtml`
- `src/ClothingStoreERP.Web/Views/InitialSetup/Index.cshtml`
- `src/ClothingStoreERP.Web/Controllers/AccountController.cs`
- `src/ClothingStoreERP.Web/Controllers/InitialSetupController.cs`
- `src/ClothingStoreERP.Web/wwwroot/js/site.js`

**Implementation steps**

1. Replace Login titles, labels, buttons, marketing copy, password-toggle text, security note, and generic authentication failure text with shared resources.
2. Replace Access Denied titles, explanations, and return links with shared resources.
3. Replace Initial Setup titles, labels, status messages, setup success/failure text, and error notices with shared resources.
4. Replace password-toggle JavaScript accessible names and visible text with server-rendered localized values or Razor-provided localized resource values.
5. Preserve password masking, password clearing, identifier retention, generic failures, and safe local redirects.
6. Preserve setup success and provisioning boundaries: no account creation or Seed behavior is introduced or changed in LOC-001.
7. Preserve HTTP 403, Login challenges, post-login `Home/Index`, post-logout Login destination, `AdminOnly`, and active-account behavior.

**Acceptance criteria**

- Login, Logout navigation, Access Denied, Initial Setup, setup notices, and password-toggle UI are complete in Arabic and English.
- Generic authentication failures remain generic and localized.
- Passwords and sensitive account details are never rendered or logged.
- Existing post-login/post-logout destinations and 403 behavior remain unchanged.
- The separate Seed console project and console messages are untouched.

**Required unit/integration tests**

- Integration tests load Login, Logout navigation, Access Denied, Initial Setup, and setup success/error states in both cultures.
- Integration tests verify generic authentication failures and no password disclosure in both cultures.
- Integration tests verify Login challenge, 403, return URL, and logout behavior remains unchanged.

**Required verification**

- Build Web and run focused AUTH-003 UI/security tests in both cultures.
- Inspect rendered authentication/setup markup and accessible password-toggle names.
- Re-run existing Identity and authorization regression tests relevant to the views/controllers.

---

## LOC-001-T07 — Localize remaining pages, error UI, JavaScript text, and status messages

**Objective**

Remove remaining in-scope hard-coded UI text and cover application/error/status pages.

**Dependencies**

- LOC-001-T04.
- LOC-001-T05.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Views/Shared/Error.cshtml`
- `src/ClothingStoreERP.Web/Views/Home/Index.cshtml`
- `src/ClothingStoreERP.Web/Views/Home/Privacy.cshtml`
- `src/ClothingStoreERP.Web/Controllers/HomeController.cs`
- `src/ClothingStoreERP.Web/wwwroot/js/site.js`, only for localized JavaScript-visible text
- `src/ClothingStoreERP.Web/Models/ErrorViewModel.cs`, only if it gains resource-backed user-facing labels

**Implementation steps**

1. Replace Home, Privacy, Error, request ID labels, development-mode notices, and status text with shared resources.
2. Ensure `UseStatusCodePagesWithReExecute` and exception/error rendering retain the active culture and matching language/direction metadata.
3. Avoid exposing development exception details or secrets in deployed error UI.
4. Localize only JavaScript-visible confirmation, prompt, status, and password-toggle text that actually exists.
5. Do not add JavaScript localization packages or store business data in JavaScript resources.

**Acceptance criteria**

- All in-scope normal, status, and error UI text is sourced from shared resources in both cultures.
- Re-executed status/error pages have matching `lang`/`dir` and resources.
- No sensitive exception or credential detail becomes localized or newly visible.
- Existing status codes and error-handling behavior remain unchanged.

**Required unit/integration tests**

- Integration tests render Home, Privacy, Error, 404, and Access Denied in both cultures.
- Integration tests verify status-code behavior and re-execution remain correct.
- Integration tests verify no unexpected English fallback or secret detail on Arabic/error responses.

**Required verification**

- Build Web and run affected MVC integration/UI tests.
- Inspect normal and re-executed status/error HTML in both cultures.

---

## LOC-001-T08 — Implement Bootstrap 5.3.3 RTL/LTR asset selection and direction-aware styles

**Objective**

Use existing Bootstrap 5.3.3 LTR/RTL assets and direction-aware CSS without upgrading Bootstrap or adding a package.

**Dependencies**

- LOC-001-T05.
- LOC-001-T06.
- LOC-001-T07.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml`
- `src/ClothingStoreERP.Web/wwwroot/css/site.css`
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml.css`, only if scoped corrections are required

**Implementation steps**

1. Select `bootstrap.min.css` for `en-US` and `bootstrap.rtl.min.css` for `ar-EG`.
2. Keep `bootstrap.bundle.min.js` shared in both cultures.
3. Set the HTML direction consistently with the active culture.
4. Review custom physical CSS declarations such as `right`, `left`, `border-*`, and `padding-*`; replace or mirror them logically where needed.
5. Prefer Bootstrap logical spacing/alignment utilities and document-direction-aware custom overrides.
6. Review navbar collapse, forms, input groups, tables, grids, cards, dialogs, dropdowns, menus, icons, footer, and validation feedback.
7. Do not mirror brand marks or fixed symbols unless the symbol is directionally meaningful.
8. Do not reverse SKU, barcode, identifiers, numbers, or business values solely due to RTL direction.

**Acceptance criteria**

- English uses the existing Bootstrap LTR asset and Arabic uses the existing Bootstrap RTL asset.
- Bootstrap remains 5.3.3 and no package/upgrade occurs.
- Navigation, forms, tables, spacing, alignment, icons, responsive layouts, and validation feedback work in both directions.
- Business identifiers and values remain visually unambiguous and are not reversed.

**Required unit/integration tests**

- Integration tests verify the selected Bootstrap stylesheet in Arabic and English.
- Integration tests verify Bootstrap JavaScript and application assets remain served.
- Accessibility/responsive checks cover representative narrow and desktop viewports for key pages.

**Required verification**

- Build Web.
- Render Login, Access Denied, Initial Setup, navigation, Home, and Error in both directions.
- Check mobile/desktop layouts for clipping and horizontal overflow.

---

## LOC-001-T09 — Localize ViewModels, DataAnnotations, server validation, and jQuery validation

**Objective**

Make MVC server validation and existing jQuery Validation/Unobtrusive Validation produce equivalent localized rule messages in both cultures.

**Dependencies**

- LOC-001-T04.
- LOC-001-T05.
- LOC-001-T06.

**Files expected to be modified**

- `src/ClothingStoreERP.Web/Models/LoginViewModel.cs`
- `src/ClothingStoreERP.Web/Models/InitialSetupViewModel.cs`
- `src/ClothingStoreERP.Web/Controllers/AccountController.cs`
- `src/ClothingStoreERP.Web/Controllers/InitialSetupController.cs`
- `src/ClothingStoreERP.Web/Views/Shared/_ValidationScriptsPartial.cshtml`, only if needed to retain/reorganize existing assets

**Implementation steps**

1. Replace DataAnnotation display names and English `ErrorMessage` values with resource-backed shared resources.
2. Preserve `[Required]`, `[StringLength]`, `[Compare]`, `[Display]`, `[DataType]`, and all existing field behavior.
3. Preserve server-side MVC model validation as authoritative.
4. Keep existing jQuery Validation and jQuery Unobtrusive Validation assets.
5. Ensure resource-backed DataAnnotations generate matching localized `data-val-*` messages.
6. Inspect existing JavaScript; no custom jQuery Validation rule currently exists, so do not add a locale package or custom JavaScript validation mechanism.
7. If a future custom rule is encountered, localize it through Razor/shared resource values and test it separately; do not assume a locale library.
8. Preserve field-associated validation, summary announcements, password clearing, and no password echoing.

**Acceptance criteria**

- Server validation and unobtrusive client validation expose equivalent Arabic/English messages for the same rule.
- MVC server validation remains authoritative over client validation.
- Password values never appear in validation output, HTML, logs, or responses.
- Missing required fields, string length, and password-confirmation comparison behave exactly as before apart from localized UI text.
- No new validation package or locale package is added.

**Required unit/integration tests**

- Unit tests validate ViewModels in both cultures and assert localized field names/messages and no password echo.
- Integration tests submit missing/invalid Login and Initial Setup forms in both cultures.
- Integration tests assert localized field-summary associations and `data-val-*` output.
- Integration tests confirm client/server differences do not weaken server-side validation.

**Required verification**

- Build Web and unit/integration test projects.
- Run focused validation and existing AUTH-003 UI tests.
- Inspect generated unobtrusive markup and rendered field validation in Arabic and English.

---

## LOC-001-T10 — Verify culture/cookie and language-switch behavior

**Objective**

Complete focused verification of culture resolution, cookie persistence/security, switching, and open-redirect prevention.

**Dependencies**

- LOC-001-T01 through LOC-001-T09 must all be complete before T10 begins.

**Files expected to be modified**

- None unless focused test defects require changes in already scoped Web localization files.

**Files expected to be created**

- Additional unit/integration localization test files only if existing test files cannot cover the scenarios.

**Implementation steps**

1. Verify no-cookie and invalid-cookie requests resolve to Arabic.
2. Verify only plain `ar-EG` and `en-US` values are accepted.
3. Verify raw duplicate cookie-name occurrences resolve to Arabic and never select the first or last duplicate.
4. Verify the cookie is persistent, HttpOnly, independent of authentication cookies, and uses the approved one-year decision and cookie attributes.
5. Verify `SameSite=Lax` and Production `Secure=Always` behavior.
6. Verify the explicit environment-aware local HTTP/HTTPS policy does not weaken Production.
7. Verify POST-only, antiforgery-protected switching and GET/missing/invalid antiforgery rejection.
8. Verify external, protocol-relative, malformed, and unsafe return destinations cannot redirect externally.
9. Verify a culture switch does not issue or invalidate an authentication cookie.

**Acceptance criteria**

- Culture resolution and persistence pass every valid/invalid/duplicate scenario.
- Language switching cannot create an open redirect or change authentication state.
- Production secure-cookie behavior is preserved and local testing policy is explicit and isolated.
- Existing antiforgery behavior is unchanged outside the culture-switch endpoint.

**Required unit/integration tests**

- Run all provider/cookie unit tests.
- Run integration tests for default, valid, invalid, duplicate, persistence, POST/GET, antiforgery, local return, and external return cases.
- Re-run existing AUTH-003 antiforgery and authentication-state tests.

**Required verification**

- Build affected projects.
- Run focused unit and integration suites.
- Review Set-Cookie headers and raw Cookie-header test behavior.

---

## LOC-001-T11 — Verify authentication, business-data, accessibility, and responsive behavior

**Objective**

Verify that localization does not alter security or business-data behavior and meets RTL/LTR accessibility and responsive requirements.

**Dependencies**

- LOC-001-T06 through LOC-001-T10.

**Files expected to be modified**

- Only in-scope localization files identified by a concrete accessibility or localization defect

**Implementation steps**

1. Test Login, Logout, Access Denied, setup, navigation, validation, and error UI in both cultures.
2. Verify Identity password, lockout, active-account, Security Stamp, cookie, `AdminOnly`, and redirect behavior remain unchanged.
3. Verify localization introduces no currency conversion and no change from EGP to USD or another currency implication.
4. Do not add or execute currency-property tests for fields or features that do not exist in the project.
5. Test representative business values entered in one culture and switched in another; verify stored/displayed underlying values remain unchanged.
6. Verify language switching does not translate or rewrite SKUs, barcodes, names, addresses, notes, quantities, or identifiers.
7. Verify WCAG 2.2 Level AA applicable requirements for labels, accessible names, focus, validation announcements, contrast, reflow, and keyboard operation in both cultures.
8. Verify logical reading/tab order, RTL and LTR navigation, no horizontal overflow, and no clipped controls.

**Acceptance criteria**

- AUTH-001, AUTH-002, and AUTH-003 security behavior remains unchanged.
- Business data remains unchanged across culture switches.
- EGP remains the business-currency rule and no USD implication or currency conversion is introduced.
- Both Arabic and English pages meet the applicable WCAG 2.2 Level AA and responsive requirements, or unresolved blockers are explicitly documented.

**Required unit/integration tests**

- Unit/integration tests cover culture-independent business values and confirm that localization introduces no currency conversion or business-data modification.
- Authentication integration tests verify challenge, 403, Login, Logout, cookie, and redirect behavior in both cultures.
- Accessibility/responsive verification covers Login, Access Denied, setup, navigation, validation, and error states.

**Required verification**

- Run focused unit/integration suites and existing AUTH-001/AUTH-002/AUTH-003 regressions.
- Complete keyboard and assistive-technology checks in Arabic and English.
- Complete narrow and desktop viewport checks for overflow and clipped content.

---

## LOC-001-T12 — Complete comprehensive localization regression verification

**Objective**

Perform final scoped verification of the complete localization implementation and report unresolved verification accurately.

**Dependencies**

- LOC-001-T01 through LOC-001-T11.

**Files expected to be modified**

- Only in-scope implementation files if final concrete defect fixes are required.

**Implementation steps**

1. Build the Web project and solution where appropriate.
2. Run all localized unit tests and the existing xUnit/ASP.NET MVC integration suites.
3. Run all existing Identity, Admin-only, active-account, cookie, lockout, antiforgery, and AUTH-003 security regressions that are executable under the existing approved test process.
4. Verify all shared resource keys exist in both `.resx` files.
5. Verify Arabic and English page coverage, RTL/LTR assets, `lang`/`dir`, validation, switching, and cookie behavior.
6. Verify no database, migration, Seed, new project/package, business entity, or currency functionality change exists.
7. Review the final diff for English fallback text, hard-coded UI text, secret exposure, open redirects, and authentication/authorization drift.
8. Report passed, skipped, and blocked verification explicitly; do not claim unexecuted database or accessibility results.

**Acceptance criteria**

- All required executable tests/builds pass, or remaining failures and blockers are explicitly reported.
- Both cultures satisfy complete in-scope UI coverage and RTL/LTR responsiveness.
- Existing security and redirect behavior is unchanged and evidenced.
- No scope violation exists in the final diff.
- No task is represented as complete unless its acceptance criteria and verification have passed.

**Required unit/integration tests**

- Run focused localization unit/resource/provider/cookie tests.
- Run existing and new MVC integration tests for rendered UI, assets, validation, switching, security, and status behavior.
- Run existing Identity and authorization regression suites using only the existing approved test process and targets.

**Required verification**

- Build the narrowest affected projects, then build the solution if focused builds pass.
- Run unit and integration test suites in scope.
- Complete final diff, scope, security, resource-completeness, accessibility, and responsive review.
