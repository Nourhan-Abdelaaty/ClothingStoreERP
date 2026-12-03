# AUTH-003 — Login and Logout UI Tasks

**Status:** Approved  
**Source of truth:** [AUTH-003 approved specification](spec.md) and [AUTH-003 implementation plan](plan.md)  
**Execution rule:** Execute one task at a time in order during one continuous implementation run. Do not stop for confirmation between ordinary implementation tasks. Stop at an explicit approval gate or when an approved requirement cannot be met safely. Database-backed integration tests that write Identity fixtures require explicit Product Owner approval of the exact test database target. This approval does not authorize schema changes, migration generation/application, Seed execution, or bootstrap Admin creation.

## Feature boundary

Implement only the approved AUTH-003 Login and Logout UI/workflows. Preserve AUTH-001 Identity policy/configuration and the separate AUTH-002 provisioning workflow. The AUTH-002 `/seed` page uses an HTTPS query-token exchange and temporary setup session, not HTTP Basic or Identity authentication; it is not linked from authentication navigation and is not part of AUTH-003. Login performs no provisioning. Authentication verifies identity through existing Identity services; authorization remains separate and protected application functionality continues to require `AdminOnly`. Do not add registration, password reset/change, account provisioning to AUTH-003, an Employee role, new auth mechanisms, schema changes, or a first-login password gate.

Approved decisions to preserve: Username-or-Email plus Password; only active Admin users may authenticate; non-Admin and employee accounts never receive authenticated sessions; `Home/Index` default after login; dedicated Access Denied page with HTTP 403; POST Logout redirects to Login; Arabic/English UI governed by LOC-001; WCAG 2.2 Level AA in both cultures; existing 5-attempt/15-minute lockout, non-persistent cookie, one-hour sliding session, and secure cookie requirements. Admin membership is authentication eligibility; `AdminOnly` independently protects restricted resources.

## Ordered task checklist

- [x] AUTH-003-T01 — Add application authentication workflow and Identity adapter
- [x] AUTH-003-T02 — Add MVC Login model and endpoints
- [x] AUTH-003-T03 — Implement accessible Login UI and authentication navigation
- [ ] AUTH-003-T04 — Implement antiforgery-protected Logout
- [x] AUTH-003-T05 — Implement dedicated HTTP 403 Access Denied behavior
- [x] AUTH-003-T06 — Add focused Login model unit tests
- [ ] AUTH-003-T07 — Add Identity-backed Login and authorization integration tests
- [ ] AUTH-003-T08 — Verify redirect, logout, antiforgery, and information-disclosure security cases
- [ ] AUTH-003-T09 — Complete WCAG 2.2 AA and responsive review
- [ ] AUTH-003-T10 — Run regression verification and final scope review

Execution note: T01-T07 implementation is present. Current verification passed the solution build (with `UseAppHost=false` because the Web apphost was already running), all 29 unit tests, all 4 AUTH-003 UI integration tests, the targeted root-authorization test, and 12 non-writing Identity foundation regression tests. AUTH-003 SQL-backed fixture tests remain blocked pending Product Owner approval of the exact target. T08-T10 remain open for gated security scenarios, interactive keyboard/assistive-technology and responsive-view checks, and final regression review. A broad IdentityFoundation test run accidentally included its SQL-guarded fixtures because the environment matched that suite's allowlist; database fixture writes/cleanup occurred without AUTH-003 target approval. This is disclosed in the implementation report and does not authorize further SQL tests.

---

## AUTH-003-T01 — Add application authentication workflow and Identity adapter

**Objective and scope**  
Keep Identity orchestration outside MVC controllers while preserving the existing Clean Architecture dependency direction. Add the smallest application contract and Infrastructure adapter needed for Login and Logout.

**Dependencies**  
Approved AUTH-003 specification, plan, and tasks; AUTH-001 Identity services available as completed dependencies. The confirmed AUTH-001 Admin-only authentication eligibility is final and must be enforced by this adapter before cookie issuance.

