# AUTH-003 Implementation Plan: Login and Logout UI

**Status:** Approved  
**Scope:** Approved implementation plan. Database-backed integration tests that write Identity fixtures remain gated on explicit Product Owner approval of the exact test database target; no schema change, migration, Seed execution, or bootstrap Admin creation is authorized.

## 1. Objective and planning basis

Plan the Login and Logout UI/workflows defined in the approved AUTH-003 specification, using the existing ASP.NET Core MVC, Identity, simplified Clean Architecture, DI, and xUnit conventions. Deliver Login by Username or Email and Password, explicit Logout, safe redirects, an HTTP 403 Access Denied page, authentication navigation, and the specified accessibility and test coverage.

Source of truth:

- `docs/specs/AUTH-003-Login-Logout/spec.md` — approved behavior and acceptance criteria.
- `docs/specs/LOC-001-Application-Localization/spec.md` — authoritative language selection, resource localization, persistence, and RTL/LTR requirements.
- `docs/specs/AUTH-001-Identity-Foundation/spec.md` and `plan.md` — existing Identity security policies and service boundary.
- `docs/specs/AUTH-002-Initial-Admin-Provisioning/spec.md`, `plan.md`, and `tasks.md` — separate provisioning feature, including the HTTPS query-token exchange and temporary-session `/seed` page; provisioning remains outside AUTH-003.
- Existing solution projects, MVC routes/views, DI, and test harness.

This approved plan does not reopen approved product decisions. Execute implementation sequentially under the approved task breakdown and stop at its explicit approval gates.

## 2. Confirmed requirements and preserved decisions

- The public Login form contains one required Username-or-Email identifier and one required Password. Public registration, password reset/change, Remember Me, account provisioning, and first-login password changes are excluded.
- AUTH-001 explicitly approves that only Admin users can authenticate in the current phase and employee accounts/all non-Admin users cannot authenticate. A valid password alone is insufficient: Admin membership and active-account eligibility must both be established before an authenticated cookie is issued.
- Authentication verifies the supplied Username-or-Email and password through ASP.NET Core Identity. Authentication eligibility separately requires Admin membership; resource authorization independently continues to use the existing server-side `AdminOnly` policy. Do not treat `AdminOnly` alone as enforcement of the Admin-only authentication requirement.
- Use Identity's existing per-account lockout behavior: 5 consecutive incorrect-password attempts and a 15-minute lockout. An incorrect password uses Identity failure tracking. A correct-password non-Admin attempt is an eligibility rejection and must not increment the invalid-password counter.
- Preserve AUTH-001's active-account, lockout, cookie, and session policies. Keep the existing protected-request `ActiveUserCookieEvents` enforcement unchanged; its uncached `IsActive` read and Security Stamp validation do not replace the required sign-in-time active-account eligibility check.
- Issue only the existing non-persistent application cookie; retain its one-hour sliding inactivity expiry, secure/HttpOnly configuration, and other approved cookie behavior.
- Accept only a safe local return path. Use `Home/Index` when there is no safe return path. Authorization remains enforced by the destination's existing server-side policy; a local return URL is never authorization.
- An unauthenticated protected request is challenged to Login. An authenticated but unauthorized request receives a dedicated Access Denied page with HTTP 403, not a Login redirect.
- Logout is POST-only and antiforgery-protected, invalidates the current application session, and redirects to Login.
- Authentication and Logout UI is localized in `ar-EG` and `en-US` under LOC-001. Login, Logout, and Access Denied must conform to WCAG 2.2 Level AA and be responsive in both supported cultures.

## 3. Existing architecture and findings

### Solution boundaries

- `ClothingStoreERP.Domain`: domain library; no authentication responsibility is needed for this UI workflow.
- `ClothingStoreERP.Application`: application layer references Domain and owns the AUTH-003 authentication workflow contract plus the separate AUTH-002 initial setup contract.
- `ClothingStoreERP.Infrastructure`: owns ASP.NET Core Identity, `ApplicationUser`, Identity EF stores, SQL Server configuration, and `AddInfrastructure`.
- `ClothingStoreERP.Web`: MVC composition root with conventional `{controller=Home}/{action=Index}/{id?}` routing, controller/view convention, cookie configuration, `AdminOnly`, global MVC antiforgery validation, and authentication/authorization middleware ordering.
- `ClothingStoreERP.UnitTests`: xUnit project with AUTH-002/003 unit coverage; it references Web, Infrastructure, and other libraries.
- `ClothingStoreERP.IntegrationTests`: xUnit and `Microsoft.AspNetCore.Mvc.Testing`; existing `IdentityFoundationTests.cs` provides `WebApplicationFactory` and a SQL Server test guard. Existing Identity foundation integration tests cover cookie, antiforgery, middleware, and Admin authorization behavior.

