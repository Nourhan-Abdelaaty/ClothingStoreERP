# AUTH-002 — Initial Admin Provisioning Tasks

**Status:** Approved — AUTH-002 implementation and tests accepted by the Product Owner; T01–T07 complete.  
**Source of truth:** [AUTH-002 specification](spec.md) and [AUTH-002 implementation plan](plan.md).  
**Execution record:** Tasks were completed in order and accepted. This approval does not authorize Seed execution or creation of the actual bootstrap Admin; those require a separate explicit authorization.

## Boundary and completed dependencies

This breakdown covers explicit Seed execution and the initial Admin provisioning operation only. AUTH-001 Phase 1 has already been implemented, built, tested, and its reviewed `IdentityFoundationInitial` migration applied to the approved isolated test database. Preserve its global password policy, 5-attempt/15-minute lockout, Security Stamp behavior, one-hour sliding/non-persistent cookie behavior, and uncached `IsActive` enforcement. Do not regenerate or modify its migration, reimplement account-state validation, add an `ActiveUserSessionValidator`, duplicate `IsActive` checking, or add completed AUTH-001 work as new implementation tasks.

The final Seed workflow selects Web `appsettings.Development.json` for `ASPNETCORE_ENVIRONMENT=Development` and Web `appsettings.json` for `Production` (default when unset), with no cross-environment fallback. The operator enters the username and masked password/confirmation, verifies the displayed target, and confirms creation. The password may bypass global password validators only during initial provisioning; global Identity policy remains unchanged for all other account operations. No email is prescribed and no first-login password change is required. Do not run Seed or migrations automatically from Web startup. SQL Server integration tests retain their explicit isolated-target validation.

## Ordered task checklist

- [x] AUTH-002-T01 — Add Seed executable and define its configuration contract
- [x] AUTH-002-T02 — Verify the narrow password-provisioning mechanism against Identity 10.0.15
- [x] AUTH-002-T03 — Implement transactional, idempotent InitialAdminProvisioner
- [x] AUTH-002-T04 — Add cross-process SQL Server concurrency protection
- [x] AUTH-002-T05 — Implement explicit Seed execution and safe outcomes
- [x] AUTH-002-T06 — Add unit and SQL Server integration tests (unit and approved SQL Server test runs passed)
- [x] AUTH-002-T07 — Complete build, migration-state verification, and acceptance review (Product Owner approved)
- [x] AUTH-002-T08 — Add HTTPS query-token setup session, web setup page, and DB-free tests

---

## AUTH-002-T01 — Add Seed executable and define its configuration contract

**Dependencies**  
AUTH-001 Phase 1 completed. AUTH-002 plan and finalized product decisions reviewed.

**Expected files**
- Modify `ClothingStoreERP.sln`.
- Create `src/ClothingStoreERP.Seed/ClothingStoreERP.Seed.csproj`.
- Create `src/ClothingStoreERP.Seed/Program.cs` for the Seed host/configuration boundary; execution behavior is completed in T05.
- Create or modify only the minimal Seed-specific configuration type/file if needed; avoid extra configuration layers without a concrete need.

**Implementation steps**
1. Add a .NET 10 executable project referencing Infrastructure and the ASP.NET Core shared framework for configuration/DI APIs; do not add a NuGet package without a demonstrated requirement.
2. Define the configuration contract: `ASPNETCORE_ENVIRONMENT` selects the matching Web appsettings file, which supplies `ConnectionStrings:DefaultConnection`. Do not read connection strings from environment variables or fall back between environment files.
3. Collect the Admin username interactively and collect/confirm the password with masked console input. Do not read credentials from settings, command-line arguments, URLs, defaults, logs, or output; do not apply global password-complexity validation to the bootstrap password.
4. Keep Seed invocation separate from Web startup; add no hosted service, startup callback, public endpoint, or migration invocation.
5. Keep real credentials and sensitive connection values out of source, committed settings, test output, and documentation examples; protect deployed appsettings files with appropriate server permissions.

**Acceptance criteria**
- The Seed project builds and is independently invokable; the Web project does not reference or start it.
- The Development and Production appsettings selection is explicit; missing selected configuration is rejected, and Production never loads Development settings.
- Credentials are collected interactively and masked; the exact environment/configuration contract is documented without recording secret values.