**Verified policy and implementation finding**  
AUTH-001 `spec.md` explicitly states that only Admin users can authenticate in the current phase, employee accounts cannot authenticate, valid Admin credentials authenticate, and authenticated users without Admin are explicitly rejected. The existing Web `Program.cs` registers the named `AdminOnly` resource authorization policy but does not apply a global fallback policy or implement Login. `ActiveUserCookieEvents` checks `IsActive` only on authenticated protected requests; it does not implement credential sign-in or a sign-in-time active check. Therefore AUTH-003 must verify active status and Admin role membership before issuing a cookie; applying `AdminOnly` to protected resources alone is insufficient to enforce authentication eligibility. Do not perform the Admin membership check during identifier resolution or password verification. After Identity successfully verifies the password, perform the distinct Admin eligibility check before calling the cookie-issuing sign-in API.


**Expected files**
- Create `src/ClothingStoreERP.Application/Authentication/IAuthenticationWorkflow.cs` with a minimal sign-in/sign-out contract and generic result type; no ASP.NET Identity type dependency.
- Create `src/ClothingStoreERP.Infrastructure/Identity/IdentityAuthenticationWorkflow.cs` implementing the contract with existing Identity services.
- Modify `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` only to register the workflow.
- Create `tests/ClothingStoreERP.UnitTests/Authentication/IdentityAuthenticationWorkflowTests.cs` for focused adapter-level tests using existing xUnit and test doubles; no new mocking package.
- No Domain, Web, package, or schema changes in this task.

**Implementation steps**
1. Define a narrow sign-in operation accepting one identifier and password, and a sign-out operation. Do not accept a caller-supplied role, return URL, or persistence/Remember Me option in this contract.
2. Resolve Username through the existing Identity lookup first. If it does not match, normalize the identifier as Email and use fallback only when exactly one account matches; reject ambiguous email matches generically because `RequireUniqueEmail` is not enabled by current configuration. Do not add username/email constraints or alter the Identity schema/options.
3. Use the no-cookie `SignInManager<ApplicationUser>.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)` path to verify the password and apply existing Identity failure tracking. Do not call `PasswordSignInAsync` or another cookie-issuing method at this stage. Map every failed/locked result to a generic unsuccessful outcome.
4. After the password check succeeds, verify the account is active and verify Admin membership using the existing Identity role manager/user manager API. Reject inactive or non-Admin accounts generically without issuing a cookie. A correct-password non-Admin rejection must not increment the invalid-password counter.
5. Only after password, active-account, and Admin-membership checks all succeed, call `SignInManager<ApplicationUser>.SignInAsync` with `AuthenticationProperties.IsPersistent = false`. This is the first cookie-issuing call in the workflow.
6. Keep resource authorization separate: do not check `AdminOnly` as part of credential verification; restricted Web resources continue to enforce `AdminOnly` independently. Do not change Identity options or create a separate failure counter.
7. Register through the existing Infrastructure extension without altering existing Identity store/options configuration.

**Acceptance criteria**
- Application owns only a small Identity-independent workflow contract; Infrastructure owns the Identity adapter; Web controllers need not verify passwords directly.
- Username lookup has precedence; a unique normalized Email match works as fallback, while duplicate Email matches fail generically. Active-account and Admin-membership eligibility are checked before any cookie-issuing call.
- Valid active Admin credentials can produce a session; correct credentials for a non-Admin account are rejected generically with no cookie and no increment to the invalid-password counter.
- Incorrect passwords use Identity's existing failure tracking and lockout; inactive Admin accounts are rejected without a usable session; all failures have generic results.
- Sign-in is non-persistent and all existing Identity/cookie policy configuration remains unchanged; `AdminOnly` independently protects restricted resources.
- No new package, project, database entity, migration, or Domain type is introduced.