### Relevant existing behavior

- AUTH-001 `spec.md` explicitly states: only Admin users can authenticate in the current phase; employee accounts cannot authenticate; valid Admin credentials authenticate; and authenticated users without Admin are explicitly rejected. This is the approved authentication eligibility policy.
- Web `Program.cs` registers the named `AdminOnly` policy, which requires an authenticated principal and the Admin role. It does not globally apply the policy to every endpoint. The current solution has no Login endpoint or credential sign-in implementation, so AUTH-003 must enforce Admin membership before issuing a cookie; merely registering/applying `AdminOnly` to protected resources does not enforce who may authenticate.
- Infrastructure's `AddInfrastructure` configures Identity stores, password options, and lockout, and registers the sign-in manager. These registrations and option values are complete dependencies and are not changed by this feature.
- Web's `Program.cs` configures the existing application cookie, `AdminOnly`, global MVC antiforgery validation, middleware, and conventional route. The cookie has one-hour sliding expiration, HttpOnly/Secure settings, and `ActiveUserCookieEvents`.
- `ActiveUserCookieEvents` composes Identity Security Stamp validation and performs the established uncached `IsActive` check only on authenticated protected requests. It does not add a sign-in-time active check. Reuse it as-is; do not duplicate the protected-request check.
- Authentication and resource authorization are separate but cumulative: only active Admin users may receive an authenticated session, and `AdminOnly` independently protects restricted resources. The current login implementation is absent, so this feature must implement both approved layers without changing AUTH-001 or AUTH-002.
- `Views/Shared/_Layout.cshtml` is the shared authentication navigation/layout. It must use LOC-001 resources and RTL/LTR layout behavior. Existing Bootstrap assets are available; no UI package or Bootstrap upgrade is planned.
- There is no Login/Logout controller, view model, authentication view, or Access Denied page yet.
- The integration test project has an explicit `SqlServerFact` guard that accepts only the approved isolated local test database identity. Database-backed test runs must retain that guard and the project's existing explicit database approval process.

## 4. Proposed architecture and responsibilities

### Application layer

Add a small authentication workflow contract in `ClothingStoreERP.Application` for sign-in and sign-out, plus a minimal result type that distinguishes success from a generic authentication failure. It accepts a credential identifier and password; it does not accept a role, return URL, or Remember Me flag. This keeps workflow policy out of MVC controllers without introducing ASP.NET Identity types into Application.

This contract is a technical boundary to preserve the established Clean Architecture direction, not a new business abstraction for unrelated modules. Do not add Domain entities, repositories, generic authentication frameworks, or a new project.

### Infrastructure layer

Implement the application contract with the existing Identity `UserManager<ApplicationUser>` and `SignInManager<ApplicationUser>` and register it in the existing Infrastructure DI extension. Resolve the identifier as Username first, then use a normalized Email fallback only when it matches exactly one account. Infrastructure does not configure `RequireUniqueEmail`, so Identity's default permits duplicate addresses; reject an ambiguous email generically rather than selecting an arbitrary account. Do not change Identity stores, validators, options, lockout settings, schema, or migration.

The Identity adapter must enforce AUTH-001's Admin-only authentication eligibility before a cookie can be issued. Use this sequence:

1. Resolve the identifier by Username first. If no username matches, normalize it as an Email and query for at most two matches; use Email fallback only for exactly one match. No match or multiple matches returns the generic unsuccessful result; never expose account existence or ambiguity.
2. Call `SignInManager<ApplicationUser>.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)` to verify credentials and use Identity's existing failure/lockout tracking without issuing an application authentication cookie. Do not call `PasswordSignInAsync` or another API that signs in at this stage. Map every non-success result to the same generic UI failure. An incorrect password uses Identity's configured failure counter; a correct password succeeds at the password-check step without incrementing that counter.
3. After password verification succeeds, check the account's active status and verify Admin role membership using the existing `UserManager<ApplicationUser>.IsInRoleAsync(user, "Admin")` (or an equivalent existing Identity role check). If either eligibility check fails, return the generic unsuccessful result and do not call any sign-in/cookie-issuing API. A correct-password non-Admin account is rejected as ineligible, not as having an incorrect password.
4. Only after valid credentials, active status, and Admin membership have all been confirmed, call `SignInManager<ApplicationUser>.SignInAsync` with `AuthenticationProperties.IsPersistent = false`. This is the first point in the flow allowed to issue the application cookie.
5. Keep `AdminOnly` as the independent server-side authorization policy for protected resources. Do not change password options, lockout values, cookie/Security Stamp/session configuration, or the existing `ActiveUserCookieEvents` protected-request validation. Provide sign-out through the existing Identity application scheme.

