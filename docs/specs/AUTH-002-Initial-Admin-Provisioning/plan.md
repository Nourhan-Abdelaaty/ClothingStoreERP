# AUTH-002 Implementation Plan: Initial Admin Provisioning & Account Security

**Status:** Approved — AUTH-002 implementation and tests accepted by the Product Owner after T07 final acceptance.  
**Scope:** Records the approved AUTH-002 implementation; the separate Seed operation to create the actual initial Admin remains unauthorized until explicitly approved.

## 1. Objective and planning basis

Plan a controlled, explicit Seed operation for the initial Admin, relying on the completed AUTH-001 account-security foundation. Seed loads the target from the environment-selected Web appsettings file and prompts the operator for a flexible username and masked password/password confirmation. The password may bypass global password-policy validators only during this initial provisioning operation; global Identity policy remains unchanged for all other account operations. Seed must not be part of Web startup and must be idempotent under repeated and concurrent runs.

This plan is based on:

- `docs/specs/AUTH-001-Identity-Foundation/spec.md` (AUTH-001)
- `docs/specs/AUTH-001-Identity-Foundation/plan.md` (Identity Foundation plan)
- `docs/specs/AUTH-002-Initial-Admin-Provisioning/spec.md` (latest AUTH-002)
- Current project files, project references, Identity registration, Web composition, tests, and solution layout.

All Product Owner decisions are finalized and incorporated below. AUTH-001 and AUTH-002 agree on the Username-or-Email Login identifier, interactively entered bootstrap username/password, no forced first-login password change, lockout, inactivity, cookie persistence, and session invalidation requirements.

## 2. Scope and boundaries

### Planned in scope

- A separate, operator-invoked Seed executable.
- Creation of the `Admin` role if missing, and creation of one active initial Admin account using operator-entered username/password values and membership in that role.
- A narrowly scoped password-validator exception during this one account's initial provisioning that preserves the configured global Identity password policy unchanged for all other accounts and operations.
- Idempotency, cross-process concurrency protection, atomic role/account/membership writes, safe diagnostics, explicit Seed execution, and unit/integration tests.
- AUTH-001's completed Identity password policy, lockout, Security Stamp and cookie behavior, and uncached `IsActive` enforcement are prerequisites to preserve and regression-check, not new AUTH-002 implementation work.
- Use the existing reviewed Identity migration/schema; Seed will not generate or apply migrations.

### Explicitly out of scope

- Employee account workflows, public registration, an Employee role, or additional roles.
- Employee deactivation/reactivation UI or account-management workflows.
- Audit storage/retention, password reset/change flows, email or 2FA, and unrelated application modules.
- Any first-login password-change workflow, gate, flag, or other restriction based on password-change status. The initial Admin may continue using its configured password.
- Although Login/Logout endpoints and UI are out of scope here, their approved policies are Username or Email in one identifier input, 5-attempt/15-minute lockout, 1-hour sliding inactivity expiry, and no Remember Me or persistent cookie.
- Applying a migration to any database, or modifying source/configuration as part of this planning task.

## 3. Existing architecture and findings

### Projects and references

| Project | Current role and relevant references |
|---|---|
| `ClothingStoreERP.Domain` | .NET 10 class library; no authentication implementation. |
| `ClothingStoreERP.Application` | .NET 10 class library; references Domain; no current Identity provisioning use case. |
| `ClothingStoreERP.Infrastructure` | .NET 10 class library; references Application and Domain; owns Identity, EF Core, SQL Server, and persistence. |
| `ClothingStoreERP.Web` | ASP.NET Core MVC .NET 10 application; references Application and Infrastructure; composition root. |
| `ClothingStoreERP.UnitTests` | xUnit; references Domain and Application, not Infrastructure currently. |
| `ClothingStoreERP.IntegrationTests` | xUnit and `Microsoft.AspNetCore.Mvc.Testing`; references Web. Existing `IdentityFoundationTests.cs` exercises registration, options, policy, cookie baseline, antiforgery, and Web pipeline. |