**Required verification**
- Build Application and Infrastructure.
- Adapter-level xUnit tests (using focused existing test doubles, without a new mocking package) verify Username-first resolution, unique normalized Email fallback, ambiguous-email rejection, active-account rejection, Admin-membership rejection before sign-in, generic failure mapping, non-persistent sign-in properties, and that role checks occur after password verification rather than during identifier/password checks. A no-database test using the actual `SignInManager.CheckPasswordSignInAsync` implementation verifies that this check emits no authentication cookie.
- Real Identity integration tests in T07 verify actual password checking, correct-password non-Admin rejection without cookie/counter increment, incorrect-password failure tracking and configured lockout, inactive Admin rejection, and valid Admin cookie issuance. Reuse AUTH-001's existing lockout, cookie, protected-request `IsActive`, and `AdminOnly` coverage where it already establishes the same behavior.
- Inspect DI/options diff to confirm Identity settings, stores, and existing `ActiveUserCookieEvents` registration are unchanged apart from workflow registration.
- Do not use database InMemory assumptions.

---

## AUTH-003-T02 — Add MVC Login model and endpoints

**Objective and scope**  
Add conventional MVC Login routes and delegate all authentication work to the Application workflow. Controller responsibilities are limited to HTTP/model binding, validation presentation, and safe redirect handling.

**Dependencies**  
AUTH-003-T01.

**Expected files**
- Create `src/ClothingStoreERP.Web/Models/LoginViewModel.cs`.
- Create `src/ClothingStoreERP.Web/Controllers/AccountController.cs` with Login GET/POST actions; logout and Access Denied actions are added by their dependent tasks.
- Modify `src/ClothingStoreERP.Web/Program.cs` only as required to route unauthenticated cookie challenges to `/Account/Login`; preserve middleware order and all existing cookie options.

**Implementation steps**
1. Provide a required Username-or-Email identifier and required Password property with server-side validation metadata. Do not include Remember Me, registration, reset, or provisioning fields.
2. Make Login accessible to anonymous users. Preserve an optional return destination through the form without putting credentials in a URL.
3. On POST, validate model state and show field-associated errors for missing values. Do not invoke Identity sign-in for invalid model state.
4. Delegate non-empty credentials to the workflow from T01. Render the same generic localized message for all unsuccessful sign-ins in the active `ar-EG` or `en-US` culture under LOC-001. Never repopulate Password or add credential-bearing logging.
5. On successful Admin authentication, use a local URL check before redirecting. Redirect to a safe local return destination when supplied; otherwise redirect to `Home/Index`. The controller does not perform Identity role checks; the delegated Identity workflow enforces Admin authentication eligibility before cookie issuance, and target endpoints independently enforce their authorization policies.
6. Reject external, protocol-relative, malformed, or otherwise unsafe return destinations and use `Home/Index` instead.
7. Keep request handling and redirects consistent with the existing MVC conventions and global antiforgery filter.

**Acceptance criteria**
- `/Account/Login` is anonymously reachable and accepts one identifier plus password.
- Required inputs have server-side field validation; authentication failures are generic and do not disclose user existence, password correctness, active/lockout state, or role.
- Password is not returned in the model/view or written to logs/URLs.
- Successful redirects are local only and default to `Home/Index`.
- The controller does not perform Identity role checks. The Identity adapter checks Admin eligibility only after the no-cookie password check succeeds and before cookie issuance; protected resources remain independently guarded by `AdminOnly`.

**Required verification**
- Build Web.
- Verify challenge route, local-return validation, generic failure rendering, and absence of password retention through focused tests in T06–T08.

---

## AUTH-003-T03 — Implement accessible Login UI and authentication navigation

**Objective and scope**  
Create the Arabic/English Login page and add authentication-dependent navigation to the existing shared layout, using LOC-001 resources and RTL/LTR behavior, with no new registration or recovery surfaces.

**Dependencies**  
AUTH-003-T02.

**Expected files**
- Create `src/ClothingStoreERP.Web/Views/Account/Login.cshtml`.
- Modify `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` narrowly.
- No new CSS framework/package; use existing Bootstrap and site styles where suitable.

**Implementation steps**
1. Render semantic Login form controls with programmatic labels, masked password, clear submit action, and associated field validation.
2. Render generic authentication feedback as an accessible form-level error summary/announcement.
3. Preserve the identifier after validation where safe; never render the submitted password.
4. Show Login link only to anonymous users. Show a Logout POST form/action only to authenticated users (the endpoint is completed in T04). Do not add Sign Up, registration, reset, or Seed links.
5. Keep existing Home/Privacy links and layout behavior; confirm the navigation works with keyboard and at narrow widths.
6. Use LOC-001 resources for all labels, validation, errors, buttons, navigation, and RTL/LTR layout behavior in `ar-EG` and `en-US`.