Adapter-level tests should verify Username-first lookup, unique normalized Email fallback and ambiguous-email rejection, active-account gating, role-membership gating before sign-in, generic unsuccessful-result mapping, non-persistent sign-in properties, and that non-Admin rejection does not invoke a cookie-issuing sign-in operation. Include a no-database test using the actual `SignInManager.CheckPasswordSignInAsync` implementation to verify that password checking itself emits no authentication cookie. Use existing xUnit and focused test doubles; do not add a mocking/test package.
Real Identity integration tests must verify actual password verification, incorrect-password failure tracking and configured lockout, correct-password non-Admin rejection without counter increment or cookie, inactive Admin rejection without cookie, valid Admin cookie issuance, and end-to-end resource authorization. Existing AUTH-001 option/cookie/active-request tests should be reused rather than copied.

If implementing this sequence would require changing existing Identity policy/configuration or cannot prevent cookie issuance before all eligibility checks succeed, stop and request a technical/security review; do not weaken policy or add an alternate authentication mechanism.

### Web layer

Add a focused `AccountController` and dedicated Login view model/views under the existing MVC conventions. The controller handles HTTP/model binding, validation display, and redirect destination selection; it delegates sign-in/sign-out to the Application workflow. It does not perform Identity credential verification or role checks.

Use the conventional routes `/Account/Login`, `/Account/Logout`, and `/Account/AccessDenied` unless route inspection during implementation shows a direct conflict; do not introduce Areas or a second MVC routing system. Login and Access Denied are anonymous endpoints. Logout is an authenticated POST and is covered by the existing global antiforgery filter.

Wire authentication challenges to Login as required, preserving cookie and middleware behavior. For authorization failures, render the dedicated Access Denied page with final HTTP 403 and no redirect to Login. Use the smallest MVC/status-code mechanism compatible with the existing pipeline; acceptance is based on the actual HTTP result and page, not a particular implementation technique.

Update the shared layout to display Login only to anonymous users and a POST Logout action only to authenticated users. Do not add registration, password reset, or provisioning navigation.

### Domain and persistence

No Domain, database model, Identity schema, migration, or persistence changes are required or planned. If implementation reveals a requirement for a database or migration change, stop at the approval gate in Section 9; do not create or apply a migration as a convenience.

## 5. Workflow and security design

1. An unauthenticated visitor opens Login. A challenge from a protected endpoint may include a return path; preserve it only as a local destination.
2. The Login POST validates required fields server-side. The Application workflow delegates to the Identity adapter. The adapter resolves Username first then Email fallback, invokes `CheckPasswordSignInAsync` with lockout enabled to verify the password without issuing a cookie, then checks active status and Admin membership. Only when all checks pass does it call `SignInAsync` with a non-persistent ticket.
3. Invalid credentials, inactive/locked accounts, non-Admin accounts, and other non-success sign-in results render the same generic, resource-localized feedback in the active `ar-EG` or `en-US` culture. Never include identifier existence, password correctness, lockout, active status, or role membership in the message. Do not log the password or retain/re-render it. A correct-password non-Admin rejection must not increment the invalid-password counter.
4. On success, redirect to a safe local return path when supplied; otherwise redirect to `Home/Index`. The target endpoint enforces its own authorization policy. Never emit an external/protocol-relative redirect or treat a local URL as authorization.
5. Protected functionality continues to use `AdminOnly`. An authenticated principal without required authorization receives the dedicated Access Denied UI with HTTP 403. Ensure the actual forbidden response is not converted into a Login challenge/loop.
6. Logout is an antiforgery-validated POST. The workflow signs out of the existing Identity application scheme, then the controller redirects to Login. A GET request must not change authentication state.
7. On later protected requests, the existing cookie event continues to perform current uncached `IsActive` validation and the approved Identity stamp/session checks.

