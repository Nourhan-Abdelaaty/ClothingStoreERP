# Initial Admin Provisioning & Account Security Specification

**Feature ID:** AUTH-002  
**Status:** Approved — AUTH-002 implementation and tests accepted by the Product Owner  
**Module:** Authentication & User Management

## 1. Objective

Define a secure, explicit, repeatable way to provision the application's initial Admin account and establish the account-security requirements needed before Login is implemented. Provisioning must not expose or embed credentials, create duplicate Admin accounts, or reset an existing password. The specification also records the account lifecycle and session protections that Login and later account-management work must enforce.

This document records the approved AUTH-002 behavior. The AUTH-002 implementation and test completion have been accepted; no Seed execution or creation of the actual bootstrap Admin is authorized by that acceptance.

## 2. Scope

### In scope

- A deliberate Seed operation and a dedicated, manually accessed `/seed` web page to create the initial Admin account and ensure the `Admin` role exists and is assigned.
- Secure external authorization and secure input of the initial Admin identity and password.
- Safe execution prerequisites, invocation, idempotency, diagnostics, and failure behavior.
- Account activation/deactivation security requirements, including immediate invalidation of existing sessions after deactivation.
- Password rules, approved lockout and inactivity policy, and non-persistent cookie behavior needed to define Login security.
- Security and integration-test scenarios for provisioning and the related account-security behavior.

### Out of scope

- Login, Logout, or any authentication UI or endpoint.
- Employee account creation, management, or authentication; Admin account management beyond the initial provisioning operation.
- Public registration, an Employee role, or additional roles/permissions.
- Password reset/change workflows, email delivery or verification, two-factor authentication, and external authentication.
- Audit storage/retention design or implementation planning.
- Source code, tests, configuration, packages, migrations, or database changes as part of this specification task.

## 3. Confirmed business decisions

- The system has one branch and uses the existing ASP.NET Core MVC / ASP.NET Core Identity architecture.
- Only the `Admin` role is defined initially. No Employee role is introduced at this stage.
- Public registration is prohibited.
- The first Admin is provisioned through an explicit Seed mechanism.
- Admin creates employee accounts and sets their initial passwords; those workflows are outside this feature.
- Passwords for all accounts other than the explicitly provisioned initial Admin must be at least 12 characters and include at least one uppercase letter, one lowercase letter, and one digit. Special characters are optional. No extra complexity rule is to be introduced.
- Seed loads `ConnectionStrings:DefaultConnection` from the Web project's `appsettings.Development.json` when `ASPNETCORE_ENVIRONMENT=Development`, and from `appsettings.json` when the environment is `Production` (the default when unset). It rejects other environments and never falls back from Production to Development.
- The initial Admin username and password are entered interactively at the console; the password is entered twice without echo. Neither credential is fixed, hardcoded, passed through command-line arguments/URLs, or read from configuration. The bootstrap password may be any non-empty technically valid supplied value, even when it does not meet the global Identity password policy. This exception is limited to initial bootstrap provisioning and must not weaken global Identity options or apply to any other account.
- The initial Admin is not required to change the supplied password after first login and can continue using it. No first-login password-change gate or other access restriction based on password-change status may be introduced.
- `ApplicationUser` has exactly one custom property in the current Identity foundation: `IsActive`. Do not add `MustChangePassword` or any other custom Identity user property.
- A deactivated account must not authenticate, and deactivation must immediately invalidate its existing authentication sessions.

## 4. Dependencies on the completed Identity Foundation

The existing foundation provides:

- Infrastructure `ApplicationUser : IdentityUser`, with only the `IsActive` custom property.
- `ApplicationDbContext` based on `IdentityDbContext<ApplicationUser, IdentityRole, string>` and SQL Server registration.
- ASP.NET Core Identity services and EF stores, including the approved exact password-validation settings.
- An explicit `AdminOnly` authorization policy, authentication/authorization middleware ordering, HTTPS redirection, secure/HttpOnly cookie baseline, and global MVC antiforgery validation.
- Integration tests for Identity service registration, password options, the sole custom user property, Admin-only authorization, cookie baseline, antiforgery, and the Web pipeline.

No Login or provisioning implementation currently exists. The foundation plan describes database migrations as controlled and explicit; the Seed operation must run only after the Identity schema exists. Existing test coverage does not yet test database-backed provisioning or session revocation. No Seed behavior or database changes are part of AUTH-001's completed foundation.

## 5. Proposed workflows

### 5.1 Initial provisioning