**Acceptance criteria**
- Login and shared navigation match approved visibility and scope; registration/recovery/provisioning are absent.
- Labels, input types, validation associations, error announcement, focus behavior, localized Arabic/English content, and responsive RTL/LTR navigation meet the approved specifications.
- Password is masked and never redisplayed after a failed POST.
- Existing public navigation and layout are preserved.

**Required verification**
- Build Web and inspect rendered markup through integration coverage in T07/T09.
- Keyboard-check Login and navigation; formal WCAG conformance is completed in T09.

---

## AUTH-003-T04 — Implement antiforgery-protected Logout

**Objective and scope**  
Implement explicit sign-out using the existing Identity cookie scheme and redirect the user to Login.

**Dependencies**  
AUTH-003-T01 and AUTH-003-T03.

**Expected files**
- Modify `src/ClothingStoreERP.Web/Controllers/AccountController.cs` to add Logout POST only.
- No source changes to Identity configuration or cookie event implementation.

**Implementation steps**
1. Expose Logout as an authenticated state-changing POST action; do not add a GET sign-out action.
2. Apply/retain antiforgery protection (the global `AutoValidateAntiforgeryTokenAttribute` is already registered; use an explicit validation attribute if required by local convention).
3. Delegate sign-out to the workflow from T01, invalidating the existing application session/cookie.
4. Redirect to `/Account/Login`; do not accept or forward a logout return URL.
5. Do not modify session lifetime, cookie persistence, or Identity policies.

**Acceptance criteria**
- Authenticated navigation submits Logout by POST with antiforgery token.
- Successful logout invalidates the current application cookie and redirects to Login.
- GET does not sign out; missing/invalid antiforgery token is rejected.
- A subsequent protected request requires authentication again.

**Required verification**
- Build Web and verify POST/GET/antiforgery and cookie invalidation in T07/T08.

---

## AUTH-003-T05 — Implement dedicated HTTP 403 Access Denied behavior

**Objective and scope**  
Render the approved dedicated Access Denied page for authenticated-but-unauthorized requests while preserving the final HTTP 403 and avoiding a Login redirect.

**Dependencies**  
AUTH-003-T02; preserve the existing `AdminOnly` policy and authorization middleware.

**Expected files**
- Modify `src/ClothingStoreERP.Web/Controllers/AccountController.cs` with an anonymous AccessDenied GET/view endpoint.
- Create `src/ClothingStoreERP.Web/Views/Account/AccessDenied.cshtml`.
- Modify `src/ClothingStoreERP.Web/Program.cs` only if a status-code rendering hook is required to serve the page while preserving 403.

**Implementation steps**
1. Add a dedicated Arabic/English Access Denied page using LOC-001 resources and RTL/LTR layout, with no sensitive account/role details.
2. Ensure an anonymous challenge still routes to Login, while an authenticated principal forbidden by `AdminOnly` is not challenged back to Login.
3. Ensure the complete HTTP exchange renders the dedicated page with final status 403. Use a status-code-preserving MVC mechanism; do not replace the 403 with a success status or introduce a redirect loop.
4. Keep authorization server-side and leave the `AdminOnly` policy unchanged.
5. Do not duplicate role checks in the controller. T01's Identity workflow must verify Admin membership after a successful no-cookie password check and before cookie issuance; resource endpoints separately use `AdminOnly`.

**Acceptance criteria**
- Authenticated but unauthorized access to an `AdminOnly` resource returns HTTP 403 and renders the dedicated Access Denied page.
- The response is not converted to HTTP 200 and is not redirected to Login with HTTP 302; it cannot grant resource access.
- Anonymous protected requests still follow the existing Login challenge behavior (HTTP 302 to Login for cookie challenge, preserving only a safe return path).
- The Access Denied endpoint itself is safely renderable and does not leak account/authorization details.
- Existing policy registration and middleware order are unchanged except any minimal 403 rendering integration required.