## 6. Proposed files and ownership

| File | Proposed action | Responsibility |
|---|---|---|
| `src/ClothingStoreERP.Application/Authentication/IAuthenticationWorkflow.cs` | Create | Small sign-in/sign-out application contract and generic result type; no Identity dependency. |
| `src/ClothingStoreERP.Infrastructure/Identity/IdentityAuthenticationWorkflow.cs` | Create | Username/Email resolution, cookie-free Identity password/lockout check, active/Admin authentication eligibility before non-persistent cookie issuance, and Identity sign-out. Resource authorization remains in Web. |
| `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` | Modify narrowly | Register the workflow implementation; leave all existing Identity options, stores, and policies unchanged. |
| `src/ClothingStoreERP.Web/Models/LoginViewModel.cs` | Create | Required identifier/password input model and validation metadata. |
| `src/ClothingStoreERP.Web/Controllers/AccountController.cs` | Create | MVC GET/POST actions for Login, POST Logout, and Access Denied; validation and safe redirects only. |
| `src/ClothingStoreERP.Web/Views/Account/Login.cshtml` | Create | Accessible localized Arabic/English Login form and generic error display using LOC-001 resources and layout direction. |
| `src/ClothingStoreERP.Web/Views/Account/AccessDenied.cshtml` | Create | Localized Arabic/English dedicated Access Denied presentation under LOC-001; response status remains 403. |
| `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` | Modify narrowly | Authentication-dependent Login link / POST Logout form. Preserve existing navigation and responsive layout. |
| `src/ClothingStoreERP.Web/Program.cs` | Modify only if required | Set Login challenge and 403 rendering behavior without changing `AdminOnly`, cookie security/lifetime, antiforgery, middleware ordering, or unrelated routes. |
| `tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj` | Modify only if needed | Add a test-only reference to Web to exercise MVC input-model validation; no production dependency changes. |
| `tests/ClothingStoreERP.UnitTests/Authentication/LoginViewModelTests.cs` | Create | Focused server-side required-field/input-model tests. |
| `tests/ClothingStoreERP.IntegrationTests/Authentication/AuthenticationWorkflowTests.cs` | Create | MVC/Identity/cookie/navigation/authorization/security workflow coverage, using existing test conventions and safe test fixtures. |
| Existing integration test factory/helper files | Modify only if needed | Reuse existing `WebApplicationFactory`, clock, SQL test guard, and shared Data Protection patterns; do not alter AUTH-001 tests' meaning. |

No new package, project, role, database entity, migration, test database provider, or frontend framework is proposed.

## 7. Verification strategy

### Unit tests

Use the existing xUnit unit-test project. Test the Login input model's required identifier and password validation independently, including that validation output does not contain the submitted password. Only add the Web project reference to the test project if required to compile these focused tests. Do not build test-only abstractions that duplicate Identity behavior; cover Identity sign-in in integration tests.

### Integration tests

Use the existing `WebApplicationFactory<Program>` and ASP.NET Core test host conventions. Workflow tests must exercise the real configured Identity application cookie and Identity services; do not rely solely on the existing header-authentication probe, which intentionally bypasses the cookie/Identity login path.

Cover adapter-level Username/Email resolution, active-account gating, generic unsuccessful results, and non-persistent sign-in properties with focused xUnit tests. Cover actual password verification, invalid-password failure tracking, the existing lockout, cookie issuance, and login outcomes using real Identity integration tests. Reuse existing AUTH-001 tests for configured options, protected-request `IsActive`, cookie behavior, `AdminOnly`, and antiforgery foundations rather than duplicating them.

The MVC integration tests must verify Login POST rejects both missing and invalid antiforgery tokens (HTTP 400 under the current global `AutoValidateAntiforgeryTokenAttribute`) and that a valid token/cookie allows the request to proceed through the existing MVC filter to normal model/authentication handling. This is test coverage only; do not add another antiforgery mechanism or change global configuration.

Verify authenticated-but-unauthorized requests return HTTP 403, render the dedicated Access Denied page, are not converted to HTTP 200, and are not redirected to Login with HTTP 302. Verify anonymous protected requests continue through the Login challenge behavior. Separately verify Admin-only authentication eligibility by proving non-Admin credentials cannot receive a cookie, including when correct, and that role rejection does not increment the invalid-password counter.