`ClothingStoreERP.sln` lists the four source projects and both test projects. There is no console/Seed project yet. The unit test project has no authored test source files; integration coverage currently consists of `IdentityFoundationTests.cs`.

### Identity and Web implementation

- `src/ClothingStoreERP.Infrastructure/Identity/ApplicationUser.cs` extends `IdentityUser` with exactly one custom property, `IsActive`.
- `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs` derives from `IdentityDbContext<ApplicationUser, IdentityRole, string>`.
- `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` registers SQL Server, Identity, role support, and EF stores. The approved global password rules (12 characters, uppercase, lowercase, digit required; non-alphanumeric optional; zero required unique characters) and 5-attempt/15-minute lockout are implemented.
- `src/ClothingStoreERP.Web/Program.cs` reads `ConnectionStrings:DefaultConnection`, calls `AddInfrastructure`, configures the application cookie, `AdminOnly` authorization, antiforgery, and middleware. It does not run Seed or apply migrations automatically. The application cookie has a 1-hour sliding lifetime, HttpOnly/Secure settings, and the registered `ActiveUserCookieEvents` integration.
- `src/ClothingStoreERP.Web/Authentication/ActiveUserCookieEvents.cs` composes Identity Security Stamp validation and performs an uncached current-database `IsActive` lookup on authenticated protected requests, rejecting/signing out inactive or missing users and failing closed on lookup errors.
- `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/` contains the reviewed `20261128205347_IdentityFoundationInitial` migration and model snapshot. The migration represents standard Identity tables and the approved `ApplicationUser.IsActive` property; it has been applied to the approved isolated test database. Do not regenerate it. Verify migration state read-only for each explicitly selected Seed/test target.

### Configuration and environment decision

Seed reads `ConnectionStrings:DefaultConnection` from the Web project's `appsettings.Development.json` for `ASPNETCORE_ENVIRONMENT=Development` and from `appsettings.json` for `Production` (the default when unset). It loads only the selected file and rejects missing files, unsupported environments, and missing/invalid targets without falling back between environments. Production deployments supply their customer-specific connection string in the deployed Web `appsettings.json`; protect that file with server permissions and keep sensitive values out of source control. Seed locates the Web configuration directory relative to its executable, not the current working directory.

The Admin username is entered at the console; the password is requested twice without echo. Target, credential, and final confirmations precede the single call to `InitialAdminProvisioner`. Credentials are never read from configuration, command arguments, or URLs.

### Existing Identity foundation plan alignment

AUTH-001 has implemented the approved global password policy, 5-attempt/15-minute lockout, secure/HttpOnly cookie behavior, one-hour sliding inactivity timeout, non-persistent cookies, and uncached per-protected-request `IsActive` enforcement. AUTH-002 preserves these completed dependencies, uses the existing reviewed migration, and adds only explicit Seed execution and initial Admin provisioning; no custom `ApplicationUser` property is added.

## 4. Proposed architecture and responsibilities

### 4.1 Dedicated Seed executable

Create a small `ClothingStoreERP.Seed` console project. The operator invokes this executable separately from running the Web application. It must not be wired as a Web startup task, hosted service, migration callback, or public endpoint.

The Seed composition root will:

1. Read `ASPNETCORE_ENVIRONMENT` explicitly, defaulting to `Production` only when unset; support only `Development` and `Production`.
2. Load only `ConnectionStrings:DefaultConnection` from the corresponding Web appsettings file. Locate the Web configuration directory from the executable path, independently of the current working directory; do not use connection-string environment variables or cross-environment fallback.
3. Display only the parsed SQL Server and database names and require target confirmation. Prompt for a flexible Admin username and masked password/password confirmation, then require a final creation confirmation.
4. Reuse Infrastructure's existing `AddInfrastructure(connectionString)` registration and resolve `InitialAdminProvisioner` in a DI scope exactly once. Do not invoke migrations.
5. Return distinct created, safe-no-op, conflict, configuration, failure, and operator-cancelled exit outcomes. Never print credentials, hashes, exception text, or the full connection string.