**Required tests and verification**
- Build the Seed project and confirm solution registration.
- T06 must test absent, empty, incorrect, and valid bootstrap inputs and verify that no provisioning call occurs for invalid input.
- Inspect startup wiring to confirm Web does not execute Seed or apply migrations.

**Approval gate — security/configuration:** Before using Seed against a real target, verify the deployed appsettings file and target, confirm appropriate server permissions, and obtain explicit authorization for the exact database operation. This gate does not authorize Seed execution or database changes.

---

## AUTH-002-T02 — Verify the narrow password-provisioning mechanism against Identity 10.0.15

**Dependencies**  
AUTH-002-T01.

**Expected files**
- No production source-file changes are required for this verification task. Review the installed Identity 10.0.15 APIs and record the confirmed approach in implementation/review evidence; executable behavioral tests are added in T06.

**Implementation steps**
1. Inspect the installed ASP.NET Core Identity 10.0.15 `UserManager`, user-store, and `IPasswordHasher<ApplicationUser>` behavior relevant to creating a user without invoking global password validation.
2. Use the narrowest Identity-supported path that still uses the registered hasher, normal user validation, and the configured EF store; Identity 10.0.15's `UserManager.CreateAsync(user)` stores a precomputed password hash without invoking password validators. Do not introduce a reusable “skip password validation” switch.
3. Confirm the standard verifier accepts the resulting hash for the bootstrap account and that ordinary account/password flows continue to run the unchanged global validators.
4. Record the selected API path and its invariants for T03/T06. If those invariants cannot be preserved, stop before implementation and request a security design review; do not relax global options or validators.

**Acceptance criteria**
- The chosen path is verified against the repository's Identity 10.0.15 dependency, not assumed from another version.
- Only the dedicated initial provisioning operation bypasses global password validators for the externally configured bootstrap password; its hash uses the registered Identity hasher.
- Global password options/validators and standard Identity verification remain unchanged.

**Required tests and verification**
- T06 proves the configured bootstrap password hash verifies through Identity even when it fails global complexity rules, while ordinary password-bearing account creation rejects that weak test password and accepts a valid normal-policy password.
- Review the test and implementation for absence of a global validator override, weakened options, plaintext persistence, or a forced password-change gate.

**Approval gate — security:** The narrow API choice must pass security review before T03 is accepted. If no approach preserves the stated Identity/global-policy invariants, pause and seek technical security review rather than changing the approved policy.

---

## AUTH-002-T03 — Implement transactional, idempotent InitialAdminProvisioner

**Dependencies**  
AUTH-002-T01 and AUTH-002-T02.

**Expected files**
- Create `src/ClothingStoreERP.Infrastructure/Identity/InitialAdminProvisioner.cs`.
- Modify `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` only to register the scoped provisioner; preserve completed Identity policy configuration.

**Implementation steps**
1. Implement a focused Infrastructure operation using the existing `ApplicationDbContext`, Identity managers/stores, and configured `IPasswordHasher<ApplicationUser>`.
2. Define explicit outcomes for created, safe no-op, conflict, and failure without credential-bearing messages.
3. In a single database transaction, determine whether any account already has the `Admin` role and whether the configured bootstrap username is occupied. Treat role membership—not a matching username alone—as an existing Admin.
4. If any Admin already exists, return a safe no-op without changing its password, active status, username, or roles. If a non-Admin occupies the configured username, return conflict without promoting or mutating that account.
5. Reuse the `Admin` role if present; otherwise create only that role. When no Admin exists and the configured username is free, create one active account and assign it to the role.
6. Use only the T02-approved password path. Commit after role, user, and membership operations all succeed; roll back and surface safe failure on any unsuccessful Identity/database operation.
7. Do not use database InMemory provider assumptions, add custom user properties, modify `IsActive` outside this provisioning operation, or make retries reset credentials/status.

**Acceptance criteria**
- A single operation either provisions the active Admin with role membership or leaves no partial role/user/membership state.
- Repeated calls do not change existing account state or password; existing Admin and username-collision states are classified as specified.
- No roles other than `Admin` are created and no email is invented.
- The global Identity password policy and all AUTH-001 services/configuration remain unchanged.