1. An authorized operator sets `ASPNETCORE_ENVIRONMENT` to `Development` or `Production` and ensures the selected Web appsettings file contains the intended `ConnectionStrings:DefaultConnection`. If unset, Seed selects `Production`. The configured file must be protected on deployed servers; credentials and sensitive connection strings must not be committed.
2. Seed locates the Web configuration directory relative to its executable, displays only the parsed SQL Server and database names, and requires explicit target confirmation. The Identity schema must already have been applied through the approved database deployment process.
3. The operator enters the Admin username and enters the password twice through masked console prompts, then confirms the provisioning operation. Passwords are never accepted through arguments, URLs, or configuration.
4. The operator invokes the standalone Seed command intentionally. Normal Web startup must not automatically provision an Admin or apply migrations.
5. Seed checks persisted Identity state. If an Admin account already exists, it makes no account/password changes and reports a safe no-op. It must not reset or replace credentials on rerun.
6. If initial provisioning is still required, Seed ensures the `Admin` role exists, creates the initial account as active, and assigns that account to `Admin`.
7. Seed reports safe success/failure outcomes without printing passwords, secrets, or the full connection string. Cancellation at either confirmation or mismatched passwords makes no provisioning call.

Development selects only `appsettings.Development.json`; Production selects only `appsettings.json` and never falls back to Development. Both files are located in the Web project's configuration directory and use `ConnectionStrings:DefaultConnection`. Configuration and persistence failures fail closed.

### 5.2 Authentication and account-status enforcement (for the later Login implementation)

- Login accepts either Username or Email in one identifier input; both are not required. The initial Admin uses the externally configured username; no email address is prescribed for that account.
- Login must accept only an active account with valid credentials and the `Admin` role under the current phase's authorization policy. An inactive account must be denied even if its password is correct.
- Lock an account after 5 consecutive failed login attempts tracked per account for 15 minutes.
- Expire authenticated sessions after 1 hour of inactivity using sliding expiration renewed by authenticated activity. Remember Me is not supported in the initial version and authentication cookies must not be persistent.
- Every authenticated request to a protected resource must read the user's current `IsActive` value directly from the shared database without caching. If inactive, reject the request and invalidate the user's authentication session/cookie; this must work across app instances and must not rely only on periodic Security Stamp validation.
- Reactivation restores the account's active status only. It must not silently change a password, grant a role, or introduce an Employee role. The account can authenticate only if it otherwise meets the approved authentication and authorization policy.
- The exact UX for account-status administration is not defined by this feature.

## 6. Functional requirements and acceptance criteria

### FR-1: Explicit, separate Seed operation

- Provisioning is performed by a separately invokable Seed operation, not a public HTTP route, registration form, or automatic action on every Web startup.
- The invocation must be deliberate, environment-targetable, and documented when implementation is planned.
- A normal application restart or deployment without invoking Seed must not create or alter an account.

**Acceptance criteria:** Starting the Web application with an empty Identity database does not create an Admin. Invoking Seed against a prepared target database creates the initial Admin. Invoking it again does not create a duplicate or change the existing password.

### FR-2: Secure configuration, credential input, and prerequisites

- Seed selects configuration from `ASPNETCORE_ENVIRONMENT`: `Development` loads only the Web project's `appsettings.Development.json`; `Production` loads only its `appsettings.json`; an unset value defaults to `Production`. Unsupported environments and missing selected files are rejected. No connection-string environment variable or Production-to-Development fallback is used.
- Both files use `ConnectionStrings:DefaultConnection`. The selected SQL Server target and migrated Identity schema must be available before provisioning. The operator must see the SQL Server/database names and explicitly confirm the target.
- The operator supplies a flexible username and enters the password twice through a non-echoing console prompt. Credentials are not hardcoded, configured, passed on a command line or URL, or logged. Any non-empty technically valid bootstrap password is accepted without global password-complexity rules; the exception applies only to initial bootstrap provisioning.
- Missing/invalid target configuration, missing schema, unavailable storage, empty username/password, mismatched password confirmation, or operator cancellation must not result in successful/partial provisioning. Ordinary Identity password operations retain global validation.
- Protect deployed appsettings files with appropriate server permissions. Secret values, password hashes, and the full connection string must not appear in normal, verbose, diagnostic, or error output.

**Acceptance criteria:** Development and Production each select only their designated Web appsettings file; Production does not fall back to Development. Missing configuration fails explicitly. Operators verify the parsed target, provide credentials only through masked/interactive input, and confirm before provisioning. A successful run produces no output containing credentials or connection-string secrets.

### FR-3: Admin role creation and assignment

- The only role Seed may ensure or assign in this feature is `Admin`.
- Seed creates the role if absent; if already present, it reuses it without changing unrelated role data.
- The provisioned account is assigned to `Admin` and initialized as active.
- Seed must not create an Employee role or grant any additional role.

