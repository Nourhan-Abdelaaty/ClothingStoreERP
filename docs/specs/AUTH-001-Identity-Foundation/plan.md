# AUTH-001 Phase 1 Implementation Plan: Identity Foundation

**Status:** Proposed — pending review and approval  
**Scope:** Planning only; no implementation, migration, package, or database changes are part of this document.

## 1. Objective

Establish the persistence and web-host foundation for AUTH-001 using the existing ASP.NET Core MVC, EF Core, SQL Server, and simplified Clean Architecture solution.

Phase 1 is limited to Identity infrastructure, dependency injection, configuration, middleware, the approved cookie/session enforcement, and schema readiness. It does not implement the complete login/account-management user experience and does not complete AUTH-001. It must not introduce public registration, an Employee role, employee authentication, or a business/security policy not approved by the Product Owner.

### Decision status and source alignment

This plan distinguishes:
- **Confirmed requirement** — explicitly approved by the Product Owner.
- **Technical recommendation** — an implementation option, not a new business rule.
- **Technical item for review** — implementation choice must preserve the approved behavior and must not introduce a new business rule.

### Confirmed requirements used by this plan

- Only the `Admin` role is defined initially.
- The Admin creates employee accounts and sets their initial passwords.
- Public registration is disabled.
- The first Admin is provisioned through Seed.
- Passwords require at least 12 characters, an uppercase letter, a lowercase letter, and a digit; special characters are not required.

The finalized authentication decisions are: lockout after 5 consecutive failed attempts for 15 minutes; a 1-hour sliding inactivity timeout; no Remember Me or persistent authentication cookies; Login accepts Username or Email in one identifier input; and every authenticated protected request reads `IsActive` directly from the shared database without caching, rejecting the request and invalidating the cookie when inactive. The initial Admin uses Username `Admin` and Password `Admin`, may keep that password, and is not subject to a first-login change gate. The exact `Admin` password exception is limited to that account; global Identity password options remain unchanged for all other accounts. This foundation plan retains its scope and does not implement Login or the Seed workflow.

## 2. Scope and Boundaries

### In scope for Phase 1

- Configure ASP.NET Core Identity with SQL Server persistence.
- Define only the Identity user state required by confirmed account lifecycle requirements.
- Support only the `Admin` role and configure an explicit Admin-only authorization policy; do not install a global fallback policy or change existing public routes in this phase.
- Configure the confirmed exact global password policy, approved lockout (5 consecutive failures / 15 minutes), one-hour sliding cookie lifetime, and the approved HTTPS/antiforgery requirements. Verify non-persistent ticket issuance through a Phase 1 test sign-in; production Login remains deferred.
- Configure per-protected-request `IsActive` validation using a direct uncached database read; reject and invalidate the cookie when inactive. Do not implement Login UI or Remember Me.
- Configure a one-hour cookie ticket lifetime and ensure all authenticated activity renews the ticket, so the one-hour interval measures inactivity rather than time since login.
- Register authentication and authorization middleware in the required order.
- Prepare EF Core migration tooling and the initial Identity schema plan, without creating or applying migrations in this planning task.
- Add focused integration verification for the foundation, including ticket renewal/expiry and account-state enforcement.

### Out of scope for Phase 1

- Login, logout, account management, password reset/change, access-denied, or employee-account MVC screens and actions.
- Public registration or employee authentication.
- Initial Admin provisioning execution or credential entry. The confirmed approach is Seed; define its exact invocation and integrate it after the Identity persistence foundation is reviewed. The seed must not duplicate an Admin or reset an existing password.
- Audit-event behavior, audit persistence, and retention enforcement. The approved specification includes audit events and 90-day retention, but these are not part of this Identity foundation phase. No cleanup job or retention mechanism is selected here.
- Applying database changes to any database.
- Introducing packages unless implementation discovers a concrete missing dependency.

Phase 1 may register the Identity and Admin authorization services before login endpoints exist. The hosting experience must remain understandable while those endpoints are deferred; the route policy decision is listed below.

### Requirement allocation and deferred work

| AUTH-001 requirement | Phase 1 disposition |
|---|---|
| Identity persistence, `IsActive` model state, global password options, lockout options, Admin-only policy, secure one-hour cookie configuration, test verification of non-persistent ticket issuance, one-hour inactivity enforcement, per-protected-request active-state check, antiforgery, middleware order, and schema readiness | Foundation implementation in this phase. |
| Initial Admin creation with Username/Password `Admin`, the one-account password exception, role creation/assignment, and idempotent explicit Seed execution | Deferred to AUTH-002. AUTH-001 configures no global exception and contains no Seed implementation. |
| Username-or-Email login, generic credential errors, login UI/endpoint, lockout behavior exercised through real login, successful-login destination, and Logout | Deferred to a later authentication workflow; Phase 1 establishes only the supporting Identity/cookie policy and protected-request enforcement. |
| Employee account creation, password assignment/reset, Admin password changes, account-status administration, and employee authentication/self-service | Deferred to later approved implementation phases. Employee authentication remains prohibited in the current phase. |
| Audit events, audit storage, and 90-day retention | Deferred; no audit implementation or retention mechanism is selected in Phase 1. |

The scope is limited to the rows marked for Phase 1. Meeting the foundation acceptance tests does not mean that AUTH-001 as a whole is implemented.

## 3. Existing Architecture and Findings

### Solution and project boundaries

The solution contains:

- `ClothingStoreERP.Domain` — .NET 10 class library; currently has domain folders but no authentication or persistence code.
- `ClothingStoreERP.Application` — .NET 10 class library; references Domain and has application-oriented folders, but no authentication use cases or registrations were found.
- `ClothingStoreERP.Infrastructure` — .NET 10 class library; references Application and Domain. It contains `Identity/ApplicationUser.cs`, `Persistence/ApplicationDbContext.cs`, and `DependencyInjection.cs` for Identity/SQL Server registration. No authored EF migration is present.
- `ClothingStoreERP.Web` — ASP.NET Core MVC .NET 10 project; references Application and Infrastructure.
- `ClothingStoreERP.UnitTests` — xUnit project referencing Domain and Application.
- `ClothingStoreERP.IntegrationTests` — xUnit project referencing Web and using `Microsoft.AspNetCore.Mvc.Testing`.

The integration project contains `Authentication/IdentityFoundationTests.cs`, covering Identity registration/options, the password policy, the sole custom user property, Admin authorization, cookie baseline, antiforgery, and middleware behavior. Its current test authentication handler uses request headers and bypasses the Identity application cookie, so new/extended tests must exercise the actual cookie pipeline for ticket renewal, expiration, and `IsActive` validation. The unit test project has no authored test source files at the time of this plan update.

### Dependencies and packages

Infrastructure already references:

- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15
- `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15
- `Microsoft.EntityFrameworkCore.Design` 10.0.15 (private assets)

The Web project references Infrastructure, so its ASP.NET Core host can consume Identity/EF services transitively. No new package is planned. The integration test project already has `Microsoft.AspNetCore.Mvc.Testing` 10.0.15.

### Persistence and configuration

- `ApplicationDbContext` and Identity model registration exist. No authored EF migration currently exists.
- `appsettings.json` and `appsettings.Development.json` currently contain a local `ClothingStoreERP_Dev` SQL Server connection string; treat it as development configuration only, not a production or provisioning target.
- No database initialization or migration call exists.
- Do not commit production credentials or add additional secrets to configuration files. Resolve deployment database configuration through secure external providers and verify the target explicitly.

### Web host and MVC conventions

`Program.cs` currently registers Infrastructure Identity services, cookie authentication, the Admin-only authorization policy, MVC antiforgery, production exception handling/HSTS, HTTPS redirection, routing, authentication, and authorization. The conventional MVC route is `{controller=Home}/{action=Index}/{id?}` with static assets. It does not implement Login/Logout or run Seed/migrations.

The only controller is the scaffold-style `HomeController`; it exposes Index, Privacy, and Error. Views are Razor views using the shared layout. There are no authentication controllers, view models, or account views. Existing error handling is the standard production exception handler plus an Error view. Logging is the default ASP.NET Core logging configuration; no application-specific logging abstraction was found.

### Architecture implications

- Identity EF persistence belongs in Infrastructure, not Domain.
- The Web project is the composition root and should invoke Infrastructure registration.
- Do not add Identity types to Domain or make Application depend on Infrastructure.
- Existing project references are sufficient for Phase 1; no reference changes are proposed.

## 4. Projects and Responsibilities

| Project | Phase 1 responsibility |
|---|---|
| `ClothingStoreERP.Domain` | No changes planned. Authentication persistence and Identity framework concerns do not belong in the business Domain in this phase. |
| `ClothingStoreERP.Application` | No new use case is required for foundation-only registration. Authentication/account use-case interfaces and rules should be added here when corresponding workflows are planned. |
| `ClothingStoreERP.Infrastructure` | Own the Identity user, `IdentityDbContext`, EF mapping, SQL Server registration, Identity options, and infrastructure DI extension. |
| `ClothingStoreERP.Web` | Own configuration composition, MVC antiforgery filter registration, authorization policy registration if not encapsulated by Infrastructure, and middleware ordering. No login or account routes in Phase 1. |
| `ClothingStoreERP.UnitTests` | Add tests only for isolated application/domain behavior if Phase 1 creates such behavior; none is currently in scope. |
| `ClothingStoreERP.IntegrationTests` | Verify service registration, options, authorization/middleware behavior, and EF model/schema behavior where a safe test database is available. |

## 5. Proposed Identity and Context Design

### Identity user

Keep the existing `ApplicationUser : IdentityUser` in Infrastructure's `Identity` area as is; it already has exactly one custom property for Phase 1:

- **`IsActive` — confirmed:** employee accounts can be deactivated/reactivated; deactivated accounts cannot authenticate. Persisting this status is justified by that approved requirement. Deactivation must also immediately invalidate existing sessions; `IsActive` alone does not revoke already-issued cookies.

Do not add `MustChangePassword` or any other custom Identity user property. The initial Admin is not required to change the bootstrap password; no first-login status tracking or access gate is part of this feature. The initial Admin's exact `Admin` password exception must be implemented later through the separate Seed workflow without changing the global Identity password policy for other accounts.

Do not add employee role, permission, branch, profile, or unrelated business fields.

### Roles

Use the standard `IdentityRole` type and the single role name `Admin`. Do not define an Employee role or seed roles automatically on every Web startup. **Confirmed:** AUTH-002's separate explicit Seed operation provisions Username `Admin` with Password `Admin`, sets the bootstrap account active, and assigns the `Admin` role. The one-account password exception must not change global password validation. Seed must avoid duplicate Admin creation and must not overwrite an existing Admin password; its executable/invocation and narrowly scoped password-hashing path belong to AUTH-002, not this foundation plan.

### Identity DbContext

Modify the existing `ApplicationDbContext` in Infrastructure only as needed; it already derives from `IdentityDbContext<ApplicationUser, IdentityRole, string>`. It should:

- Include the standard ASP.NET Core Identity entities/tables.
- Apply any user/Identity mapping explicitly required by the schema.
- Be the single initial context for Identity persistence; future module entities may be added without moving Identity into Domain.
- Avoid introducing an audit entity or unrelated business tables in this foundation phase.

A design-time context factory may be added if `dotnet ef` cannot create the context from the Web startup without requiring runtime services. It must read configuration through standard providers and must not embed connection data.

## 6. Exact File Plan

The actions below reflect inspection of the current solution; no project-reference or package changes are planned.

| File | Action | Responsibility |
|---|---|---|
| `src/ClothingStoreERP.Infrastructure/Identity/ApplicationUser.cs` | Keep as is | Already derives from `IdentityUser` and has exactly one custom property, `IsActive`. Do not add `MustChangePassword` or any other custom user property. |
| `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs` | Keep as is | Already derives from `IdentityDbContext<ApplicationUser, IdentityRole, string>` and accepts typed context options. |
| `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` | Modify | Extend the existing `AddInfrastructure` registration with the approved Identity lockout options and the Identity sign-in/security-stamp validation services required by the Web cookie event. Preserve its SQL Server and Identity store registrations and global password rules; application-cookie options/events remain configured in Web. |
| `src/ClothingStoreERP.Web/Program.cs` | Modify | Extend the existing Infrastructure/authentication/cookie/authorization/antiforgery registration for the approved one-hour behavior and composed application-cookie events; preserve Identity Security Stamp validation, middleware ordering, HTTPS, exception, static asset, and route behavior. |
| `src/ClothingStoreERP.Web/Authentication/ActiveUserCookieEvents.cs` | Create | Scoped `CookieAuthenticationEvents` implementation for the Identity application cookie. Explicitly invoke Identity's `SecurityStampValidator.ValidatePrincipalAsync` first and continue only if it accepts the principal; then, on a routed authenticated protected request, read `IsActive` directly from the shared database without caching and reject/sign out inactive or unverifiable users. Renew accepted tickets for authenticated activity. |
| `src/ClothingStoreERP.Web/appsettings.json` | Keep as is | Existing local development configuration only; do not add secrets or change the configured target as part of this phase. |
| `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/*` | Create later, after approval | Generated initial Identity migration and model snapshot; no migration currently exists. Review before explicit application. |
| `tests/ClothingStoreERP.IntegrationTests/Authentication/IdentityFoundationTests.cs` | Modify | Existing test file. Extend coverage for Security Stamp and active-user cookie-event composition, actual Identity cookie ticket renewal/expiry and non-persistence, inactive and missing users, database-check failure, cookie deletion, and shared-database cross-instance behavior. The current header authentication handler is insufficient for these scenarios. |
| `tests/ClothingStoreERP.UnitTests/*` | Keep as is | No isolated business behavior is introduced in Phase 1 that warrants unit tests. |

No Login/Logout or EmployeeAccount controller, view, or ViewModel is proposed for Phase 1. Login is a later behavior phase and must accept Username or Email in one identifier input. The separate initial Admin Seed executable and the exact `Admin` password exception are owned by AUTH-002; Phase 1 must not duplicate Seed behavior or weaken global Identity password validation.

## 7. Required Dependency Injection Configuration

Keep Infrastructure responsible for persistence and Identity services; keep environment/configuration selection, cookie events, authorization policy, antiforgery, and middleware composition in Web. The existing `AddInfrastructure` extension already receives the configured SQL Server connection value and registers the context and EF-backed Identity stores.

Infrastructure owns Identity registration, EF Core persistence, SQL Server configuration, and Identity password/lockout options. Extend the existing registration only to cover:

1. The confirmed global password requirements exactly (`RequiredLength = 12`, uppercase/lowercase/digit required, `RequireNonAlphanumeric = false`, and `RequiredUniqueChars = 0`) and the approved lockout options (`MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 15 minutes`). Keep the initial Admin's `Admin` exception confined to the separate AUTH-002 Seed path; do not change global password validation.
2. Identity services backed by the existing `ApplicationDbContext`, including the sign-in/security-stamp validation services needed by the application-cookie pipeline. Add default token providers only if required for an in-scope Identity operation; avoid unused token workflows or external packages.

Web owns application-cookie configuration/events, authorization policies, antiforgery, and middleware composition. In `Program.cs`, configure the application cookie with a one-hour ticket lifetime and sliding expiration; register the custom cookie event while preserving and explicitly invoking Identity Security Stamp validation. Cookie persistence is determined when a sign-in ticket is issued, not by a general `CookieAuthenticationOptions` persistence property. Phase 1 must use a test-only sign-in mechanism with `IsPersistent = false` to verify the intended session-cookie behavior. The future Login workflow must also explicitly issue non-persistent tickets and must not expose Remember Me. The custom event checks current `IsActive` directly from the shared database on every authenticated protected request without caching, rejects/signs out inactive or unverifiable users, and renews accepted tickets for authenticated activity. Preserve the existing `AdminOnly` policy, antiforgery filter, and middleware order; do not add a fallback policy or change public routes.

Do not place connection-string literals, Admin credentials, or provisioning credentials in DI registration code. Keep the database query in the Web cookie-validation integration limited to the required status lookup; do not introduce new application abstractions solely for this check.

## 8. Authentication and Cookie Configuration

### Confirmed password requirements

Configure ASP.NET Core Identity to enforce exactly:

- Minimum length: 12 characters.
- At least one uppercase letter.
- At least one lowercase letter.
- At least one digit.
- Special characters are optional; they must not be required.
- Set `RequiredUniqueChars = 0` explicitly so ASP.NET Core Identity's default unique-character requirement is not retained.
- No other password complexity or unique-character rule may be introduced.

### Confirmed login/account policies for dependent authentication work

- **Lockout:** 5 consecutive failed login attempts per account, followed by a 15-minute lockout. Phase 1 configures the Identity lockout options only; the future Login workflow must opt failed password attempts into lockout (for example, `SignInManager.PasswordSignInAsync(..., lockoutOnFailure: true)`).
- **Inactivity:** 1-hour sliding timeout; authenticated activity renews the timeout.
- **Remember Me:** unsupported in the initial version; future Login must issue a non-persistent ticket (`AuthenticationProperties.IsPersistent = false`) and must not expose a Remember Me option.
- **Identifier:** a single Login identifier accepts either Username or Email. Do not require both; the initial Admin uses Username `Admin` and has no prescribed email.
- **Initial Admin password:** Username `Admin` / Password `Admin` is provisioned separately. The initial Admin may continue using this password; no first-login change gate is required. The exception must not change global Identity options for other accounts.

### Cookie security and SameSite

Configure cookie authentication with `HttpOnly` and secure transmission in production, as required. `SameSite` is a technical configuration choice, not a business rule. **Recommendation:** use the framework's `Lax` behavior for this first-party MVC application, which generally permits top-level navigations while restricting cross-site cookie sending for unsafe requests. Confirm actual form/navigation needs and test antiforgery behavior before settling the value. Do not use `SameSite=None` unless a documented cross-site requirement exists, because it requires Secure cookies and broadens cross-site cookie sending.

Configure the application cookie with `ExpireTimeSpan = TimeSpan.FromHours(1)` and `SlidingExpiration = true`. These options define the ticket lifetime and sliding-renewal behavior; they do not themselves make a sign-in ticket non-persistent. Persistence is set on the authentication properties when issuing the ticket (`IsPersistent = false`). Phase 1 has no Login endpoint, so use a test-only sign-in mechanism that explicitly sets `IsPersistent = false` and verify the resulting cookie is a browser-session cookie; future Login must do the same and must not expose Remember Me.

Cookie/ticket expiration alone is not a precise last-activity tracker: the built-in sliding handler renews only after a portion of the ticket lifetime has elapsed. Therefore, the composed application-cookie validation event must request ticket renewal for each successful authenticated request, issuing a renewed one-hour ticket from that activity. Validate behavior with controlled time in tests. Preserve secure and HttpOnly settings. The `SameSite` value remains a technical configuration item for review; do not change it without validating antiforgery and application navigation behavior.

### Deactivation and immediate session invalidation

**Confirmed requirement and selected behavior:** every authenticated request to a protected resource must read the current `ApplicationUser.IsActive` value directly from the shared database without caching. If inactive, reject the request and invalidate the user's authentication session/cookie immediately. This must work across application instances; default periodic Security Stamp validation alone is insufficient if it permits access after deactivation. A request already in progress when deactivation commits is not retroactively cancelled; the next protected request must be denied.

**Current registration finding:** Infrastructure uses `AddIdentityCore<ApplicationUser>()` with roles and EF stores, while Web separately adds the Identity application cookie with `AddCookie`. This is not the `AddIdentity<TUser, TRole>()` setup that wires `SecurityStampValidator.ValidatePrincipalAsync` as the application cookie's default `OnValidatePrincipal`; do not assume default Security Stamp validation is currently active.

**Verified framework behavior and proposed integration:** In the project's ASP.NET Core Identity 10.0.15 source, `AddIdentity<TUser, TRole>()` registers the application cookie with `OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync`; the static helper resolves `ISecurityStampValidator` from request services. `AddIdentityCore<TUser>()` does not register the security-stamp validator or `SignInManager`. Its `AddSignInManager()` extension registers `SignInManager`, `ISecurityStampValidator`, and `PostConfigureSecurityStampValidatorOptions`. `SecurityStampValidatorOptions.ValidationInterval` defaults to 30 minutes. The framework validator uses the ticket's `Properties.IssuedUtc`, validates when the interval is due (or that timestamp is absent), refreshes the principal and requests renewal on success, and rejects/signs out on stamp failure. The helper returns `Task`, not a validity result; rejection is observable because `CookieValidatePrincipalContext.RejectPrincipal()` sets `context.Principal` to null.

For this existing `AddIdentityCore` plus separate Web cookie arrangement, register `AddSignInManager()` through the existing IdentityBuilder. In Web, set the application cookie's `EventsType` to the scoped `ActiveUserCookieEvents`; `EventsType` does not compose or preserve existing event callbacks, so the handler must explicitly await `SecurityStampValidator.ValidatePrincipalAsync(context)` and stop if `context.Principal` is null. Do not copy or reimplement the framework's stamp comparison, refresh, or sign-out behavior. The framework's default validation cadence is periodic (30 minutes), not a database stamp check on every request.

**Important interaction to resolve:** ASP.NET Core CookieAuthenticationHandler updates the ticket's `IssuedUtc` when `ShouldRenew` is requested. Since the approved inactivity behavior requires renewal on every authenticated activity, simply calling `SecurityStampValidator.ValidatePrincipalAsync(context)` against that refreshed `IssuedUtc` would keep moving the validator's 30-minute reference point and could indefinitely defer stamp validation for an active user. Do not claim that chaining the validator alone preserves its effective interval. Proposed technical approach for implementation review: keep a separate stamp-validation reference timestamp in authentication-ticket properties, pass that timestamp temporarily as `context.Properties.IssuedUtc` only while invoking the framework validator, then restore the ticket's actual issue timestamp; update the separate reference only after a successful due validation. Initialize it with ticket issuance in the test sign-in and future Login. This preserves the framework validator's default interval and implementation while leaving normal ticket renewal to enforce inactivity. Verify against the 10.0.15 implementation that successful validation with sliding expiration leaves the temporarily supplied timestamp untouched, restoration is safe, and principal refresh/rejection behavior remains intact. If this composition cannot be proven without reimplementing framework behavior or changing its interval, stop for technical review rather than silently weakening either policy.

Only after stamp validation has not rejected the principal should the event perform the direct, uncached `ApplicationDbContext.Users` lookup for current `IsActive` on each authenticated protected endpoint (excluding `AllowAnonymous`). Do not use a status claim or cache. A missing user or inactive status must reject the principal and sign out the Identity application scheme so the response expires the cookie. Public authenticated requests still renew the ticket but do not perform the protected-resource `IsActive` check; therefore a public renewal must never postpone the status check or grant access on the next protected request. Never renew after either validation rejects the principal.

If the database lookup throws or cannot complete, fail closed:
do not authorize the request, reject the principal, and expire the cookie rather than treating the account as active. Log a diagnostic without credentials or tokens. This can sign out users during a database outage; it is the consequence of fail-closed enforcement and should be covered by tests. Because each instance reads the shared database on each protected request, deactivation is observed on the next request at any instance. A request already in progress when deactivation commits is not retroactively cancelled. The uncached read and ticket renewal have query/load and response-cookie costs; these are operational risks, not grounds to weaken the approved behavior.

### Initial Admin password

The initial Admin is not required to change the provisioned password and may continue using `Admin`. Do not add a first-login flag, `MustChangePassword`, another custom `ApplicationUser` property, or an access gate. AUTH-002 owns provisioning of exactly Username `Admin` and Password `Admin`; it must leave global Identity password options and validators unchanged. AUTH-002 may use the configured `IPasswordHasher<ApplicationUser>` to hash the approved password for only the new bootstrap user, then persist through the no-password `UserManager.CreateAsync(user)` path. This approach must first be verified against ASP.NET Core Identity 10.0.15 and tested to prove it bypasses only `IPasswordValidator<ApplicationUser>` for that strictly identified initial bootstrap account. It must still run required user validation and Identity persistence, and it must verify successful `Admin` role creation and membership assignment using the normal role-management path; failures must not be reported as successful provisioning. Normal account creation and password changes continue through the unchanged global 12-character password policy. This is AUTH-002 technical design only and does not add Seed implementation to AUTH-001.

## 9. Authorization Policy

Register an explicit `AdminOnly` policy requiring authentication and the `Admin` role. When feature controllers are implemented, apply the policy server-side, not only in the UI. Ensure an authenticated user without the Admin role is denied rather than treated as an anonymous visitor.

Use the explicit `AdminOnly` policy on the protected controllers/actions when those endpoints are implemented. Do not introduce a global fallback policy or change the current Home/Privacy public routes without explicit approval. The route inventory and any broader policy remain pending technical/product review.

Employee accounts must not receive Admin membership. Since employee authentication is prohibited in the current phase, merely creating their Identity records must never create a valid application session. AUTH-002 explicitly requires the bootstrap Admin to be created with `IsActive = true`. AUTH-001 does not specify whether a newly created employee account starts active or inactive, and Phase 1 does not create employee accounts; do not infer a default from the CLR `bool` value. Resolve that initial employee state in the relevant approved account-creation specification before implementing that later workflow.

## 10. Anti-Forgery Configuration

Register a global MVC `AutoValidateAntiforgeryToken` filter for state-changing MVC requests. Safe HTTP methods should remain usable without a token as supported by ASP.NET Core antiforgery behavior. Ensure future account creation, status changes, password changes/resets, and logout POSTs use antiforgery validation.

No global exemption should be added for authentication routes. Do not rely on hiding forms/buttons or client-side validation as a substitute for server validation and authorization.

## 11. Middleware and Route Ordering

Preserve the current host behavior and arrange the pipeline so it follows this order:

1. Production exception handling and HSTS.
2. HTTPS redirection.
3. Routing.
4. Authentication (`UseAuthentication`).
5. Authorization (`UseAuthorization`).
6. Static asset and MVC endpoint mapping as currently configured, ensuring endpoint authorization metadata is evaluated by authorization middleware.

The key required change is to call authentication after routing and before authorization. Confirm the final placement against the current static-assets mapping and .NET 10 endpoint conventions during implementation. Do not add session middleware unless a concrete feature requires ASP.NET Core Session; cookie authentication does not require session state.

## 12. Database Configuration and Migration Strategy

### Configuration

- Obtain SQL Server configuration through ASP.NET Core configuration providers (environment-specific configuration or environment variables/secrets provider).
- Do not check in a real connection string or credentials.
- The current `appsettings*.json` files contain a local development connection string. Confirm an isolated test database and secure deployment connection source before running migrations or database integration tests; do not treat the checked-in local value as a production target.
- Application startup should fail explicitly with a useful configuration error if required database configuration is missing; do not silently skip Identity persistence.

### Migration plan (future implementation only)

1. Configure the Identity context and SQL Server provider.
2. Add a design-time factory only if needed for reliable EF tooling.
3. Generate an initial migration in Infrastructure for standard Identity tables and only the approved `ApplicationUser.IsActive` property.
4. Review the migration and model snapshot for only intended schema changes; confirm no other custom Identity user property is present.
5. Build and run tests before applying any migration.
6. Apply migration only to an explicitly identified local/test database after approval.
7. Do not invoke `Database.Migrate()` automatically in normal Web startup; database deployment should be explicit and controlled.
8. Record the migration command and target project/startup project in implementation notes after approval.

This planning task creates no migration and applies no schema/database changes.

## 13. Security Considerations

- ASP.NET Core Identity must own password hashing, verification, and lockout state; never store or log raw passwords.
- Prevent account enumeration with generic login failure responses in the later login phase.
- Require Admin authorization server-side; reject authenticated non-Admins.
- Do not expose registration endpoints.
- Do not assign roles to employee accounts.
- Keep credentials and connection strings out of source control and logs.
- Keep the first Admin provisioning operation separate, environment-credential based, idempotent, and non-resetting.
- Use HTTPS and secure, HttpOnly cookies in production.
- Do not support Remember Me or issue persistent authentication cookies in the initial version.
- Enforce CSRF protection on state-changing MVC operations.
- Apply the approved 1-hour sliding inactivity timeout, renewed by authenticated activity.
- On every authenticated protected request, query current `IsActive` directly from the shared database without caching; reject and invalidate the cookie if inactive. Do not rely solely on periodic Security Stamp validation.
- The initial Admin may retain `Admin`; do not add a first-login password-change gate or status property. Keep the exception out of global password policy.
- No Employee role, employee sign-in, or extra password complexity policy may be introduced.
- The full specification lists audit events and 90-day retention. They are outside this Identity foundation phase; no retention cleanup job or audit implementation is selected here.

## 14. Testing Strategy

Keep the existing xUnit projects and use the integration project's `IdentityFoundationTests.cs` and `WebApplicationFactory` dependency; extend the existing integration coverage for the finalized identity and session policies.

### Configuration and model tests

- Verify Identity services resolve using the registered EF Identity store and `ApplicationDbContext`.
- Verify exact password options: `RequiredLength = 12`, `RequireUppercase = true`, `RequireLowercase = true`, `RequireDigit = true`, `RequireNonAlphanumeric = false`, and `RequiredUniqueChars = 0`; verify no additional password rule is registered.
- Verify Identity lockout options are configured for 5 consecutive failures per account and 15 minutes. Phase 1 does not implement login attempts; verify `lockoutOnFailure` behavior with Login integration tests in its later phase.
- Verify HttpOnly/Secure cookie settings, `ExpireTimeSpan` of one hour, and sliding expiration. Through a Phase 1 test-only sign-in mechanism, issue a ticket with `AuthenticationProperties.IsPersistent = false`, verify it is non-persistent, and verify renewal on every successful authenticated request. The future Login flow must repeat this non-persistent sign-in behavior.
- With a controlled test clock, the test-only sign-in mechanism must issue the ticket with `AuthenticationProperties.IsPersistent = false`; verify browser-session cookie behavior and separately inspect server-side ticket renewal/expiration. Advance to just before one hour, make authenticated activity, and verify the renewed ticket remains valid for a further inactivity interval. With no activity, verify the server rejects the ticket at/after one hour on the next protected request. The absence of a browser `Expires` attribute alone does not prove correct inactivity enforcement.
- Verify authenticated activity renews the ticket on both protected and public endpoints. Explicit sequence: sign in active, make an authenticated public request that renews the ticket, change the user's persisted `IsActive` to false, then make the next protected request and verify it is rejected and the cookie is expired. A public renewal must not delay or bypass the protected-request `IsActive` check. Repeat cross-instance with shared database and compatible Data Protection keys.
- Verify every authenticated protected request performs a direct uncached database `IsActive` lookup. A missing user or inactive status, including after a preceding public request renewed the ticket, must be rejected; verify database lookup failures fail closed. Repeat with two application instances sharing the same database to prove cross-instance visibility.
- Verify a missing user and a database lookup exception both fail closed (no protected response); verify the cookie is rejected/expired and no status is treated as active. Ensure diagnostics do not contain credentials or tokens.
- Verify the `AdminOnly` policy requires authentication and the Admin role.
- Verify `ApplicationUser.IsActive` is the only custom Identity user property included in EF model metadata; confirm no other custom user property is present.
- Verify antiforgery filter registration for MVC state-changing requests.

### Web pipeline and cookie integration tests

- Anonymous requests to a protected endpoint follow the configured challenge behavior; authenticated non-Admin requests are denied by the Admin policy; an active Admin identity is authorized.
- Exercise the real Identity application-cookie scheme rather than only the current header-based test handler for session/account-state tests. Test-only sign-in explicitly uses `AuthenticationProperties.IsPersistent = false` and produces no persistent cookie expiration.
- Verify the composed cookie event invokes the Identity 10.0.15 Security Stamp validator with its default 30-minute interval and performs the custom active-state check only if the validator leaves `context.Principal` non-null. Initialize the separate stamp-reference property at test sign-in; with a controlled clock, renew tickets repeatedly before 30 minutes and then cross the 30-minute stamp-validation boundary. Prove the framework validator runs at its original cadence, valid stamps refresh the principal, and a due stale stamp rejects before any `IsActive` query can authorize access.
- Verify the configured lockout options here; exercise actual failed-attempt lockout only in the later Login implementation tests, where failed password sign-in opts into lockout.
- Authenticated activity refreshes the ticket on both protected and public endpoints; continuous activity within the one-hour inactivity window keeps the session authenticated, while no activity for one hour causes the next protected request to be rejected.
- Explicit sequence: sign in with an active user, make an authenticated public request and verify ticket renewal, change the user's persisted `IsActive` value to false, then make the next protected request and verify rejection plus cookie invalidation. The public renewal must not delay the required status lookup or permit protected access.
- An inactive user's cookie is expired on the next protected request, including when a second app instance sharing the database receives that request.
- A failed/unavailable `IsActive` database lookup never allows access; a missing user also fails closed.
- POST requests requiring antiforgery are rejected when the token is missing/invalid.
- Authentication runs before authorization; endpoint tests should demonstrate expected challenge/forbid behavior.

### Database and migration tests

- Verify the initial migration contains Identity schema and only the approved custom user property `IsActive`; no `MustChangePassword` or other custom user property is included.
- Verify the model can connect to an explicitly configured isolated test SQL Server and migrate only in that test environment.
- Verify missing connection configuration causes an explicit startup/configuration failure rather than a silent fallback.

Do not select an unapproved test database or run tests against production/development business data. A disposable/isolated SQL Server configuration is a prerequisite for database-backed integration verification, including direct active-state checks and cross-instance visibility. Cookie ticket timing should use a controllable test clock; do not claim exact inactivity behavior from option-value assertions alone. No test provider package should be added without approval and a demonstrated need.

## 15. Small-Step Implementation Sequence

1. **Confirm phase boundary and blockers.** Confirm foundation-only scope, reconcile this plan with the current specification, and identify an isolated SQL Server plus secure connection configuration. Do not select or change current public routes.
2. **Confirm existing account-state model.** Keep the existing `ApplicationUser.IsActive` as the sole custom user property; do not add `MustChangePassword` or any other custom Identity user property. AUTH-002 creates the bootstrap Admin active. Do not define an employee initial-active default here; that state is unspecified and employee creation is deferred.
3. **Reconcile existing Identity persistence.** Keep the existing `ApplicationUser` and `ApplicationDbContext`; modify neither unless review finds a concrete schema/model gap. Confirm the model contains only the approved user state.
4. **Extend existing Infrastructure DI registration.** Modify `DependencyInjection.cs` to preserve SQL Server context, stores, and global password rules while adding approved lockout options and the Identity sign-in/security-stamp services required by the cookie pipeline.
5. **Add the active-user cookie event.** Create the scoped Web cookie event to explicitly invoke Identity Security Stamp validation before the uncached protected-request check; preserve the 30-minute validation reference independently from ticket renewals, fail closed, and expire inactive/unverifiable cookies.
6. **Configure MVC antiforgery.** Preserve/add global auto-validation for state-changing MVC operations.
7. **Update Web composition.** Modify `Program.cs` to configure the application cookie and custom event, preserve existing Infrastructure/authentication/authorization/antiforgery registrations and `UseAuthentication` before `UseAuthorization` after routing, while preserving public routes, exception/HSTS, HTTPS and static assets.
8. **Set and verify inactivity semantics.** Configure one-hour ticket lifetime and sliding expiration; verify a test-only sign-in explicitly uses `IsPersistent = false` and ticket renewal occurs on authenticated activity. Future Login must issue non-persistent tickets. Treat `SameSite=Lax` only as a technical recommendation pending flow review.
9. **Create and review initial migration.** Generate only after technical approval; review all tables/columns and ensure no database has been updated yet.
10. **Extend integration tests.** Test global password and lockout options, existing Identity model/registration, Admin policy, real-cookie renewal/expiry, database-backed active-state check and fail-closed behavior, cookie deletion, antiforgery, and cross-instance visibility. Do not include Seed or login/account-management implementation tests in Phase 1.
11. **Build and verify.** Build affected projects and run targeted tests; use only an explicitly configured isolated test database and controlled time for cookie tests.
12. **Plan later requirements separately.** AUTH-002 owns explicit Seed and the initial Admin password exception. Later approved phases own Login/Logout, employee account workflows, and audit requirements/retention. Phase 1 verification does not imply completion of AUTH-001.

## 16. Build and Verification Steps

After implementation approval (not during this planning task):

1. Build Infrastructure and Web, then the full solution.
2. Run focused unit and integration test projects.
3. Verify the migration is generated and review its diff; do not apply it until target database and approval are explicit.
4. Verify local startup fails clearly if no database connection is configured; do not provide a fake or fallback production-shaped success.
5. Verify no secrets or connection strings were added to tracked configuration.
6. Verify only the intended files and migration are changed.
7. Verify Identity, antiforgery, Admin authorization, secure cookie settings, exact global password policy, 5-attempt/15-minute lockout, 1-hour sliding inactivity timeout, non-persistent cookies, and uncached per-protected-request `IsActive` validation. Verify that no first-login password-change gate or additional custom user property is introduced.
8. Document any database/test environment limitations; do not claim unexecuted tests passed.

## 17. Risks, Assumptions, and Unresolved Decisions

### Risks

- **Tracked configuration contains only a local development SQL Server connection string.** Startup and migration verification need a secure, explicit isolated test/deployment target; never treat the checked-in development target as production.
- **No authored Identity migration exists.** The initial migration establishes Identity schema and needs careful review before application; the Identity DbContext and model are already present.
- **Database integration test target is not configured.** Integration coverage for persistence/session invalidation requires an isolated SQL Server target; the current integration factory uses an unreachable connection and does not open a database.
- **Per-request account-state checks add load.** The confirmed immediate-invalidation policy requires an uncached database read for every authenticated protected request; also renewing the cookie ticket on activity adds response-cookie traffic. Test availability/fail-closed behavior and measure the operational cost without weakening the approved behavior.
- **Cookie renewal can interfere with the stamp-validation clock.** Identity 10.0.15 measures its default 30-minute Security Stamp interval from ticket `IssuedUtc`, while cookie renewal updates that timestamp. The proposed independent stamp reference must be validated during implementation so frequent activity does not indefinitely defer stamp validation; do not change the framework interval or duplicate its validator.
- **Cookie expiration alone is not exact inactivity tracking.** ASP.NET Core's normal sliding renewal threshold does not renew on every activity; the proposed cookie validation event must explicitly request renewal for successful authenticated requests. Verify with a controlled clock, including activity shortly before ticket expiry and a full idle interval. Browser-session cookie attributes alone do not prove server-side inactivity enforcement.
- **Current test authentication bypasses the Identity cookie.** Existing header-authenticated pipeline tests cannot prove ticket renewal, cookie deletion, Security Stamp validation, or Identity cookie event behavior. Add real-cookie integration coverage; database-dependent tests require an isolated SQL Server and should include two hosts sharing it. Cross-instance cookie tests also need compatible shared ASP.NET Core Data Protection keys/application name so the second host can read the cookie; document/provision this test setup without adding a package.
- **No Login/Logout endpoints exist.** Phase 1 can verify cookie behavior using test-only sign-in support, but does not complete Login/Logout or the separately planned Seed workflow.
- **Employee initial activation is unspecified.** The bootstrap Admin must be active under AUTH-002; AUTH-001 does not define employee initial `IsActive` state. Do not infer it from the `bool` default; resolve it before employee creation is implemented.

### Assumptions limited to implementation planning

- Existing Identity/EF packages are sufficient; no package changes are planned.
- Infrastructure is the appropriate home for Identity persistence and the custom Identity user.
- Web remains the composition root and current project references are retained.
- No database entity, migration, provisioning credential, or business role beyond the approved Admin role is introduced by this plan.

### Technical decisions / prerequisites before implementation

1. Confirm the SQL Server target for local development and isolated integration tests, and supply deployment connection values securely. The current `ConnectionStrings:DefaultConnection` key is used by Web; tracked local development settings must not be used as production or Seed targets.
2. Use the explicit `AdminOnly` policy on protected routes; do not introduce a global fallback policy or change current public routes without approval.
3. Review the cookie `SameSite` value against actual cross-site flow needs and antiforgery tests while preserving secure, HttpOnly, non-persistent cookies and the one-hour inactivity behavior.
4. AUTH-002 must agree the exact Seed invocation/configuration and external secret-provider contract for Username `Admin` and Password `Admin` without source defaults or logging. Verify against ASP.NET Core Identity 10.0.15 that the `IPasswordHasher<ApplicationUser>` plus `UserManager.CreateAsync(user)` path bypasses only the global password validator for the one bootstrap account; test that required user validation, persistence, and successful Admin role creation/assignment are still enforced. Do not alter global password options/validators or duplicate Seed implementation in AUTH-001.
5. ASP.NET Core Identity 10.0.15 source confirms that `AddSignInManager()` registers `ISecurityStampValidator` and its options post-configuration, that the default stamp interval is 30 minutes, and that the framework validator uses `Properties.IssuedUtc`. Cookie source confirms that `ShouldRenew` advances ticket `IssuedUtc`. During implementation, verify the proposed separate stamp-reference property/timestamp and temporary `IssuedUtc` substitution preserve the 30-minute cadence, default principal refresh/rejection, and cookie renewal without changing or reimplementing the framework validator. This clock-composition detail remains a technical risk until covered by controlled-clock integration tests.
6. Review the exact cookie-event implementation and endpoint metadata handling for the uncached protected-request `IsActive` check, fail-closed response, cookie deletion, and ticket renewal. The behavior and cross-instance requirement are fixed. Future Login must issue tickets with `IsPersistent = false`; Phase 1 only tests this through a test sign-in mechanism.
7. The initial employee `IsActive` value is not stated in AUTH-001. Keep employee account creation out of Phase 1; obtain a Product Owner clarification/update the appropriate specification before implementing that workflow rather than adding a default in code or this plan.
8. Audit storage/retrieval, retention enforcement, UTC timestamp representation, and result value format remain technical details for a later phase. The specification includes 90-day retention, but no cleanup job is selected here.

No Product Owner decision remains open for lockout, inactivity, Remember Me, Login identifier, first-Admin password change, or immediate session invalidation. However, the approved AUTH-001 specification does not define the initial `IsActive` state for newly created employee accounts; this is a specification gap for the later employee-account workflow, not a Phase 1 decision. The remaining items above are technical choices or environment prerequisites; if any proposed technical choice would change approved behavior, return it for approval before implementation.

## 18. Approval Gate

Do not begin implementation, package changes, migration generation, or database work until this plan is reviewed and approved. After approval, implement only Phase 1 and verify it before planning/starting later authentication workflows.
