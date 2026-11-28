# AUTH-001 Phase 1 Implementation Plan: Identity Foundation

**Status:** Proposed — pending review and approval  
**Scope:** Planning only; no implementation, migration, package, or database changes are part of this document.

## 1. Objective

Establish the persistence and web-host foundation for AUTH-001 using the existing ASP.NET Core MVC, EF Core, SQL Server, and simplified Clean Architecture solution.

Phase 1 is limited to Identity infrastructure, dependency injection, configuration, middleware, and schema readiness. It does not implement the complete login/account-management user experience. It must not introduce public registration, an Employee role, employee authentication, or a business/security policy not approved by the Product Owner.

### Decision status and source alignment

This plan distinguishes:
- **Confirmed requirement** — explicitly approved by the Product Owner.
- **Technical recommendation** — an implementation option, not a new business rule.
- **Pending decision** — must not be configured as a fixed policy until approved.

### Confirmed requirements used by this plan

- Only the `Admin` role is defined initially.
- The Admin creates employee accounts and sets their initial passwords.
- Public registration is disabled.
- The first Admin is provisioned through Seed.
- Passwords require at least 12 characters, an uppercase letter, a lowercase letter, and a digit; special characters are not required.

The current `authentication.spec.md` additionally marks a 5-attempt/15-minute lockout, 30-minute inactivity timeout, Remember Me disabled, employees not required to change an initial password, mandatory first-Admin password change, and 90-day audit retention as approved. The latest plan-review instructions explicitly identify lockout, inactivity, Remember Me, and employee first-login password change as pending. The first-Admin forced-change requirement is not reaffirmed in the latest confirmed list. This plan treats the latest clarifications as authoritative for planning and flags these contradictions for reconciliation before implementation. This plan does not modify the specification.

## 2. Scope and Boundaries

### In scope for Phase 1

- Configure ASP.NET Core Identity with SQL Server persistence.
- Define only the Identity user state required by confirmed account lifecycle requirements.
- Support only the `Admin` role and configure an explicit Admin-only authorization policy; do not install a global fallback policy or change existing public routes in this phase.
- Configure the confirmed exact password policy and the approved baseline cookie/HTTPS/antiforgery requirements.
- Leave lockout thresholds/duration, inactivity timeout, and Remember Me behavior unconfigured as fixed policy until approved.
- Register authentication and authorization middleware in the required order.
- Prepare EF Core migration tooling and the initial Identity schema plan, without creating or applying migrations in this planning task.
- Add focused unit/integration verification for the foundation.

### Out of scope for Phase 1

- Login, logout, account management, password reset/change, access-denied, or employee-account MVC screens and actions.
- Public registration or employee authentication.
- Initial Admin provisioning execution or credential entry. The confirmed approach is Seed; define its exact invocation and integrate it after the Identity persistence foundation is reviewed. The seed must not duplicate an Admin or reset an existing password.
- Audit-event behavior, audit persistence, and retention enforcement. The approved specification includes audit events and 90-day retention, but these are not part of this Identity foundation phase. No cleanup job or retention mechanism is selected here.
- Applying database changes to any database.
- Introducing packages unless implementation discovers a concrete missing dependency.

Phase 1 may register the Identity and Admin authorization services before login endpoints exist. The hosting experience must remain understandable while those endpoints are deferred; the route policy decision is listed below.

## 3. Existing Architecture and Findings

### Solution and project boundaries

The solution contains:

- `ClothingStoreERP.Domain` — .NET 10 class library; currently has domain folders but no authentication or persistence code.
- `ClothingStoreERP.Application` — .NET 10 class library; references Domain and has application-oriented folders, but no authentication use cases or registrations were found.
- `ClothingStoreERP.Infrastructure` — .NET 10 class library; references Application and Domain. Empty `Identity` and `Persistence` directories are present, including empty `Persistence/Configurations` and `Persistence/Migrations` folders.
- `ClothingStoreERP.Web` — ASP.NET Core MVC .NET 10 project; references Application and Infrastructure.
- `ClothingStoreERP.UnitTests` — xUnit project referencing Domain and Application.
- `ClothingStoreERP.IntegrationTests` — xUnit project referencing Web and using `Microsoft.AspNetCore.Mvc.Testing`.

There are no authored test source files in either test project at the time of inspection.

### Dependencies and packages

Infrastructure already references:

- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15
- `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15
- `Microsoft.EntityFrameworkCore.Design` 10.0.15 (private assets)

The Web project references Infrastructure, so its ASP.NET Core host can consume Identity/EF services transitively. No new package is planned. The integration test project already has `Microsoft.AspNetCore.Mvc.Testing` 10.0.15.

### Persistence and configuration

- No authored `DbContext`, EF model configuration, or EF migration currently exists.
- `appsettings.json` and `appsettings.Development.json` contain logging and host settings only; neither has a database connection string.
- No database initialization or migration call exists.
- Do not commit credentials or add a real connection string to configuration files. Resolve database configuration through the normal configuration provider chain, with deployment/local values supplied outside source-controlled files.

### Web host and MVC conventions

`Program.cs` currently registers MVC, configures production exception handling/HSTS, then uses HTTPS redirection, routing, and authorization. It does not configure Identity/authentication and does not call `UseAuthentication`. The conventional MVC route is `{controller=Home}/{action=Index}/{id?}` with static assets.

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

Create `ApplicationUser : IdentityUser` in Infrastructure's `Identity` area with exactly one custom property for Phase 1:

- **`IsActive` — confirmed:** employee accounts can be deactivated/reactivated; deactivated accounts cannot authenticate. Persisting this status is justified by that approved requirement. Deactivation must also immediately invalidate existing sessions; `IsActive` alone does not revoke already-issued cookies.

Do not add `MustChangePassword` or any other custom Identity user property. The current specification states a mandatory forced password change for the first Admin, but the latest confirmed-decision list does not reaffirm it. Its approval must be reconciled before implementation. If it remains approved, plan server-side enforcement without adding another `ApplicationUser` property; the separate persistence/enforcement mechanism is not selected in Phase 1.

Do not add employee role, permission, branch, profile, or unrelated business fields.

### Roles

Use the standard `IdentityRole` type and the single role name `Admin`. Do not define an Employee role or seed roles automatically on every Web startup. **Confirmed:** the first Admin is provisioned through Seed. The seed must avoid duplicate Admin creation and must not overwrite an existing Admin password. The exact invocation and whether role setup is part of that seed remain technical design details.

### Identity DbContext

Create `ApplicationDbContext` in Infrastructure, deriving from an Identity EF context for `ApplicationUser` and `IdentityRole` (for example, `IdentityDbContext<ApplicationUser, IdentityRole, string>`). It should:

- Include the standard ASP.NET Core Identity entities/tables.
- Apply any user/Identity mapping explicitly required by the schema.
- Be the single initial context for Identity persistence; future module entities may be added without moving Identity into Domain.
- Avoid introducing an audit entity or unrelated business tables in this foundation phase.

A design-time context factory may be added if `dotnet ef` cannot create the context from the Web startup without requiring runtime services. It must read configuration through standard providers and must not embed connection data.

## 6. Exact File Plan

The paths below are proposed. Existing files are marked **modify**; no project-reference or package changes are planned.

| File | Action | Responsibility |
|---|---|---|
| `src/ClothingStoreERP.Infrastructure/Identity/ApplicationUser.cs` | Create | Identity user with exactly one custom Phase 1 property, `IsActive`, for the confirmed deactivation/reactivation requirement. Do not add `MustChangePassword` or any other custom user property. |
| `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs` | Create | `IdentityDbContext` for `ApplicationUser` and `IdentityRole`; future home for module persistence sets. |
| `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` (or equivalently named Infrastructure service-registration extension) | Create | Register SQL Server context, Identity stores/options and infrastructure services through one DI entry point. Select one name consistent with team naming conventions. |
| `src/ClothingStoreERP.Web/Program.cs` | Modify | Invoke Infrastructure registration; register MVC antiforgery and authorization configuration; insert authentication middleware before authorization. Preserve current HTTPS, exception, static asset, and route behavior except where explicitly approved. |
| `src/ClothingStoreERP.Web/appsettings.json` | No change expected | Do not put secrets or environment-specific database credentials in source-controlled configuration. A non-secret documented connection-string key may be added only if needed and approved; it is not required for this plan. |
| `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/*` | Future generated files; not created in this task | Initial Identity migration and model snapshot, after Phase 1 implementation approval. |
| `tests/ClothingStoreERP.IntegrationTests/Authentication/*` | Create in implementation | Test Identity registration/configuration and Web pipeline behavior. The test project reference/package should remain unchanged unless implementation proves otherwise. |
| `tests/ClothingStoreERP.UnitTests/*` | No change expected for pure infrastructure wiring | No current application/domain logic warrants a unit test solely to exercise framework registration. |

No Login/EmployeeAccount controller, view, or ViewModel is proposed for Phase 1. These belong to subsequent behavior phases.

## 7. Required Dependency Injection Configuration

Infrastructure should expose one registration method accepting the service collection and the required configuration/connection value. The Web composition root should call it once. Keep the Infrastructure project responsible for constructing infrastructure services; keep environment/configuration selection in Web.

Registration should cover:

1. SQL Server `ApplicationDbContext`, using the application's configured connection value.
2. ASP.NET Core Identity with `ApplicationUser`, `IdentityRole`, and EF stores backed by `ApplicationDbContext`.
3. Default Identity token providers only if required for the planned Identity operations; avoid adding unused token workflows or external packages.
4. The confirmed password requirements exactly; leave lockout values pending until approved.
5. Cookie settings and the default authentication/authorization schemes through supported Identity configuration; do not set an inactivity duration or persistence behavior until approved.
6. An explicit `Admin` authorization policy requiring authenticated identity and the `Admin` role. Do not apply a global fallback policy or alter current public routes.
7. MVC antiforgery validation at the Web layer.

Do not place connection-string literals, Admin credentials, or provisioning credentials in DI registration code. Do not let Web depend on concrete EF entities beyond composition and controllers planned in later phases.

## 8. Authentication and Cookie Configuration

### Confirmed password requirements

Configure ASP.NET Core Identity to enforce exactly:

- Minimum length: 12 characters.
- At least one uppercase letter.
- At least one lowercase letter.
- At least one digit.
- Special characters are optional; they must not be required.
- No additional password complexity or unique-character rule may be introduced.

### Pending login/session policies

- **Lockout:** 5 attempts and 15 minutes are not approved for this plan. Both the threshold and duration are pending; do not configure assumed values. The specification currently states these values, so reconcile it before implementation.
- **Inactivity timeout:** no duration is confirmed by the latest decisions. Do not configure a 30-minute timeout or design tests around that duration until approved. The specification currently states 30 minutes from last activity; reconcile it before implementation.
- **Remember Me/persistence:** policy is pending. Do not assume Remember Me is disabled or enabled, or decide whether to expose a Remember Me control or issue persistent cookies, until the decision is clarified.
- **Employee first-login password change:** pending. Do not require or implement this behavior until approved. The specification currently says employees are not required to change their initial password; reconcile it before implementation.

### Cookie security and SameSite

Configure cookie authentication with `HttpOnly` and secure transmission in production, as required. `SameSite` is a technical configuration choice, not a business rule. **Recommendation:** use the framework's `Lax` behavior for this first-party MVC application, which generally permits top-level navigations while restricting cross-site cookie sending for unsafe requests. Confirm actual form/navigation needs and test antiforgery behavior before settling the value. Do not use `SameSite=None` unless a documented cross-site requirement exists, because it requires Secure cookies and broadens cross-site cookie sending.

Do not set a cookie inactivity duration until the Product Owner approves it. Cookie lifetime/sliding behavior and whether persistence is allowed depend on that decision.

### Deactivation and immediate session invalidation

**Confirmed requirement:** deactivation must immediately invalidate every existing authentication session, not merely prevent future logins. `ApplicationUser.IsActive` records account state; it does not, by itself, revoke an already-issued cookie. The following are technical options for later implementation. No option is selected in this plan.

| Option | Security guarantee and limitations | Database/performance implications |
|---|---|---|
| Per-request active-status validation | On every authenticated request, load the current user status and reject/sign out if `IsActive` is false. Once the deactivation transaction commits, the next request is denied, including requests handled by another app instance sharing the same database. It directly enforces the active-state requirement. It does not retroactively stop a request already in progress when deactivation occurs. | Requires a user-state lookup on each authenticated request (unless cached). Cache introduces a stale-status window and therefore weakens strict immediacy; do not cache without an approved bound/invalidation design. Adds database load and latency proportional to authenticated request volume. |
| Security-stamp-based validation | Deactivation updates the Identity security stamp. Existing cookies are rejected when their stamp is next validated. With the default periodic validation interval, rejection can be delayed and therefore does not guarantee immediate invalidation. Configuring validation on every request can make the next request reject the cookie after the stamp update, provided every app instance reads the current stamp. The stamp revokes all sessions associated with the user, not only one browser session. | The default interval reduces database reads but permits a revocation delay. Per-request validation typically requires a user/stamp lookup on each authenticated request, with similar database load to active-status checking. Requires a successful stamp update during deactivation and consistent shared Identity storage across instances. |
| Server-side ticket/session store or revocation record | Each cookie refers to a server-side session or revocation state checked on requests. Removing/revoking all target-user sessions can deny the next request after the revocation is committed. A central shared store supports multiple app instances. A client-side cookie alone cannot provide this guarantee. | Adds a session/revocation table or distributed store, writes on sign-in/deactivation, and a store lookup per request unless cached. Caching or asynchronous invalidation can weaken immediacy. More implementation and operational complexity than Identity's built-in stamp/user state. |

Before implementation, select an option only after verifying the required immediacy across app instances, request behavior under concurrent deactivation, and the acceptable request-time database cost. Do not claim that a periodic stamp check or cached status provides immediate invalidation.

### First Admin password change

The current specification contains a mandatory forced password change before the first Admin accesses other protected pages, but the latest list of confirmed decisions does not reaffirm it. Keep this requirement's approval status pending reconciliation. Phase 1 must not add `MustChangePassword` or any other custom `ApplicationUser` property. If the forced-change requirement remains approved, design a server-enforced mechanism separately without extending `ApplicationUser`; no such mechanism is selected here.

## 9. Authorization Policy

Register an explicit `AdminOnly` policy requiring authentication and the `Admin` role. When feature controllers are implemented, apply the policy server-side, not only in the UI. Ensure an authenticated user without the Admin role is denied rather than treated as an anonymous visitor.

Use the explicit `AdminOnly` policy on the protected controllers/actions when those endpoints are implemented. Do not introduce a global fallback policy or change the current Home/Privacy public routes without explicit approval. The route inventory and any broader policy remain pending technical/product review.

Employee accounts must not receive Admin membership. Since employee authentication is prohibited in the current phase, merely creating their Identity records must never create a valid application session.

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
- The current `appsettings*.json` files do not define a connection string. A connection-string key name and the target development/test database must be chosen before running migrations or database integration tests.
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
- Remember Me and cookie persistence behavior are pending; do not assume either policy.
- Enforce CSRF protection on state-changing MVC operations.
- Do not define inactivity behavior or duration until approved.
- Deactivation must invalidate existing sessions, not only block later credential logins.
- The current specification states a mandatory first-Admin password change before other protected pages, but approval status must be reconciled with the latest Product Owner decision before adding state or a route guard.
- No Employee role, employee sign-in, or extra password complexity policy may be introduced.
- The full specification lists audit events and 90-day retention. They are outside this Identity foundation phase; no retention cleanup job or audit implementation is selected here.

## 14. Testing Strategy

No test source files currently exist. Keep the current xUnit projects and use the integration project's existing `WebApplicationFactory` dependency.

### Configuration and model tests

- Verify Identity services resolve using the registered EF Identity store and `ApplicationDbContext`.
- Verify exact password options: length 12, uppercase/lowercase/digit required, non-alphanumeric optional, and no extra unique-character rule.
- Do not assert lockout thresholds or duration until approved; after approval, verify configured values exactly.
- Verify HttpOnly and production Secure cookie settings. Verify Remember Me/persistence and inactivity behavior only after those policies are approved.
- Verify the `AdminOnly` policy requires authentication and the Admin role.
- Verify `ApplicationUser.IsActive` is the only custom Identity user property included in EF model metadata; confirm no other custom user property is present.
- Verify antiforgery filter registration for MVC state-changing requests.

### Web pipeline tests

- Anonymous requests to a protected endpoint follow the configured challenge behavior.
- Authenticated non-Admin requests are denied by Admin policy.
- The Admin identity is authorized.
- POST requests requiring antiforgery are rejected when the token is missing/invalid.
- Authentication runs before authorization; endpoint tests should demonstrate expected challenge/forbid behavior.

### Database and migration tests

- Verify the initial migration contains Identity schema and only the approved custom user property `IsActive`; no `MustChangePassword` or other custom user property is included.
- Verify the model can connect to an explicitly configured isolated test SQL Server and migrate only in that test environment.
- Verify missing connection configuration causes an explicit startup/configuration failure rather than a silent fallback.

Do not select an unapproved test database or run tests against production/development business data. A disposable/isolated SQL Server configuration is a prerequisite for database-backed integration verification. No test provider package should be added without approval and a demonstrated need.

## 15. Small-Step Implementation Sequence

1. **Confirm phase boundary and blockers.** Confirm foundation-only scope, reconcile this plan with the current specification, and identify an isolated SQL Server plus secure connection configuration. Do not select or change current public routes.
2. **Confirm account-state design.** Add only `ApplicationUser.IsActive` for the approved deactivation/reactivation requirement. Do not add `MustChangePassword` or any other custom Identity user property.
3. **Add Identity user and DbContext.** Create the minimal Infrastructure Identity user (if needed) and `ApplicationDbContext` with standard Identity tables and only approved user state.
4. **Add Infrastructure DI registration.** Register SQL Server context, Identity stores/options, and the explicit Admin authorization policy. Configure only approved password rules and approved cookie requirements.
5. **Configure MVC antiforgery.** Add global auto-validation for state-changing MVC operations.
6. **Update Web composition.** Call Infrastructure registration and insert `UseAuthentication` between routing and authorization while preserving existing public routes, exception/HSTS, HTTPS, static assets, and endpoint behavior.
7. **Set cookie security.** Apply HttpOnly and production Secure settings. Treat `SameSite=Lax` only as a technical recommendation pending flow review; leave persistence and inactivity behavior pending approval.
8. **Create and review initial migration.** Generate only after technical approval; review all tables/columns and ensure no database has been updated yet.
9. **Add foundation tests.** Test exact password settings, Identity model/registration, Admin policy, antiforgery, and pipeline. Do not encode pending lockout/session decisions in assertions.
10. **Build and verify.** Build affected projects and run targeted tests; use only an explicitly configured isolated test database.
11. **Plan remaining feature work.** Separately plan Seed execution, login/logout, any approved first-Admin forced password change, employee account workflows, immediate session revocation, and the audit requirements/retention described by the reconciled specification.

## 16. Build and Verification Steps

After implementation approval (not during this planning task):

1. Build Infrastructure and Web, then the full solution.
2. Run focused unit and integration test projects.
3. Verify the migration is generated and review its diff; do not apply it until target database and approval are explicit.
4. Verify local startup fails clearly if no database connection is configured; do not provide a fake or fallback production-shaped success.
5. Verify no secrets or connection strings were added to tracked configuration.
6. Verify only the intended files and migration are changed.
7. Verify Identity, antiforgery, Admin authorization, cookie security, and confirmed password policy. Verify lockout, persistence, inactivity, and first-login password-change behavior only after the relevant decisions are reconciled and approved.
8. Document any database/test environment limitations; do not claim unexecuted tests passed.

## 17. Risks, Assumptions, and Unresolved Decisions

### Risks

- **No connection string or database target exists in tracked configuration.** Startup and migration verification need a secure, explicit development/test SQL Server configuration.
- **No existing DbContext/migrations.** The initial migration establishes Identity schema and needs careful review before application.
- **No test source or database test strategy exists.** Integration coverage requires an isolated SQL Server target; the current integration project has no database provider set up for a disposable database.
- **Immediate revocation is stricter than Identity's default periodic security-stamp validation.** The selected mechanism must be tested against the confirmed immediate-invalidation requirement.
- **Inactivity timeout is unresolved.** Do not set 30 minutes or implement sliding expiration until the Product Owner approves a duration and behavior.
- **No account/authentication endpoints exist.** Identity registration alone does not complete login, provisioning, or first-Admin enforcement.

### Assumptions limited to implementation planning

- Existing Identity/EF packages are sufficient; no package changes are planned.
- Infrastructure is the appropriate home for Identity persistence and the custom Identity user.
- Web remains the composition root and current project references are retained.
- No database entity, migration, provisioning credential, or business role beyond the approved Admin role is introduced by this plan.

### Unresolved technical decisions / blockers before implementation

1. Which SQL Server instance/database is available for local development and isolated integration tests, and how will its connection value be supplied securely?
2. What configuration key should the Web host require for its SQL Server connection?
3. How will Admin authorization be applied to future protected routes? Use explicit `AdminOnly` policies; do not introduce a global fallback or change current public routes without approval.
4. `SameSite` is a technical decision. `Lax` is recommended for the current first-party MVC app, subject to confirming actual cross-site flow needs and antiforgery tests.
5. What exact mechanism will immediately invalidate existing sessions after deactivation?
6. What lockout threshold and duration, inactivity timeout, and Remember Me/persistence behavior should be configured? These values are pending under the latest Product Owner clarification and conflict with values currently present in the spec.
7. Is the mandatory first-Admin password change requirement still approved? The spec says yes, but the latest confirmed-decision list does not include it. If approved, what is the accepted server-side enforcement design?
8. What exact Seed invocation is required for first-Admin provisioning, while preserving idempotence and never overwriting an existing password?
9. Audit storage/retrieval, retention enforcement, UTC timestamp representation, and result value format remain technical details for a later phase. The specification includes 90-day retention, but no cleanup job is selected here.

No Product Owner business decision is requested by this plan; these are technical choices or environment prerequisites. If any proposed technical choice changes approved behavior, return it for approval before implementation.

## 18. Approval Gate

Do not begin implementation, package changes, migration generation, or database work until this plan is reviewed and approved. After approval, implement only Phase 1 and verify it before planning/starting later authentication workflows.