**Acceptance criteria:** After successful first provisioning, the account exists, `IsActive` is true, the `Admin` role exists, and the account belongs to that role. A rerun does not add another account or role.

### FR-4: Idempotency and existing-account protection

- Repeated or concurrent Seed invocations must not create duplicate initial Admin accounts or issue competing password changes.
- If an Admin account already exists, Seed must not create another one or alter any existing Admin password or account status.
- Seed must never call a password reset/change path for an existing account as part of provisioning.
- If the configured account identifier already belongs to a non-Admin account, Seed must fail with an actionable but non-sensitive conflict outcome. It must not attach the `Admin` role to that existing account or change its password/status.
- Role/account creation and assignment must be safe against concurrent runs. Partial failures must be explicit and safely recoverable on retry; they must not leave an unintended account with Admin privileges.

**Acceptance criteria:** Tests prove that reruns preserve the existing password and account state, identifier collisions do not grant Admin, and concurrent runs result in at most one successfully provisioned bootstrap account.

### FR-5: Active-state requirement and deactivation

- A newly provisioned Admin starts active.
- Login and every protected authenticated request must deny access to an inactive account.
- Deactivation must immediately invalidate existing sessions: after the deactivation operation commits, the next request using any pre-existing session for that account is denied, including requests handled by another application instance sharing the Identity store.
- Reactivation changes active state only. It does not reset credentials, create sessions, or grant roles.
- The required mechanism is confirmed: direct uncached database checking of `IsActive` on every authenticated protected request, with immediate rejection and session/cookie invalidation when inactive across instances.

**Acceptance criteria:** An inactive account cannot sign in; an already-authenticated account loses access on its next request after deactivation commits; reactivation does not itself authenticate the user or modify credentials/roles.

### FR-6: No public registration

No public endpoint or UI may create an account. Initial Admin creation is available only through the controlled Seed operation. Other account-creation workflows are outside this specification.

**Acceptance criteria:** No public registration route is introduced by this feature; only the explicit Seed invocation can provision the initial Admin.

## 7. Security requirements

### Password handling

- ASP.NET Core Identity owns password hashing and verification. Plaintext passwords must never be stored, logged, displayed after submission, or written to files.
- The global Identity password policy for all accounts remains exactly: minimum length 12, uppercase required, lowercase required, digit required, special character optional. Do not weaken the global policy or introduce additional password complexity requirements.
- Bootstrap provisioning accepts the externally supplied non-empty password without applying the global Identity password validators. This exception is confined to the initial bootstrap account creation operation and must not change global Identity options, allow ordinary accounts to bypass password validation, or be reused in account-creation or password-change workflows.
- The initial Admin is not required to change the supplied password after first login. Do not add a first-login password-change gate or block access based on whether the password has been changed.
- Provisioning must not silently reset an existing password. Credential recovery is not part of this feature.

### Seed and secrets

- Provisioning credentials and connection secrets remain server-side and must not be returned to clients or included in source-controlled settings.
- Seed errors must be explicit and actionable without revealing secrets, account existence to unauthenticated callers, or sensitive database details.
- Do not automatically execute Seed in every Web process or during ordinary application startup. Explicit invocation limits accidental provisioning, duplicate execution, and exposure of setup credentials to the runtime Web host.
- Seed must operate only against an explicitly selected target database after schema preparation; it must not apply migrations implicitly.

### Account and session security

- Enforce active status and Admin role server-side; UI visibility is not an authorization boundary.
- Deactivation's immediate session invalidation requirement applies across browser sessions and application instances. A mechanism with a periodic validation window or stale cache is insufficient unless it can guarantee the required next-request denial.
- Continue using the foundation's secure cookie baseline and HTTPS in production. Use a 1-hour sliding inactivity timeout renewed by authenticated activity; do not support Remember Me or issue persistent authentication cookies in the initial version.
- On each authenticated request to a protected resource, check `IsActive` directly in the shared database without caching. Reject inactive users and invalidate their session/cookie immediately across application instances; periodic Security Stamp validation alone is insufficient if it permits access after deactivation.
- State-changing account/security operations implemented later must retain server-side validation and antiforgery protection.

## 8. Error scenarios and required behavior

