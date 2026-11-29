# AUTH-001 Phase 1 — Identity Foundation Tasks

**Status:** Proposed task breakdown for the approved implementation plan  
**Source of truth:** [AUTH-001 spec](spec.md) and [AUTH-001 Phase 1 implementation plan](plan.md)  
**Execution rule:** Complete and review one task at a time, in order. Do not begin a task until its dependencies are accepted. This breakdown does not authorize implementation, migration generation, or database changes by itself.

## Phase boundary

These tasks cover AUTH-001 Phase 1 Identity Foundation only. They do not implement Login/Logout workflows or UI, employee account-management screens or workflows, the AUTH-002 initial Admin Seed, or audit storage/retention. The initial Admin remains exactly Username `Admin` / Password `Admin`; its one-account password exception remains owned by AUTH-002 and must not weaken global Identity options or validators. Do not add a first-login gate or any custom `ApplicationUser` property beyond `IsActive`.

## Ordered task checklist

- [ ] AUTH-001-P1-T01 — Configure Identity password and lockout options
- [ ] AUTH-001-P1-T02 — Compose Identity Security Stamp cookie validation
- [ ] AUTH-001-P1-T03 — Enforce current `IsActive` on protected requests
- [ ] AUTH-001-P1-T04 — Configure one-hour inactivity and non-persistent ticket behavior
- [ ] AUTH-001-P1-T05 — Verify authentication foundation and cookie behavior
- [ ] AUTH-001-P1-T06 — Generate and review the Identity migration
- [ ] AUTH-001-P1-T07 — Apply the reviewed migration to an approved isolated database
- [ ] AUTH-001-P1-T08 — Complete Phase 1 build and acceptance verification

---

## AUTH-001-P1-T01 — Configure Identity password and lockout options

**Objective and scope**  
Update the existing Infrastructure Identity registration to explicitly configure only the approved global password policy and lockout options, and register the Identity sign-in/security-stamp services needed by the Web cookie pipeline. Preserve existing EF Core, SQL Server, Identity stores, roles, and connection configuration.

**Dependencies**  
None. Confirm the current Infrastructure implementation and approved spec/plan before editing.