**Required verification**
- Build Web; T07 must assert final status is exactly 403, Access Denied content is present, response is not 200, no 302/Login `Location` is returned, and anonymous challenge behavior remains intact. Disable automatic redirect following for these assertions.

---

## AUTH-003-T06 — Add focused Login model unit tests

**Objective and scope**  
Add fast xUnit coverage for MVC input validation without duplicating Identity or cookie integration behavior.

**Dependencies**  
AUTH-003-T02.

**Expected files**
- Modify `tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj` only if needed to reference Web for the view model.
- Create `tests/ClothingStoreERP.UnitTests/Authentication/LoginViewModelTests.cs`.

**Implementation steps**
1. Test missing identifier and missing password independently and together using the existing validation mechanism.
2. Verify a non-empty identifier is accepted as one field without requiring both Username and Email.
3. Verify validation results do not contain or echo the submitted password.
4. Keep tests independent of database, Identity stores, new packages, and real credentials.

**Acceptance criteria**
- Unit tests cover required field validation and safe validation output.
- Only a test-project reference necessary to compile the model is added; no production project reference changes occur.
- Unit tests pass using the existing xUnit runner.

**Required verification**
- Run the focused `LoginViewModelTests` after implementation; run the unit-test project in T10.

---

## AUTH-003-T07 — Add Identity-backed Login and authorization integration tests

**Objective and scope**  
Prove the Login and authorization workflows through MVC, configured Identity, and the actual application cookie pipeline.

**Dependencies**  
AUTH-003-T01 through AUTH-003-T05. AUTH-001's Admin-only authentication eligibility is final and must be verified by these tests. **Database approval gate applies before any SQL test setup/write.**

**Expected files**
- Create `tests/ClothingStoreERP.IntegrationTests/Authentication/AuthenticationWorkflowTests.cs` and focused UI/security test files as needed.
- Add an AUTH-003-specific SQL test guard and WebApplicationFactory setup that requires `AUTH003_APPROVED_TEST_CONNECTION`; do not inherit the AUTH-001 test database as an implicit AUTH-003 approval.
- Modify existing WebApplicationFactory/test helpers only when needed to reuse current test-clock, Data Protection, SQL guard, and cleanup patterns.
- No new integration provider/package.

**Approval gate — SQL test target:** Before running any test that writes Identity fixture rows, explicitly verify and obtain approval for the exact isolated SQL Server target. Confirm it is not ordinary development/production data and verify the existing reviewed Identity migration is already applied using a read-only check. If the target or schema cannot be verified, do not write test records and stop for approval. Do not run AUTH-002 Seed or create the actual initial Admin. Test-owned users/role memberships must be uniquely identified and cleaned up in `finally`.

**Implementation steps**
1. Use the real Identity `UserManager`/`SignInManager`, MVC endpoints, and application cookie for Login scenarios; do not use only the header-authentication test handler for these cases.
2. Verify valid active Admin credentials authenticate by Username and Email. Verify a correct-password non-Admin account is rejected with a generic response, receives no authentication cookie, and does not increment its invalid-password counter. Verify Admin membership is checked before cookie issuance and an inactive Admin is rejected without a usable session.
3. Verify incorrect passwords produce generic failures and use the existing configured per-account 5-attempt/15-minute Identity lockout. Reuse AUTH-001's existing option checks rather than duplicating policy assertions.
4. Verify valid Admin tickets are non-persistent and existing one-hour sliding cookie settings remain unchanged; reuse AUTH-001 cookie regression tests rather than duplicating their implementation.
5. Verify anonymous challenge and safe return-path preservation; verify no-safe-return fallback is `Home/Index`.
6. Separately verify an authenticated but unauthorized test principal against an `AdminOnly` resource: final HTTP status is 403, the dedicated Access Denied page is rendered, response is not HTTP 200, no HTTP 302/Login redirect is returned, and the resource is not accessed. Verify an anonymous protected request still receives the Login challenge. Disable client auto-redirects for status/Location assertions.
7. Verify Login POST antiforgery behavior through the existing global `AutoValidateAntiforgeryTokenAttribute`: missing and invalid tokens are rejected (expected HTTP 400), and a valid antiforgery token/cookie lets the POST proceed to normal MVC model/authentication handling. Do not add a separate antiforgery mechanism or change global configuration.
8. Verify test fixtures are isolated and cleaned; avoid persistent database changes, migration execution, Seed, or real credentials.