| Scenario | Required behavior |
|---|---|
| Required Admin identifier/password missing or technically invalid | Fail clearly; do not create an account, assign a role, or fall back to defaults. Never disclose secret values. |
| An ordinary account password violates the approved global Identity policy | Fail with safe validation details; do not weaken global policy or create an account. |
| Database unavailable, wrong target, or Identity schema absent | Fail explicitly; do not report success or attempt implicit migration. |
| Admin role cannot be created or loaded | Fail explicitly; do not create an account that appears provisioned without Admin authorization. |
| Account creation or role assignment fails | Report the failed stage safely; do not silently continue. Leave no unintended Admin privilege; permit an operator to diagnose and retry safely. |
| Admin already exists | Report a safe no-op; do not duplicate, change password, or change account status. |
| Configured identifier belongs to a non-Admin account | Fail with a conflict outcome; do not modify that account or promote it. |
| Concurrent Seed invocations | Ensure only one bootstrap provisioning succeeds; other invocation observes the completed state or returns an explicit safe conflict/no-op. |
| Secret appears at risk of being logged | Redact/suppress the value; logs and process output must never contain the password or secret. |
| Deactivated account presents a valid existing cookie | Deny the next protected request after deactivation commits; do not wait for ordinary periodic cookie validation. |

## 9. Seed safety and idempotency rules

1. Seed is a one-time bootstrap operation invoked deliberately by an operator or controlled deployment step, never a public endpoint or implicit per-startup task.
2. The database must already be selected and migrated by a separate approved deployment step. Seed must not choose an implicit production database or run migrations itself.
3. Seed must ensure the `Admin` role, create the initial account only when no Admin is already provisioned, activate that new account, and assign the role as one coherent operation.
4. Re-running Seed must be a no-op for an already provisioned Admin. It must never reset/overwrite the password, reactivate a deactivated account, or alter existing roles/status.
5. Do not promote an existing non-Admin account merely because its identifier matches the configured bootstrap identifier. Return a conflict and require an explicitly authorized operational resolution outside this Seed behavior.
6. Handle simultaneous invocations safely using persistence-level coordination/constraints or an equivalent design. Application-only check-then-create behavior without concurrency protection is insufficient.
7. On partial failure, surface the precise stage/result without sensitive values. Retrying must converge safely without granting unexpected privileges or changing an existing password.
8. Record only operational outcomes needed to diagnose execution; never log passwords, tokens, secret values, or connection credentials. Exact audit storage is outside this scope.

## 10. Security and integration test scenarios

Tests should use an isolated test database/store and must not target production or ordinary business data. A SQL Server-backed integration environment or other approved isolated Identity persistence strategy must be selected during implementation; the current integration tests do not establish a disposable database for this feature.

### Provisioning scenarios

- First explicit Seed run creates exactly one active user, the `Admin` role, and the role assignment.
- Seed does not run merely because Web starts or restarts.
- Rerunning Seed creates no duplicate account/role and does not change the existing password or status.
- Seed with an existing Admin and a different configured password does not replace the stored credential; the original password remains valid and the supplied new password does not become valid.
- Missing/invalid appsettings configuration, missing schema, unavailable database, empty username/password, mismatched password confirmation, or declined confirmation fails/cancels without successful provisioning.
- A username colliding with an existing non-Admin account does not promote, activate, or reset that account.
- The initial Admin accepts the interactively supplied password even if it fails global complexity validation; ordinary Identity password validation remains unchanged for every other account, including rejection of passwords that fail the global 12-character policy.
- Existing `Admin` role is reused; no other role is created or assigned.
- Concurrent Seed invocations result in no duplicate bootstrap accounts and no partially privileged account.
- Captured logs and process output contain none of the supplied password or secret values for success and failure cases.

### Account-security scenarios

- The global Identity policy accepts/rejects passwords for all ordinary accounts according to the confirmed 12-character, uppercase, lowercase, and digit rules; special characters remain optional and no additional complexity rule is imposed.
- The initial Admin provisioning path accepts the configured bootstrap password only for the explicitly provisioned initial Admin, without weakening global Identity options or allowing another account to use this exception.
- The initial Admin can authenticate using its configured password and access protected pages without being forced to change it; no first-login password-change gate is present.
- Active Admin can authenticate under the later Login feature; inactive account is rejected despite valid credentials.
- Deactivation invalidates an existing session on the next protected request after the status change commits, including across two application instances using shared persistence.
- Reactivation alone does not create a session, modify a password, or grant a role.
- Verify lockout occurs after 5 consecutive failed attempts per account for 15 minutes.
- Verify a session expires after 1 hour without activity and authenticated activity renews the sliding timeout.
- Verify Remember Me is unavailable and authentication cookies are non-persistent.
- Verify each protected authenticated request performs an uncached database read of `IsActive`; a deactivated user is rejected and the cookie/session invalidated across app instances.

## 11. Technical items for implementation review