Local Development selects the Web `appsettings.Development.json`. Customer Production selects the deployed Web `appsettings.json`; deployment supplies the customer-specific connection string there and protects the file with appropriate server permissions. No per-customer source change or rebuild is required.

### 4.2 Infrastructure provisioning service

Place the Identity-specific operation in Infrastructure, not Web controllers or Domain. A focused `InitialAdminProvisioner` will use the existing `ApplicationDbContext`, `UserManager<ApplicationUser>`, `RoleManager<IdentityRole>`, and Identity password hasher. Register it through Infrastructure DI so the Seed host can resolve it. It will own:

- Preflight checks and safe outcome reporting.
- Detection of any already-provisioned Admin and conflicts with the configured username.
- The single-admin role/account provisioning operation.
- Transactional rollback and concurrency coordination.
- Narrow password-validator bypass for initial bootstrap only, while retaining the registered Identity hasher and normal username/store validation and without changing global Identity options.

Do not add `MustChangePassword` or any other custom `ApplicationUser` property. No new business model is needed for provisioning.

### 4.3 Web application

Keep Seed invocation out of `src/ClothingStoreERP.Web/Program.cs`. Do not add a hosted service, startup seed call, or automatic migration. Existing Web authorization, cookie, HTTPS, and antiforgery setup remain in place.

AUTH-001 has implemented the approved invalidation behavior in `ActiveUserCookieEvents`: Security Stamp validation is composed first, then authenticated protected requests query the shared database for current `IsActive` without caching; inactive/missing users are rejected and signed out, and lookup failures fail closed. Preserve this integration; do not introduce another `ActiveUserSessionValidator` or duplicate `IsActive` validation as part of AUTH-002. No account-management controller or UI is part of this plan.

### 4.4 Application and Domain

No changes to Application or Domain are proposed. This is a one-off infrastructure/operational Identity operation; an additional application abstraction is not justified unless implementation reveals a reusable application-level workflow.

## 5. Initial Admin credential exception

The normal, global `IdentityOptions.Password` settings must remain unchanged for all ordinary users and password changes. The externally supplied bootstrap password may fail those global complexity rules. The exception applies only while creating the initial account through Seed; it must not alter global options or enable ordinary users to bypass password validators.

Implementation must therefore use a strictly contained initial-provisioning path, not a global validator/configuration override. The verified Identity 10.0.15 approach is:

1. Accept the configured username and any non-empty technically valid configured password only when no Admin is provisioned and the username is not occupied by a non-Admin account.
2. Hash the supplied password with the Identity-registered `IPasswordHasher<ApplicationUser>`; never persist or log plaintext.
3. Call `UserManager.CreateAsync(user)` after assigning the hash. Identity's normal user validation and configured store persist the account, while the password-bearing overload and global password validators are not invoked. Keep this path private to initial provisioning; do not expose a reusable “skip password validation” option.
4. Continue using standard Identity password verification at login. Never alter `IdentityOptions.Password` or replace/remove global validators.
5. Test that externally supplied credential values are accepted, the stored hash verifies, and ordinary password-bearing Identity flows retain the unchanged global policy.

The Identity API path must preserve normal user validation, store behavior, and standard password verification. If those invariants cannot be preserved, return for a technical design review rather than weakening global password options.

The bootstrap password's strength and delivery are operator responsibilities. Keep it external and protected; never expose or log it. Do not silently override the product decision by forcing a first-login change.

## 6. Idempotency, atomicity, and concurrency design

### Required state decisions

Within a serialized provisioning operation:

- If an Admin user already exists, return a safe no-op. Do not modify its password, active status, username, or role memberships.
- If the configured username already belongs to a non-Admin account, return a conflict. Do not promote, activate, or reset that account.
- If the `Admin` role exists, reuse it. If absent, create it. Create no other roles.
- If no Admin exists and the configured username is available, create one active account and assign it to `Admin`.