**Expected files**
- Modify `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
- No other files in this task.

**Implementation steps**
1. Keep the existing `ApplicationUser`, `ApplicationDbContext`, SQL Server registration, EF stores, and `Admin` role support unchanged.
2. Configure `RequiredLength = 12`, uppercase/lowercase/digit requirements enabled, `RequireNonAlphanumeric = false`, and `RequiredUniqueChars = 0` explicitly.
3. Configure lockout at 5 consecutive failed attempts and 15 minutes.
4. Add the Identity `SignInManager` and Security Stamp validator services through the existing IdentityBuilder as required by the approved plan; do not switch to a different architecture or add token providers/packages without a demonstrated in-scope need.
5. Do not implement Login or failed-attempt handling here. The future Login workflow must opt password failures into lockout, e.g. use the appropriate `SignInManager` API with `lockoutOnFailure: true`.
6. Do not add a global password exception for `Admin`; do not change password validators to accept it.

**Acceptance criteria**
- The global Identity options exactly match the approved 12-character, uppercase, lowercase, digit policy; special characters remain optional and unique-character requirement is zero.
- Lockout options are five failed attempts and a 15-minute duration.
- `ApplicationUser` still has only `IsActive` as a custom property; no Employee role, Seed, Login, or password-change status is added.
- Infrastructure continues to own Identity registration, persistence, SQL Server configuration, and Identity password/lockout options.

**Required tests and verification**
- Build the Infrastructure project.
- In the existing integration test suite (added in T05), assert every password and lockout option value exactly and resolve `SignInManager<ApplicationUser>` and `ISecurityStampValidator` from DI.
- Review the diff for no change to global password validators or packages.

---

## AUTH-001-P1-T02 — Compose Identity Security Stamp cookie validation

**Objective and scope**  
Add the Web application-cookie event integration that preserves ASP.NET Core Identity 10.0.15 Security Stamp validation while allowing the approved custom account-state check to run afterward. This task does not change the framework validation interval or reproduce its validation algorithm.

**Dependencies**  
AUTH-001-P1-T01.

**Expected files**
- Create `src/ClothingStoreERP.Web/Authentication/ActiveUserCookieEvents.cs`
- Modify `src/ClothingStoreERP.Web/Program.cs`

**Implementation steps**
1. Implement a scoped cookie-events type for the Identity application cookie.
2. Configure the application cookie to resolve that type through `EventsType`; do not assume setting `EventsType` composes prior event delegates.
3. In `ValidatePrincipal`, explicitly await `SecurityStampValidator.ValidatePrincipalAsync(context)` before any custom `IsActive` validation.
4. Check `context.Principal` after the helper returns. If the framework rejected the principal, stop: do not run the custom status check or request ticket renewal.
5. Do not duplicate stamp comparison, principal refresh, or sign-out behavior. Preserve the framework's default 30-minute `SecurityStampValidatorOptions.ValidationInterval` and its normal behavior.
6. Preserve any framework-requested principal replacement/renewal when validation succeeds.

**Acceptance criteria**
- A stale/invalid stamp is rejected by Identity before a custom active-state result can authorize that request.
- The implementation uses Identity's validator and default interval; it introduces no custom interval or duplicate stamp validator.
- The Web layer owns cookie configuration and events; Infrastructure does not own cookie-event registration.

**Required tests and verification**
- Build Web.
- T05 must verify validator resolution, default interval, principal refresh/rejection, and that the custom `IsActive` query is not reached after stamp rejection.
- Verify exact Identity 10.0.15 behavior against the package source as part of implementation review; do not treat successful compilation alone as proof.

---

## AUTH-001-P1-T03 — Enforce current `IsActive` on protected requests

**Objective and scope**  
Extend the cookie event so every authenticated protected request reads the current `IsActive` value from the shared database, without caching. Reject and invalidate the cookie for inactive/missing users and fail closed if the lookup cannot complete. Public authenticated requests still receive ticket renewal under T04 but do not replace the required protected-resource check.

**Dependencies**  
AUTH-001-P1-T02.

**Expected files**
- Modify `src/ClothingStoreERP.Web/Authentication/ActiveUserCookieEvents.cs`
- No new application/domain abstraction or package is planned.

**Implementation steps**
1. Detect whether routing selected an authenticated protected endpoint; exclude endpoints marked `AllowAnonymous` from the account-state check.
2. After Security Stamp validation accepts the principal, obtain the user ID from the accepted principal and query `ApplicationDbContext.Users` directly for current `IsActive`.
3. Do not use an `IsActive` claim as current state, cache the result, or rely on periodic Security Stamp validation for deactivation.
4. If the user is missing or inactive, reject the principal and sign out the Identity application scheme so the response invalidates the cookie.
5. If the database read throws or is unavailable, fail closed: do not authorize the request, reject/sign out the principal, and log a diagnostic without credentials or tokens.
6. Do not renew a ticket if either Security Stamp or active-state validation rejects the principal.

**Acceptance criteria**
- Every authenticated protected request checks the shared database directly; the next protected request after deactivation is rejected on any application instance sharing that database.
- An inactive or missing account's cookie is invalidated. A failed lookup never treats the account as active.
- A request already in progress when a deactivation commits is not promised retroactive cancellation; the next protected request is denied.
- No custom user property is added. Employee account creation/default activation is outside this phase; AUTH-002's bootstrap Admin active state remains defined by AUTH-002.

**Required tests and verification**
- T05 must verify active, inactive, missing-user, and database-failure outcomes, cookie deletion, no caching, and cross-instance behavior.
- Use an explicitly isolated SQL Server test target; configure compatible shared Data Protection keys/application name for cross-instance cookie tests.

---

## AUTH-001-P1-T04 — Configure one-hour inactivity and non-persistent ticket behavior

**Objective and scope**  
Configure one-hour ticket lifetime and sliding expiration, and ensure authenticated activity renews the ticket, including authenticated activity on public endpoints. Establish a test-only sign-in mechanism for exercising non-persistent tickets; do not add Login UI or endpoint behavior.

**Dependencies**  
AUTH-001-P1-T02 and AUTH-001-P1-T03.

**Expected files**
- Modify `src/ClothingStoreERP.Web/Program.cs`
- Modify `src/ClothingStoreERP.Web/Authentication/ActiveUserCookieEvents.cs`
- Modify `tests/ClothingStoreERP.IntegrationTests/Authentication/IdentityFoundationTests.cs` for test-only sign-in support only; detailed assertions are in T05.

**Implementation steps**
1. Configure the application cookie's ticket lifetime to one hour and enable sliding expiration.
2. In the composed cookie event, renew each successfully authenticated ticket on authenticated activity, including activity on public endpoints. Preserve Identity's Security Stamp principal-refresh behavior and never renew after a rejected principal.
3. Do not configure a nonexistent general `CookieAuthenticationOptions.IsPersistent` property. Ticket persistence is set through `AuthenticationProperties` when signing in.
4. In test-only sign-in support, explicitly set `AuthenticationProperties.IsPersistent = false`. Do not add production Login behavior or a Remember Me control.
5. Keep secure/HttpOnly cookie settings and current middleware ordering. Do not change the approved one-hour timeout.

**Acceptance criteria**
- The server-side ticket expires after one hour without authenticated activity and is renewed from authenticated activity before that deadline.
- Authenticated public activity may renew the ticket, but it does not skip or defer the `IsActive` lookup on the next protected request.
- Test-only sign-in tickets are non-persistent; the future Login implementation must explicitly set `IsPersistent = false` and provide no Remember Me option.
- No Login, Logout, or UI implementation is introduced.

**Required tests and verification**
- T05 uses a controlled test clock to prove renewal and server-side expiry separately from browser cookie persistence attributes.
- Verify `IsPersistent = false` produces browser-session cookie behavior, but do not treat absence of an `Expires` attribute alone as proof that inactivity is enforced.

---

## AUTH-001-P1-T05 — Verify authentication foundation and cookie behavior

**Objective and scope**  
Extend the existing integration suite to prove the foundation's Identity configuration, real cookie pipeline, Security Stamp behavior, inactivity policy, and protected-request `IsActive` enforcement. Keep tests focused on Phase 1, using the existing xUnit and `WebApplicationFactory` dependencies.

**Dependencies**  
AUTH-001-P1-T01 through AUTH-001-P1-T04. Database-backed scenarios require an explicitly configured isolated SQL Server; cross-instance scenarios additionally require shared Data Protection configuration.

**Expected files**
- Modify `tests/ClothingStoreERP.IntegrationTests/Authentication/IdentityFoundationTests.cs`
- No packages or test-provider packages unless a concrete need is demonstrated and approved separately.

**Implementation steps**
1. Preserve existing Identity registration, model, Admin policy, antiforgery, middleware, and public-route tests.
2. Add real Identity application-cookie sign-in/request coverage; do not use only the existing header authentication handler for cookie scenarios.
3. Test exact password and lockout option values, Identity sign-in/security-stamp service resolution, and the sole `IsActive` custom user property.
4. Test Security Stamp validation at its default 30-minute interval, successful principal refresh, rejection of stale stamps, and ordering before the active-state check.
5. Test `IsPersistent = false` browser-session cookie behavior and independently test server-side ticket lifetime/renewal/expiration with controlled time.
6. Test authenticated activity on protected and public endpoints renews the ticket.
7. Test the sequence: sign in with active user → authenticated public request renews ticket → set persisted `IsActive = false` → next protected request rejects and expires cookie. Verify public renewal does not bypass the protected check.
8. Test missing users and database lookup exceptions fail closed, and verify diagnostics contain no credentials/tokens.
9. Test two app instances sharing the database: deactivation through one is observed on the next protected request through the other.
10. Test anonymous challenge, authenticated non-Admin denial, active Admin authorization, antiforgery rejection, and authentication-before-authorization ordering.

**Acceptance criteria**
- Tests demonstrate exact required configuration and runtime behavior; option assertions alone are not considered proof of session inactivity behavior.
- No test requires Login UI, Seed, employee management, public registration, an Employee role, or a new package.
- Cross-instance tests prove cookie readability with shared Data Protection keys and direct shared-database state.

**Required tests and verification**
- Run the targeted integration test class/project against the approved isolated SQL Server configuration.
- Run applicable Infrastructure/Web builds.
- Record any unavailable test environment explicitly; do not claim database or cross-instance behavior passed without executing those tests.

---

## AUTH-001-P1-T06 — Generate and review the Identity migration

**Objective and scope**  
After implementation changes and tests are reviewed, generate the initial Identity migration and inspect the generated schema. This is a separate, controlled repository task; it does not apply the migration to any database.

**Dependencies**  
AUTH-001-P1-T01 through AUTH-001-P1-T05 accepted; an explicitly configured migration design-time connection/configuration is available. Obtain the approval required by the implementation plan before generation.

**Expected files**
- Create generated files under `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/`, including a timestamped initial migration and the `ApplicationDbContextModelSnapshot.cs` (names determined by the approved EF command).
- No other project, package, configuration, or database changes.

**Implementation steps**
1. Confirm the Infrastructure project as migration target and Web as startup project, and identify the intended isolated design-time configuration.
2. Generate the initial EF migration only after the Identity model is stable and after explicit approval.
3. Review migration and snapshot for standard Identity schema plus only the approved custom `ApplicationUser.IsActive` property.
4. Confirm no `MustChangePassword`, extra role, audit entity, unrelated table, secret, or unintended schema change is present.
5. Do not call `Database.Migrate()` from Web startup and do not apply the migration in this task.

**Acceptance criteria**
- Generated schema matches the approved Identity model and migration review is recorded.
- No database has been updated and Web startup remains free of automatic migration behavior.

**Required tests and verification**
- Build the affected projects and run the model/migration verification tests against an isolated test configuration as appropriate.
- Inspect the migration diff; stop and correct/review unexpected schema changes before any database application.

---

## AUTH-001-P1-T07 — Apply the reviewed migration to an approved isolated database

**Objective and scope**  
Apply the already reviewed initial migration only to an explicitly identified, approved local/test database. Database application is distinct from migration generation and is never part of routine Web startup.

**Dependencies**  
AUTH-001-P1-T06 accepted; written confirmation of the exact isolated target and approval to apply it; verified backup/disposable-database handling appropriate to that target.

**Expected files**
- No repository files expected to change.
- External resource: only the specifically approved isolated local/test SQL Server database.
- Do not apply to production or an unspecified/current business database.

**Implementation steps**
1. Independently verify the target server/database identity and the reviewed migration set immediately before execution.
2. Apply the migration using the approved explicit EF/database deployment command; do not add automatic startup migration logic.
3. Verify the resulting Identity tables and `IsActive` column against the reviewed migration.
4. Record the target classification, command/tool, result, and any rollback/cleanup outcome without recording credentials.

**Acceptance criteria**
- Only the approved isolated local/test database is changed.
- The schema matches the reviewed migration and no account, Seed, Login, or business data is created.
- No production/deployment migration application occurs under this task.

**Required tests and verification**
- Run schema/model integration checks against that isolated database.
- If target identity or authorization is uncertain, stop without applying the migration and request clarification.

---

## AUTH-001-P1-T08 — Complete Phase 1 build and acceptance verification

**Objective and scope**  
Perform a final, bounded Phase 1 verification pass and report what is complete versus deferred. This task does not expand Phase 1 into the full AUTH-001 feature.

**Dependencies**  
AUTH-001-P1-T01 through AUTH-001-P1-T06 accepted. T07 is required only when database application has separately been approved; otherwise confirm that no database was changed.

**Expected files**
- No source files expected beyond those listed in completed tasks.
- Update this task checklist/status only if the workflow requires a progress record; do not alter approved requirements in `spec.md` or `plan.md` without a separately reviewed requirements change.

**Implementation steps**
1. Build Infrastructure and Web, then the full solution if targeted builds pass.
2. Run focused unit/integration suites and confirm database-backed scenarios used only the isolated approved target.
3. Review final diff for unintended source, project, package, configuration, migration, or database changes.
4. Verify no public registration, Employee role, employee authentication, Login/Logout UI, employee-management UI, Seed, forced first-login password change, or extra user property was added.
5. Report test results and environment limitations accurately. Mark Phase 1 only as foundation-complete; do not claim all AUTH-001 requirements are implemented.

**Acceptance criteria**
- Approved Phase 1 foundation behavior builds and its executed tests pass, or remaining failures/blocked tests are explicitly reported.
- Login/Logout, AUTH-002 Seed, employee account workflows, and audit/retention remain deferred to their approved plans/tasks.
- No implementation is considered complete based solely on migration generation or option-value assertions.

**Required tests and verification**
- Build Infrastructure, Web, and solution.
- Run relevant unit and integration test suites.
- Confirm final changes and any database activity against the task's approved scope.

---

## Implementation verification points

Track these as bounded checks inside the dependent tasks; they are not reasons to extend planning indefinitely:

- **Security Stamp clock interaction:** Identity 10.0.15 uses `Properties.IssuedUtc` for its default 30-minute interval, while cookie renewal advances `IssuedUtc`. Verify the approved plan's separate stamp-reference approach against framework source and a controlled-clock test. If it cannot preserve the framework validator's default cadence and behavior, stop that implementation task for a focused technical review; do not change the interval or replace the validator silently.
- **Bootstrap password exception:** belongs only to AUTH-002. Verify the proposed hasher plus user-only creation path against Identity 10.0.15, including required user validation, persistence, role creation/assignment, and proof that only password validation is bypassed for the single bootstrap account. No AUTH-001 task implements Seed or changes global validators.
- **Database and cross-instance tests:** require isolated SQL Server and shared Data Protection keys/application name. Do not substitute production/development business data or claim unexecuted coverage.
- **Employee initial `IsActive`:** unspecified in AUTH-001 and outside Phase 1. Do not introduce a default while performing these tasks.