All Product Owner decisions for this feature are finalized. These remaining technical details must be resolved during implementation planning without changing the approved behavior:

1. Select the concrete Identity cookie-event or middleware integration that performs the mandated direct database `IsActive` read for every authenticated request to a protected resource and clears/rejects the cookie when inactive. The behavior, absence of caching, and cross-instance guarantee are fixed.
2. Confirm exact environment-variable/configuration key names and secrets-provider integration for Seed credentials and explicit database selection.
3. Select the cookie `SameSite` value and environment-specific secure-cookie details while preserving the approved HTTPS, HttpOnly, non-persistent-cookie, and sliding-timeout requirements.
4. Determine exact protected-route organization and post-login destination for the later Login implementation; Username or Email is the approved single identifier input.
5. Determine audit storage/retrieval, timestamp representation, and operation-result values in the applicable audit implementation scope.
6. Confirm the isolated SQL Server test database and the exact migration/test setup. Do not use ordinary development or production data.
7. Verify the narrowly scoped Identity implementation path that permits the externally configured bootstrap password for the initial Admin without changing global password options or validators.

## 12. Other implementation details intentionally not decided here

- Exact Seed command/project hosting structure, transaction/locking implementation, and safe diagnostic format are implementation-plan details; the operation remains separate from Web startup.
- Exact environment-variable/configuration key names and secrets-provider integration remain technical details. Credentials must be supplied externally, kept secret, and absent from logs/source control.
- Cookie `SameSite` value and environment-specific cookie details remain technical choices subject to the approved secure-cookie, non-persistence, sliding-expiration, HTTPS, and antiforgery requirements.
- The middleware/cookie-event integration and database access pattern must guarantee an uncached current `IsActive` database read for every authenticated protected request across instances.
- Any audit-event persistence and retention mechanism is outside this feature. No audit period or storage mechanism is approved here.

## 13. Approved web setup amendment

- Operators manually enter `/seed`; the app never opens it automatically and no navigation link or button points to it.
- Setup does not use HTTP Basic Authentication, a setup username/password, or Identity authentication. The operator opens `https://<host>/seed?token=<AccessToken>`; the token is compared to `IConfiguration["InitialSetup:AccessToken"]` in constant time. Local Development reads it from `src/ClothingStoreERP.Web/appsettings.Development.json`; Production supplies `InitialSetup__AccessToken` through deployment secret configuration. Never commit Production values.
- A valid token is exchanged for a five-minute server-side setup session using a Secure, HttpOnly, SameSite=Strict cookie, then immediately redirected to clean `/seed`. The token is not stored in that session or returned in HTML, redirects, or response bodies. Subsequent GET and POST requests require that session; POST also requires antiforgery validation. HTTPS, rate limiting, no-store, anti-framing, content-type, referrer, and restrictive content-security headers remain required.
- This is not equivalent to sending a token in a POST body or header: query-string tokens can appear in browser history and infrastructure/access logs. The redirect, no-store and Referrer-Policy headers reduce subsequent exposure but cannot erase the original request URL from browser or infrastructure records. Anyone able to obtain the token can attempt the first setup while there are no Identity users; this is not authenticated access control. Rotate/remove the token after bootstrap.
- Query the Identity users table only after token/session validation. Show the form only when it contains no users; otherwise show exactly: `Initial setup is unavailable. Users already exist in the system.` Database query failure must display a distinct status-verification error and must never be treated as evidence that users exist.
- After authorization, query the Identity users table. Show the form only when it contains no users; otherwise show exactly: `Initial setup is unavailable. Users already exist in the system.`
- Recheck inside the existing `InitialAdminProvisioner` operation, under its SQL transaction/application lock. Any existing user prevents creation or account changes. Preserve registered password hashing, rollback, conflict handling, and the narrowly scoped bootstrap password-policy bypass; do not alter global Identity policy.
- The page has Username, masked Password, masked Confirm Password, and Create Admin controls; it uses server validation and antiforgery protection. Success displays a safe message on Login; failures remain generic and never echo credentials or exception details.
- AUTH-002 unit tests use a fake workflow and do not connect to SQL. SQL-backed tests requiring separate approval: existing user blocks provisioning; first Admin creation; concurrent submissions produce at most one Admin; rollback/retry leaves no partial state.

## 14. Approval status

The Product Owner approved the AUTH-002 web setup amendment and the query-token-to-temporary-session access mechanism. The original AUTH-002 implementation and test completion remain accepted. The initial Admin account must still be created only through an explicitly authorized operation; this document does not authorize Seed execution, actual bootstrap account creation, database changes, migrations, or SQL-backed integration-test execution.