The definition of “Admin already exists” must be implemented as membership in the `Admin` role, not merely a matching username. If an Admin exists under another username, Seed must not create a second Admin. Use the externally configured username only when provisioning is required.

### Transaction and concurrent execution

- Enclose Admin existence check, username collision check, role creation if necessary, user creation, and role assignment in one SQL Server transaction. Any failed Identity result or persistence operation must cause rollback; never leave an active, unassigned user or an unintended Admin membership.
- Coordinate across processes/instances, not only within one process. Recommended SQL Server approach: acquire a transaction-owned exclusive application lock using a stable resource name scoped to the target database before reading bootstrap state, then perform the transaction. This serializes Seed invocations across separate command processes. Verify transaction/lock release on success, failure, and cancellation.
- Retain and rely on Identity's unique indexes for normalized username and role name as a final integrity boundary. If a database uniqueness/concurrency failure occurs, roll back and re-read in a fresh scope/transaction to distinguish a safe concurrent no-op from a real conflict; do not report success until persisted state proves the invariant.
- Handle cancellation and failed calls explicitly. No broad catch that converts exceptions into success/no-op. Logs may include stage and result category, never credentials or connection secrets.
- A retry after failure must not overwrite an existing password or reactivate an account. If an account already exists due to a pre-existing/manual partial state, return no-op or conflict according to its role membership; do not try to repair it by changing credentials or status.

The precise SQL lock command and transaction API are technical implementation details. The implementation and concurrency tests must establish single-Admin behavior for simultaneous Seed processes, not merely sequential calls.

## 7. Database, migration, and invocation workflow

1. Set `ASPNETCORE_ENVIRONMENT` to `Development` locally or `Production` for customer deployment. If unset, Seed selects `Production`; other values are rejected.
2. Configure `ConnectionStrings:DefaultConnection` in the Web project's selected appsettings file: `appsettings.Development.json` for Development and `appsettings.json` for Production. Production deploys the customer-specific connection in the latter; protect it with server permissions and do not commit sensitive connection strings.
3. Show the parsed server/database names to the operator and require confirmation before asking for credentials. Enter the username, masked password, and masked confirmation interactively, then confirm creation.
4. Use the existing reviewed `IdentityFoundationInitial` migration and snapshot. Do not regenerate, modify, or apply migrations; verify schema state separately before Seed runs.
5. Invoke Seed intentionally. Missing configuration, wrong target, unavailable DB, missing schema, invalid state, mismatched passwords, declined confirmation, or Identity errors must not produce provisioning; diagnostics remain safe and success/no-op/conflict/failure/cancellation outcomes are distinct.
6. Verify persisted state only in an explicitly approved isolated test environment; never display the password/hash or the full connection string. Web startup must not run Seed or migrations.

The reviewed Identity migration is an existing approved artifact, already applied to the approved isolated test database. AUTH-002 must not generate, modify, or apply migrations. Provisioning integration tests must use an explicitly configured isolated SQL Server database and verify its migration state without pointing to ordinary development or production data.

## 8. Exact files expected to change during implementation

The following is the proposed remaining AUTH-002 implementation file set. AUTH-001 authentication enforcement and the approved Identity migration already exist and are not planned for recreation or modification. Exact additional test/configuration files may be adjusted during implementation without changing approved behavior.