**Acceptance criteria**
- Real MVC/Identity cookie integration proves Username and Email account resolution and the approved Admin-only authentication eligibility: valid active Admin credentials issue a cookie; correct-password non-Admin and inactive Admin accounts do not; non-Admin rejection does not increment the invalid-password counter.
- Incorrect-password attempts return generic feedback and use the existing Identity 5-attempt/15-minute lockout. No additional failed-attempt counter is used.
- Authentication eligibility and resource authorization are tested separately: Admin membership is mandatory before sign-in; `AdminOnly` independently guards protected resources.
- Authenticated but unauthorized resource access returns HTTP 403, renders the dedicated Access Denied page, is not converted to HTTP 200, and is not redirected to Login with HTTP 302. Anonymous protected requests continue to challenge to Login.
- Login POST without a token and with an invalid antiforgery token is rejected by the existing global MVC filter; a valid token/cookie proceeds through normal MVC handling. No separate antiforgery mechanism/configuration is added.
- Approved cookie/session policies remain unchanged.
- All SQL-backed tests use the explicitly approved isolated target and leave no test fixtures behind; no Seed or actual initial Admin provisioning occurs.

**Required verification**
- Start T07 only after T01-T05 are accepted and the database approval gate has passed. Run the SQL scenarios only when `AUTH003_APPROVED_TEST_CONNECTION` has been set following explicit Product Owner approval of that exact isolated target. Report skipped/blocked database scenarios without claiming they passed.

---

## AUTH-003-T08 — Verify redirect, logout, antiforgery, and information-disclosure security cases

**Objective and scope**  
Exercise the security properties specific to the authentication endpoints, without changing established security policies.

**Dependencies**  
AUTH-003-T02 through AUTH-003-T07.

**Expected files**
- Add `tests/ClothingStoreERP.IntegrationTests/Authentication/AuthenticationWorkflowSecuritySqlTests.cs` for SQL-backed security scenarios, or extend the focused AUTH-003 integration tests if separation is not useful.
- No production Identity/security-policy changes are expected.

**Implementation steps**
1. Test absolute external, protocol-relative, malformed, and invalid return URLs. Assert no external `Location` is emitted and successful sign-in falls back to `Home/Index` when the URL is rejected.
2. Test a safe local return destination and confirm target authorization is still enforced; local URL acceptance must never bypass `AdminOnly`.
3. Compare Login responses for unknown identifier, wrong password, inactive Admin, locked account, and correct-password non-Admin account; ensure Login text does not disclose account existence, password correctness, lockout, active status, or role. Assert a correct-password non-Admin rejection does not increment the invalid-password counter. Test resource role denial separately as HTTP 403.
4. Assert Login POST rejects absent/invalid antiforgery tokens and that a valid token/cookie passes the existing MVC antiforgery filter; this is coverage of existing global configuration only.
5. Assert test passwords are absent from returned HTML, URL/query strings, captured logs, and diagnostics.
6. Assert authenticated but unauthorized requests return HTTP 403 and the Access Denied page, never HTTP 200 or HTTP 302 to Login; anonymous protected requests still follow the Login challenge.
7. Assert logout is POST-only, missing/invalid antiforgery is rejected, valid Logout expires/signs out the session, redirects to Login, and a subsequent protected request is challenged.
8. Assert navigation visibility does not substitute for server authorization and no registration/reset links are present.

**Acceptance criteria**
- No open redirect, credential disclosure, login CSRF gap, GET logout, antiforgery bypass, or authorization bypass is found.
- Admin membership is enforced after Identity password verification and before cookie issuance; no cookie is issued for non-Admin users, and correct-password rejection does not increment password-failure tracking.
- The Admin eligibility check occurs after password verification and before sign-in; `AdminOnly` remains the separate resource authorization policy.
- Failures remain generic while Identity's configured lockout remains effective.