**Required tests and verification**
- T06 covers creation, existing Admin no-op, occupied-username conflict, role reuse, unchanged state/password on rerun, and rollback on each failed Identity step.
- Unit coverage verifies result classification and bootstrap input boundaries without simulating SQL Server transactions.

---

## AUTH-002-T04 — Add cross-process SQL Server concurrency protection

**Dependencies**  
AUTH-002-T03.

**Expected files**
- Modify `src/ClothingStoreERP.Infrastructure/Identity/InitialAdminProvisioner.cs`.
- Add or modify only the SQL Server provisioning integration-test file(s) in T06 if the test implementation is developed alongside the lock.

**Implementation steps**
1. Acquire a stable, target-database-scoped SQL Server exclusive application lock owned by the active transaction before reading provisioning state.
2. Keep the lock and role/user/membership writes within the same SQL transaction; check and handle lock acquisition errors/timeouts explicitly.
3. Ensure transaction disposal/rollback releases the lock on success, Identity failure, database failure, and cancellation.
4. On uniqueness/concurrency failure, roll back and re-read durable state in a fresh transaction/scope; return only a verified no-op or conflict, never success-shaped fallback.
5. Keep SQL-specific coordination isolated to this Infrastructure provisioning operation; do not claim a global Admin invariant against unrelated out-of-scope account-management writers.

**Acceptance criteria**
- Independent Seed processes serialize on SQL Server, and at most one initial Admin is created.
- The losing invocation re-reads durable state and returns a safe no-op/conflict; no partial privilege/account state remains.
- Lock failures/cancellation are surfaced as failures with safe diagnostics, and locks are released through transaction completion.

**Required tests and verification**
- T06 runs two independent service scopes/process-equivalent invocations concurrently against the explicitly isolated SQL Server database and verifies one effective Admin provisioning outcome.
- Exercise lock release and retry behavior after failure/cancellation where the test harness can deterministically do so; do not substitute in-process locking for SQL Server verification.

**Approval gate — database:** Run these tests only after the isolated SQL Server target is explicitly approved and verified not to contain business data. No migration application is part of this task.

---

## AUTH-002-T05 — Implement explicit Seed execution and safe outcomes

**Dependencies**  
AUTH-002-T01, AUTH-002-T03, and AUTH-002-T04.

**Expected files**
- Modify `src/ClothingStoreERP.Seed/Program.cs` and Seed configuration/prompt types.
- Document operator commands in `src/ClothingStoreERP.Seed/README.md`.

**Implementation steps**
1. Detect `ASPNETCORE_ENVIRONMENT` explicitly, locate the Web configuration directory relative to the Seed executable, and load only the corresponding appsettings file and `ConnectionStrings:DefaultConnection`.
2. Display only target SQL Server/database names; require target confirmation, collect username, collect/confirm a masked password, and require final confirmation before calling `InitialAdminProvisioner` exactly once.
3. Map created, safe no-op, conflict, invalid configuration, failure, and cancellation to documented exit codes. Do not run migrations.
4. Never print credentials, hashes, full connection strings, or secret-bearing exception text. Keep cancellation, database, and Identity failures non-successful without broad silent catches.
5. Confirm normal Web startup remains independent of Seed.

**Acceptance criteria**
- Operators explicitly confirm the displayed target, enter credentials through masked prompts, and approve final creation.
- Exit codes and diagnostics distinguish created, safe no-op, conflict, invalid configuration, operational failure, and operator cancellation without leaking secrets.
- Web startup/restart neither provisions accounts nor applies migrations.

**Required tests and verification**
- T06 tests environment/file selection, no Production-to-Development fallback, missing configuration, masked/matching password prompts, target/final cancellation, exit codes, and safe diagnostics. SQL-backed tests require separate target approval.
- Verify no test output/log/exception contains the password, hash, or connection secret.

---

## AUTH-002-T06 — Add unit and SQL Server integration tests