| File | Action | Purpose |
|---|---|---|
| `ClothingStoreERP.sln` | Modify | Add the standalone Seed project to the solution. |
| `src/ClothingStoreERP.Seed/ClothingStoreERP.Seed.csproj` | Create | .NET 10 executable; reference Infrastructure and the ASP.NET Core shared framework for host/configuration/DI APIs. |
| `src/ClothingStoreERP.Seed/Program.cs` | Create | Explicit command entry point; load environment configuration, validate inputs, create DI scope, call provisioning service, report safe outcome, and return exit code. Must not be referenced or invoked by Web startup. |
| `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` | Modify | Register the scoped `InitialAdminProvisioner` using existing Identity and SQL Server registrations; preserve the completed global password and lockout options. |
| `src/ClothingStoreERP.Infrastructure/Identity/InitialAdminProvisioner.cs` | Create | Implement transactional/idempotent role and initial-account provisioning plus the narrowly scoped password hash exception. |
| `tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj` | Modify | Add a project reference to Infrastructure for focused provisioning input/decision tests, if Infrastructure implementation exposes pure testable validation/outcome behavior. |
| `tests/ClothingStoreERP.UnitTests/Authentication/InitialAdminProvisionerTests.cs` | Create | Unit tests for strict bootstrap input scope, safe result classification, and no global password policy changes; database concurrency remains integration-tested. |
| `tests/ClothingStoreERP.IntegrationTests/ClothingStoreERP.IntegrationTests.csproj` | Modify if needed | Add direct Infrastructure and/or Seed project reference only if required by test access; retain current WebApplicationFactory and xUnit dependencies. Do not add a new package absent a proven requirement. |
| `tests/ClothingStoreERP.IntegrationTests/Authentication/InitialAdminProvisioningTests.cs` | Create | SQL Server-backed tests for role/user/membership creation, reruns, collision, atomic failure, concurrent invocations, and no startup seeding. |

No edits are planned for `ApplicationUser.cs`, `ApplicationDbContext.cs`, the existing migration/snapshot, `ActiveUserCookieEvents.cs`, Web authentication configuration, either appsettings file, employee controllers/views, or the global Identity password policy. `ApplicationUser.IsActive` remains its only custom property. If implementation discovers any necessary additional files, update the reviewed file plan before making those changes.

## 9. Project dependencies and package requirements

- Infrastructure already contains `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.SqlServer`, and `Microsoft.EntityFrameworkCore.Design` version 10.0.15. These cover Identity EF stores, SQL Server transactions/migrations, and EF design-time support.
- Web already references Infrastructure and Application; no new Web project reference is needed for Seed.
- Add a `ClothingStoreERP.Seed` executable project referencing Infrastructure. A `FrameworkReference` to `Microsoft.AspNetCore.App` is preferred for generic host/configuration/DI APIs; this is a shared framework, not a new NuGet package.
- Unit tests may need an explicit reference to Infrastructure to exercise the focused provisioning validation boundary.
- Integration tests already have `Microsoft.AspNetCore.Mvc.Testing`, xUnit, and test SDK. Reuse them. Add only a project reference if required to invoke/test the Seed service or command.
- Do not add EF InMemory or another database provider to simulate SQL Server role/user transaction and concurrency behavior. Select a dedicated isolated SQL Server test database. If a required CLI tooling executable is unavailable, install/use it as a development tool rather than adding an application runtime package without need.
- No package change is currently justified.

## 10. Step-by-step implementation phases

### Phase 0 — Confirm completed dependencies and remaining technical prerequisites

1. Preserve the finalized decisions: one Username-or-Email Login identifier; externally configured initial Admin username/password with no prescribed email; no first-login password change; five failed attempts/15-minute lockout; one-hour sliding inactivity expiry; no Remember Me/persistent cookies; and direct uncached `IsActive` enforcement.
2. Treat AUTH-001 Phase 1 as complete: its password policy, lockout, Security Stamp/cookie integration, account-deactivation enforcement, reviewed migration, and tested behavior are dependencies, not AUTH-002 implementation work.
3. Confirm the existing reviewed `IdentityFoundationInitial` migration and expected schema state on the explicitly selected Seed/integration target. Do not generate, modify, or apply a migration in AUTH-002.
4. Define the environment-specific Web appsettings contract and interactive credential/target-confirmation flow without command-line secrets or Production-to-Development fallback.
5. Verify a dedicated initial-provisioning password path against ASP.NET Core Identity 10.0.15; do not weaken global options or validators.

### Phase 1 — Establish explicit Seed host and configuration contract