**Required verification**
- Run the focused security integration cases after T07's database approval gate; review captured responses/logs without using production credentials.

---

## AUTH-003-T09 — Complete WCAG 2.2 Level AA and responsive review

**Objective and scope**  
Verify and remediate the Login, Logout navigation, validation/error feedback, and Access Denied page against the approved accessibility and responsive requirements.

**Dependencies**  
AUTH-003-T03 through AUTH-003-T05; rendered pages available in the Web application.

**Expected files**
- Modify only the affected Login/Access Denied Razor views, shared layout, and related existing site styles when a confirmed defect requires a fix.
- Add or update tests only for concrete accessibility regressions; no new accessibility package is planned.

**Implementation steps**
1. Review WCAG 2.2 Level AA applicable criteria for semantic structure, accessible names/labels, keyboard operation, visible focus, validation/error announcements, contrast, reflow/zoom, and consistent navigation.
2. Exercise Login, validation failure, generic authentication failure, Logout navigation, and Access Denied with keyboard-only interaction and assistive-technology semantics.
3. Check representative narrow/mobile and desktop widths for clipped content, horizontal page scrolling, or unusable navigation/controls.
4. Use existing available accessibility tooling where present. Do not add a package/framework without concrete need and prior approval.
5. Fix in-scope findings and repeat the checks. Record any tooling limitation or non-conformance explicitly; do not claim WCAG conformance without evidence.

**Acceptance criteria**
- All applicable WCAG 2.2 Level AA checks for the in-scope UI pass, or a specific blocker is documented and returned for approval before marking the task complete.
- Keyboard, focus, form/error announcements, contrast, and responsive behavior meet the approved specification.
- All authentication user-facing content is localized in `ar-EG` and `en-US` under LOC-001, and existing layout navigation remains functional in RTL and LTR.

**Required verification**
- Record checklist/tool results for the Login, error, navigation, and Access Denied states; build Web and rerun affected view tests after fixes.

---

## AUTH-003-T10 — Run regression verification and final scope review

**Objective and scope**  
Verify the completed AUTH-003 change set against its specification and ensure established AUTH-001/AUTH-002 behavior remains intact.

**Dependencies**  
AUTH-003-T01 through AUTH-003-T09 accepted. Database-backed tests are conditional on T07's approval gate.

**Expected files**
- No additional source or project files expected beyond those listed above.
- Update this task checklist/status only after actual execution and evidence; do not alter approved behavior through this record.

**Implementation steps**
1. Build the affected Application, Infrastructure, and Web projects; build the full solution if focused builds pass.
2. Run focused unit tests, the authorized integration tests, and existing IdentityFoundation regression tests. Run SQL-backed tests only under the previously approved isolated target; do not run migrations.
3. Verify exact Identity password/lockout/cookie options and existing active-account/Security Stamp behavior are unchanged. Reuse existing assertions rather than duplicating or modifying policies.
4. Review the AUTH-003 diff for no Domain model, database schema, migration, Seed execution, or initial Admin creation. The separate AUTH-002 setup implementation is covered by AUTH-002-T08.
5. Review for role separation, open redirects, generic errors, password/log exposure, antiforgery, localized `ar-EG`/`en-US` UI under LOC-001, WCAG evidence, and all approved destinations/status codes; confirm Login can display only the safe AUTH-002 setup success notice.
6. Report executed tests/builds, skips, approval-gated work, and unresolved failures accurately.

**Acceptance criteria**
- Affected builds and executed tests pass, or remaining failures and blocked tests are reported explicitly.
- All AUTH-003 acceptance criteria are evidenced; no implementation claim relies solely on static inspection.
- AUTH-001/AUTH-002 policies, migrations, and provisioning behavior remain unchanged; no Seed or initial Admin creation has occurred.
- No unauthorized database or migration operation has occurred.

**Required verification**
- Build affected projects, then solution when appropriate.
- Run focused unit and integration test suites and existing Identity regression tests; record which require or were blocked by database approval.
- Complete final diff and environment-scope review.