If real Identity persistence requires SQL Server, run tests only after explicit Product Owner approval of the exact isolated target. The AUTH-003 tests require `AUTH003_APPROVED_TEST_CONNECTION`, which is accepted only for local SQL Server with Integrated Security and a database name ending in `_Test`. Read and verify target identity and applied migration state before any test-owned user/role writes. Tests must create only uniquely named test fixtures, clean them up in `finally`, never invoke AUTH-002 Seed, and never target ordinary development or production data.

### Security and accessibility verification

- Exercise external, protocol-relative, malformed, and local return paths; assert no external `Location` and no authorization bypass.
- Verify generic failures do not vary by account existence, password correctness, active status, lockout, or role membership and that no password appears in rendered HTML, redirect URLs, responses, or logs.
- Verify a correct-password non-Admin account is rejected before cookie issuance and does not increment Identity's invalid-password counter; verify an incorrect password uses Identity failure tracking/lockout.
- Verify POST-only Logout, antiforgery rejection, session invalidation, and no policy/cookie configuration drift.
- Review Login, navigation, and Access Denied in both `ar-EG` and `en-US` against WCAG 2.2 Level AA, including accessible names, labels, validation associations/announcements, keyboard/focus use, contrast, RTL/LTR reflow/responsive behavior, and error semantics. Use LOC-001 and existing tooling; do not add packages without a concrete need and approval.

### Final regression

Build the narrowest affected projects, run focused unit tests, run permitted integration tests against the explicitly approved target, then run the solution build/relevant regression suites if focused verification passes. Review the diff for scope, no secret exposure, Admin eligibility before cookie issuance, role-check separation from password verification, independent `AdminOnly` resource enforcement, and no changes to AUTH-001/AUTH-002 policies or schema.


## 8. Ordered implementation sequence

The matching task breakdown is in `tasks.md`. Execute it sequentially as one continuous implementation run after both planning documents are approved. Do not pause for approval between ordinary tasks. Stop only at an explicit gate or when a test/design result contradicts the approved specification. Each task has prerequisites and acceptance criteria and should be accepted before its dependent task begins.

## 9. Approval gates and stop conditions

1. **Planning approval:** Satisfied. The AUTH-003 specification, implementation plan, and task breakdown are approved before implementation.
2. **Isolated database test approval:** Before any integration-test setup writes test fixtures to SQL Server, explicitly verify and obtain authorization for the exact isolated target. Confirm it is not production or ordinary development data and confirm the existing reviewed Identity migration is already applied. Do not run Seed or create/provision a real initial Admin. If target identity or schema state is unclear, stop without writes.
3. **Schema/migration gate:** AUTH-003 expects no database/schema change. If a migration or database modification appears necessary, stop and request a Product Owner-approved specification change and explicit approval before generating or applying anything. Do not modify or apply AUTH-001/AUTH-002 migrations.
4. **Security/policy gate:** Implement AUTH-001's Admin-only authentication eligibility and existing active-account rule as approved. Do not change password validation, lockout, active-cookie validation, Security Stamp, cookie lifetime/persistence, `AdminOnly`, or other AUTH-001/AUTH-002 policies. If the sequence cannot be implemented without such a change or without preventing premature cookie issuance, stop for technical/security review.
5. **Architecture/tooling gate:** Do not add a package, project, or frontend/a11y testing framework unless an unmet approved requirement demonstrably requires it; stop for approval before adding one.
6. **Other requirements ambiguity:** If the approved specifications cannot be implemented consistently, including HTTP 403 behavior, stop and request clarification instead of inventing policy.

## 10. Definition of done

- Authentication is restricted to active Admin users. The Identity password check, active-account check, and Admin role check all succeed before the only cookie-issuing call; non-Admin users, including employee accounts, never receive an authenticated session.
- A correct-password non-Admin rejection is generic and does not increment Identity's incorrect-password counter; incorrect passwords use existing Identity failure tracking and lockout.
- Every AUTH-003 acceptance criterion is implemented and has relevant test evidence consistent with AUTH-001 and AUTH-002.
- Admin membership is an authentication eligibility requirement; resource authorization remains separate and protected resources continue to use the unchanged `AdminOnly` policy.
- All Login, Logout, Access Denied, redirect, antiforgery, generic error, accessibility, and responsive behaviors match the approved spec.
- Existing AUTH-001/AUTH-002 security behavior remains unchanged; no schema, migration, package, Seed, or actual bootstrap Admin change is made.
- Focused builds/tests and authorized integration checks pass, with any blocked verification accurately reported.