1. Add the executable project, solution entry, and Infrastructure project reference.
2. Load configuration only from the documented external sources. Require an explicit target connection and accept the supplied username/password values without fixed defaults; do not read credentials from tracked settings or command-line arguments.
3. Reject missing/whitespace-only or technically invalid bootstrap values and ambiguous target configuration before opening a mutating transaction.
4. Confirm Web host starts without executing Seed or migrating the database.

### Phase 2 — Verify the narrow bootstrap password mechanism

1. Confirm the Identity 10.0.15 API path permits initial provisioning to hash the externally supplied password with the registered Identity hasher and persist through the user store without invoking global password validators.
2. Keep the exception private to the dedicated initial-Admin path; preserve the global Identity options, validators, and ordinary user password behavior.
3. If Identity invariants cannot be preserved with this narrow approach, stop for a security design review rather than relaxing global policy.

### Phase 3 — Implement the transactional and idempotent provisioner

1. Register a focused scoped `InitialAdminProvisioner` in Infrastructure.
2. Within a transaction, check whether any Admin membership exists and whether the configured username is occupied; never promote or modify an existing account.
3. Reuse/create only the `Admin` role and create one active account with the configured username only when no Admin exists and the username is available.
4. Assign membership and commit only after every Identity operation succeeds; otherwise roll back and surface a safe failure.
5. Treat reruns as safe no-ops without changing existing password, active status, username, or roles; classify conflicts and failures distinctly.

### Phase 4 — Add cross-process SQL Server concurrency protection

1. Serialize independent Seed processes with a transaction-owned SQL Server application lock acquired before reading provisioning state.
2. Verify lock ownership/release across success, failure, cancellation, and transaction rollback.
3. On unique-index or concurrency conflicts, roll back and re-read durable state in a fresh transaction/scope to return only a proven no-op or conflict.

### Phase 5 — Implement explicit Seed execution and verify behavior

1. Execute provisioning only through the deliberate Seed command; Web startup must not call Seed or migration APIs.
2. Return documented success-created, safe-no-op, conflict, and failure exit outcomes with diagnostics that exclude credentials, hashes, and connection secrets.
3. Add unit and isolated SQL Server integration coverage for validation, identity hashing, idempotency, conflicts, rollback, concurrency, startup isolation, and secret-safe diagnostics.
4. Run relevant builds/tests, verify migration state read-only against the approved isolated target, and review acceptance criteria before marking AUTH-002 complete. Do not claim testing until commands have actually run.

## 11. Testing strategy and expected scenarios

### Unit tests

- Environment selection chooses Development or Production explicitly, loads the corresponding Web appsettings file, rejects missing/unsupported settings, and never falls back from Production to Development.
- Target display exposes only SQL Server/database names. Password input is masked, confirmation must match, target/final declines cancel, and no credentials leak into output.
- The password-policy exception is bound to initial bootstrap creation only and cannot be selected as a general “skip password validation” flag; verify the selected Identity 10.0.15 API path hashes and verifies the supplied bootstrap password.
- Global `IdentityOptions.Password` remains unchanged: 12 characters, uppercase/lowercase/digit required, non-alphanumeric optional, zero required unique characters.
- Provisioning outcomes and existing exit codes distinguish created, safe no-op, conflict, configuration error, and failure without credential-bearing messages; operator cancellation has its own non-success exit.
- No code path adds a first-login password-change state, gate, or custom `ApplicationUser` property.

### Integration tests — isolated SQL Server only