**Status note:** The solution build succeeded and all 15 focused AUTH-002 unit-test cases passed. All 7 AUTH-002 SQL Server integration cases passed against the explicitly approved target, including existing Admin under another username, Admin-role reuse, post-write Identity failures during user creation and role assignment, rollback and retry in fresh scopes, lock release after success/failure, and concurrent provisioning. Unit tests capture the same safe diagnostic writer used by Seed and verify configuration, exception, password, and connection secrets are not emitted. Test-created records were cleaned up in `finally`; pre-existing Identity records were preserved. No Seed execution or migration operation occurred. T06 is complete.

**Dependencies**
AUTH-002-T01 through AUTH-002-T05.

**Expected files**
- Create `tests/ClothingStoreERP.UnitTests/Authentication/InitialAdminProvisionerTests.cs` and modify `tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj` only if an Infrastructure reference is required.
- Create `tests/ClothingStoreERP.IntegrationTests/Authentication/InitialAdminProvisioningTests.cs`.
- Modify `tests/ClothingStoreERP.IntegrationTests/ClothingStoreERP.IntegrationTests.csproj` only if a direct Seed/Infrastructure reference is required.
- Reuse the existing `IdentityFoundationTests.cs`, `IdentityWebApplicationFactory`, and `SqlServerFact` patterns; do not duplicate completed AUTH-001 tests or rewrite unrelated tests.

**Implementation steps**
1. Add unit tests for required/invalid configuration, externally configurable bootstrap identity/password acceptance, outcome classification, narrow exception scope, unchanged global Identity options, and safe diagnostics.
2. Add SQL Server integration coverage for first-run creation, active state/role/membership, hash verification, role reuse, no email requirement, no-op reruns without state/password mutation, existing Admin, username conflict, and rollback on each partial-operation failure.
3. Add simultaneous independent invocation tests for transaction-owned SQL application locking, at-most-one Admin, durable-state re-read, and lock release on error/cancellation where deterministic.
4. Verify the Seed command returns safe exit outcomes for invalid input, wrong/missing target, missing schema/database failure, conflict, and cancellation; ensure Web host startup/restart does not seed or migrate.
5. Preserve the existing SQL target validation: resolve the approved connection from `AUTH_FOUNDATION_TEST_CONNECTION`, `ConnectionStrings__DefaultConnection`, or the existing Web `ConnectionStrings:DefaultConnection`, then require the exact isolated localhost database with Integrated Security; never silently use an unvalidated target.
6. Keep AUTH-001 regression validation to the existing tests for password policy, lockout, cookie lifetime/persistence, Security Stamp, `IsActive`, and antiforgery; do not recreate or duplicate its implementation.

**Acceptance criteria**
- Unit tests cover deterministic validation/outcome boundaries; SQL Server tests exercise actual SQL transaction and application-lock behavior.
- All provisioning failure/rerun/concurrency assertions verify persisted state, not only mock call counts.
- Tests contain no real credentials/connection values, never log secrets, and require an approved isolated database for SQL Server scenarios.

**Required tests and verification**
- Run the focused UnitTests and IntegrationTests suites, including SQL Server-only tests with the approved isolated test connection configured.
- Confirm no provisioning test applies a migration to any unapproved database; verify migration state before running.

**Approval gate — database:** Before running SQL Server integration tests, explicitly approve the isolated target, verify its identity, and confirm the existing reviewed migration is applied. Test setup may not target ordinary development or production data.

---

## AUTH-002-T07 — Complete build, migration-state verification, and acceptance review

**Status note:** T07 acceptance completed. The solution build succeeded; all 15 focused AUTH-002 unit-test cases and all 7 AUTH-002 SQL Server integration cases passed, with 0 failures and 0 skips in the final integration run. A read-only query against `localhost / ClothingStoreERP_IdentityFoundation_Test` verified `dbo.__EFMigrationsHistory` contains `20261128205347_IdentityFoundationInitial` with ProductVersion `10.0.15`. Tests verify externally configurable bootstrap values, expected exit-code/diagnostic mappings, captured secret-safe configuration/failure console output, unchanged global password policy, existing Admin preservation, role reuse, atomic rollback after user-create and role-assignment failures, retry success, and lock release after success and failure. Source review confirms Seed is separate from Web startup and no duplicate active-user validator exists. No Seed was executed; no migration was generated, modified, or applied; no database mutation was performed except test-owned records, all cleaned up in `finally`. T07 is complete.