- First Seed invocation creates exactly one active account using the configured username, the `Admin` role, and the membership; it does not require or invent an email address.
- The stored password is hashed and can be verified by Identity; plaintext never appears in stored fields, output, or captured logs.
- A rerun with the same or changed supplied password is a safe no-op and does not change the existing hash, active status, username, or roles.
- An Admin already present under another identity prevents creation of a second Admin; an existing non-Admin account with the configured username results in conflict without promotion, activation, password replacement, or role assignment.
- Existing `Admin` role is reused; no other role is created.
- Failures during role creation, user creation, or role assignment roll back the transaction; no partial or unintended Admin privilege remains.
- Two independent Seed invocations in parallel yield at most one initial Admin; the losing invocation re-reads durable state and returns a safe no-op/conflict.
- Missing/incorrect credentials, wrong/missing target connection, absent schema, database failure, and cancellation return failure without defaults or misleading success.
- No password, hash, or connection secret appears in console output, logs, or surfaced exceptions.
- Starting/restarting Web does not create an account or apply a migration.
- Ordinary password-bearing Identity operations continue to enforce the unchanged global policy; valid normal-policy passwords pass and passwords that violate it are rejected.
- AUTH-001's existing password, lockout, cookie lifetime/persistence, Security Stamp, and active-account tests remain passing; do not recreate their implementation or duplicate their tests as AUTH-002 work unless a focused regression is necessary.

### Test environment prerequisites

The integration factory resolves the isolated test connection in this order: explicit `AUTH_FOUNDATION_TEST_CONNECTION`, `ConnectionStrings__DefaultConnection`, then the Web project's existing `ConnectionStrings:DefaultConnection` setting. It still validates the parsed target against the approved localhost test database and Integrated Security, and otherwise uses an intentionally unreachable connection. Do not duplicate the connection string in test configuration. The reviewed migration is already applied to the approved isolated test database; do not regenerate or apply migrations from Seed or Web startup. Do not use ordinary development or production data; do not add a database provider solely for convenience.

## 12. Security considerations

- Bootstrap credentials are entered interactively and may remain in use after provisioning. Never write them to configuration files, process arguments, logs, exception details, or test output; password prompts must not echo characters.
- Seed must fail closed on missing configuration, missing/ambiguous targets, or unsupported environments; never silently select a database or run at every Web startup.
- Keep the global Identity password policy unchanged. Bypass password validators only in the narrow initial bootstrap creation path; do not extend the exception to ordinary account or password-change operations.
- Use Identity's password hasher and verifier; store only the resulting hash. Never create a plaintext password column or log hashes.
- Transaction and cross-process serialization prevent partial provisioning and duplicate Admin accounts. DB unique indexes remain a secondary safeguard.
- Do not alter the only custom `ApplicationUser` property (`IsActive`); avoid `MustChangePassword` or other custom properties.
- Preserve AUTH-001's implemented HTTPS, HttpOnly/Secure cookie configuration, server-side Admin authorization, antiforgery foundation behavior, 5-attempt/15-minute lockout, 1-hour sliding inactivity expiry, and non-persistent cookie behavior; do not reimplement these as AUTH-002 work.
- Preserve AUTH-001's implemented direct, uncached `IsActive` database check on every authenticated protected request, rejecting/signing out inactive users after Security Stamp validation. Do not add a duplicate validator or weaken this enforcement.
- The initial Admin may continue using its configured password; no first-login password-change requirement or access restriction applies. Do not encode a forced-change gate in implementation/tests.

## 13. Risks, dependencies, and unresolved decisions

### Finalized Product Owner policies

- Lock after 5 consecutive failed login attempts per account for 15 minutes.
- Expire sessions after 1 hour of inactivity with sliding renewal on authenticated activity.
- Do not support Remember Me or issue persistent authentication cookies initially.
- Accept Username or Email in one Login identifier input; the bootstrap account uses its externally configured username and has no prescribed email.
- Check current `IsActive` directly from the shared database on every authenticated protected request without caching; reject and invalidate the session/cookie immediately when inactive, across app instances.
- The initial Admin may continue using its configured password; no first-login change or access gate is allowed. The provisioning-only exception does not weaken the global password policy.

No Product Owner decisions remain unresolved.

### Technical items and risks for review

1. **Seed configuration:** The environment-specific appsettings and interactive input contract is finalized. Protect production appsettings with server permissions; do not place real credentials or sensitive connection strings in source, command arguments, logs, or output.
2. **Database test target:** the reviewed migration is already applied to the approved isolated test database. Provisioning integration tests must require an explicit isolated SQL Server connection; the existing test factory's default is intentionally unreachable and SQL Server-only tests skip without a configured target.
3. **Bootstrap password exception mechanics:** verify the narrow Identity hasher/store creation path against installed Identity 10.0.15 so interactively entered bootstrap passwords do not need to satisfy global password validators. Do not weaken global Identity options or validators.
4. **Single Admin invariant:** Seed serialization must prevent duplicate Admin creation by concurrent Seed processes. Ensure the role/account membership checks are transactionally coordinated; do not broaden account-management scope without approval.
5. **SQL application lock:** a transaction-owned SQL application lock is SQL Server-specific; test it against actual EF transaction/connection usage and error paths.
6. **Credential exposure:** the interactively entered bootstrap password may remain in use. Keep it out of configuration and command history, never log or echo it, and do not silently force a password change contrary to the decision.

### Technical risks

- If an out-of-scope account-management operation assigns the `Admin` role concurrently with Seed, Seed-only coordination cannot enforce a global one-Admin invariant. Preserve the Seed idempotency guarantee without broadening employee/account-management scope or adding role-cardinality schema rules without approval.
- A transaction-owned SQL application lock is SQL Server-specific; test it against the actual EF transaction/connection usage and error paths.
- A weak bootstrap password increases account-takeover exposure. Credential strength and protected delivery remain operator responsibilities; do not silently implement a forced password update.

## 14. Approval and execution status

The Product Owner approved AUTH-002 implementation and tests after final acceptance. T01–T07 are complete, including the approved-target SQL Server tests and read-only migration-state verification. The existing Identity migration was not regenerated, modified, or applied.

This approval covers implementation and test completion only. It does not authorize execution of Seed, creation of the actual initial Admin account, database changes, or migrations; those actions require separate explicit authorization. AUTH-001 password, lockout, cookie, Security Stamp, and active-account enforcement behavior is completed and must not be reimplemented here. Do not implement Login/Logout endpoints, employee account management, audit persistence, or a first-login password-change flow as part of this plan.

## 15. Approved web setup implementation amendment

The approved delivery adds a manually accessed `/seed` MVC page without removing the standalone Seed project or adding startup behavior or navigation links. There is no HTTP Basic Authentication or setup username/password. The operator enters `https://<host>/seed?token=<AccessToken>`; compare against `InitialSetup:AccessToken` in constant time, then establish a five-minute server-side setup session in a Secure, HttpOnly, SameSite=Strict cookie and immediately redirect to clean `/seed`. Local Development uses `src/ClothingStoreERP.Web/appsettings.Development.json`; Production supplies `InitialSetup__AccessToken` through deployment secret configuration. Subsequent requests require the temporary session; POST also requires antiforgery validation. Keep HTTPS, rate limiting and setup response security headers. Query-string tokens can appear in browser history and infrastructure/access logs, so this is not as secure as POST-body or header transmission; clean redirects, no-store and Referrer-Policy reduce but cannot eliminate that exposure. Anyone obtaining the token can attempt the first Admin setup while the users table is empty. Do not commit Production secrets; rotate/remove the token after bootstrap.

Add an Application `IInitialAdminSetupWorkflow` contract, implemented by the existing Infrastructure `InitialAdminProvisioner`, for availability and provisioning. The availability query checks `ApplicationDbContext.Users`; the provisioning operation rechecks under its existing transaction and SQL application lock. Do not permit a second user, promote/modify existing users, or alter the hasher, rollback, conflict, or password-policy protections. The Web controller handles only MVC validation, safe messages, and redirects. Add the English accessible form and display a safe success notice on Login.

Build-only and DB-free tests verify gate behavior, setup eligibility workflow mapping, validation, message safety, non-echo of credentials, and antiforgery rejection. Do not execute SQL-backed tests without separate approval for the exact target. Needed SQL scenarios are existing-user rejection, successful first Admin creation, concurrent submissions, and rollback/retry. No Seed, real account, database, or migration action is authorized by this amendment.