**Dependencies**
AUTH-002-T01 through AUTH-002-T06.

**Expected files**
- No implementation files expected; update this task checklist or AUTH-002 plan status only after verification is complete and review has accepted the results.

**Implementation steps**
1. Build the Seed project and all affected Infrastructure, Web, and test projects; run the focused unit and integration test suites from T06.
2. Verify migration state read-only against the specifically approved isolated SQL Server target. Confirm the existing reviewed `IdentityFoundationInitial` migration is present/applied; do not scaffold, regenerate, modify, or apply a migration.
3. Review the final change set for scope, secret leakage, absence of Web startup seeding, absence of duplicate active-user validation, and unchanged finalized Product Owner decisions.
4. Confirm acceptance criteria in this breakdown and plan have evidence; report any skipped SQL Server test or unresolved build/test failure accurately.
5. Mark AUTH-002 implementation status complete only after actual build/test/database-state verification; do not claim unrun checks.

**Acceptance criteria**
- All affected projects build and relevant tests pass; SQL Server results are from the approved isolated target.
- Migration state is verified without database mutation and no migration artifacts are recreated.
- Only approved AUTH-002 Seed/provisioning/test files changed; AUTH-001 behavior and Product Owner decisions are preserved.
- Operator outcomes and security diagnostics are reviewed and contain no secrets.

**Required tests and verification**
- Build solution or all affected projects and run the focused UnitTests/IntegrationTests selectors.
- Read-only migration-state verification against the approved isolated test database.
- Final diff/scope review and explicit record of skipped tests or unresolved failures.

---

## AUTH-002-T08 — Add the web-based initial setup page

**Status:** Implemented and verified with DB-free tests/build. SQL-backed scenarios below remain explicitly unrun and require approval for an exact database target.

**Dependencies**
AUTH-002-T01 through AUTH-002-T07 and the approved HTTPS query-token/session decision.

**Implementation steps**
1. Add the Application workflow contract and expose availability through the existing Infrastructure `InitialAdminProvisioner`; keep all database and provisioning logic out of controllers.
2. Add the `/seed` MVC form with no HTTP Basic Authentication or setup username/password. Accept `?token=` only on HTTPS GET; compare to `InitialSetup:AccessToken` in constant time, create a five-minute Secure/HttpOnly/SameSite=Strict session, then redirect to clean `/seed`. Require that session on later requests and antiforgery on POST. Keep rate limiting and setup security headers. Document that query tokens can appear in browser history and infrastructure logs and are less secure than POST/header transport; clean redirects and referrer/no-store headers mitigate but cannot erase the initial URL. Do not add navigation links or automatic launch behavior.
3. Query the actual Identity users table for GET eligibility and recheck under the existing transaction/application lock during provisioning. Any user blocks initial setup; do not modify/promote accounts or create a second Admin.
4. Use server-side username/password/confirmation validation, password masking, antiforgery validation, safe generic failures, no-store responses, and a safe Login success notice. Never log or render passwords or sensitive diagnostics.
5. Keep the standalone Seed project available and preserve its explicit invocation contract. Do not run it, create an Admin, access a database, or generate/apply migrations.

**Required DB-free tests**
- Empty-state availability renders the form; users-exist state hides it and displays the exact unavailable message.
- Password confirmation and field validation do not echo submitted password values.
- Safe success redirect/message and generic failure response contain no plaintext password or sensitive details.
- A POST without an antiforgery token is rejected before the provisioning workflow runs.
- Valid query tokens establish the short-lived setup session and redirect to clean `/seed`; invalid/missing tokens are rejected without a Basic challenge; HTTPS is mandatory, and session expiry and subsequent GET/POST authorization are verified.

**SQL-backed integration tests to add/run only after exact-target approval**
- Existing user prevents provisioning and no user or role state is changed.
- Successful first Admin creation yields one active Admin with a hashed password and role membership.
- Concurrent requests create at most one initial Admin.
- Failures roll back role/user/membership state and a later retry can succeed.

**Approval gate — database:** Do not run those SQL-backed tests until the Product Owner approves the exact isolated SQL Server target. This task does not authorize Seed execution, actual Admin creation, database access, or migrations.
