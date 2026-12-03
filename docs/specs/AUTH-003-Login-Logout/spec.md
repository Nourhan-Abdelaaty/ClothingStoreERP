# Login and Logout UI Specification

**Feature ID:** AUTH-003  
**Status:** Approved  
**Module:** Authentication & User Management

## 1. Objective

Specify the sign-in and sign-out user interface and workflows for the existing ASP.NET Core MVC and ASP.NET Core Identity foundation. This feature exposes the already-approved authentication and authorization policies through a usable UI; it does not create or change those policies.

## 2. Scope

### In scope

- Login page and credential form.
- Login with Username or Email and Password.
- Input validation and safe authentication-failure feedback.
- Successful sign-in and safe post-login redirection.
- Explicit logout and post-logout redirection.
- Unauthenticated challenge and authenticated-but-unauthorized behavior.
- Authentication navigation visibility.
- Open-redirect protection, accessibility, responsive behavior, and relevant tests.
- Integration with the separately specified AUTH-002 initial Admin setup only through a safe post-setup Login success notice; AUTH-003 does not own or expose setup provisioning.

### Out of scope

- Public registration, employee management, account provisioning, password reset/change, email verification, and account activation administration.
- Changing or duplicating Identity password, lockout, session, cookie, account-activation, authorization, or Admin-provisioning policies.
- Introducing another authentication mechanism, roles, or permissions.
- Changes to database schema, migrations, or the AUTH-001/AUTH-002 implementation.

## 3. Confirmed existing decisions and dependencies

The following are approved decisions from AUTH-001 and AUTH-002, not new AUTH-003 decisions:

- Public registration is prohibited. There is no sign-up link or registration workflow in this feature.
- Login accepts one identifier field containing either Username or Email, plus Password; users are not asked to supply both identifiers.
- Authentication verifies the user's identity through ASP.NET Core Identity using the supplied identifier and password. Only users who belong to the `Admin` role are eligible to authenticate in the current phase. Valid credentials alone are insufficient; employee accounts and all non-Admin users must be rejected during sign-in and must never receive an authenticated application cookie. The Login response must not disclose whether an account exists, whether its password is correct, whether the account is active, or whether it belongs to Admin.
- Authentication eligibility and resource authorization are separate responsibilities, and both apply: Admin membership is mandatory to authenticate, and the existing `AdminOnly` authorization policy continues to protect restricted application resources. Verify Admin membership before issuing any authentication cookie. An authenticated but unauthorized principal requesting a protected resource receives Access Denied (HTTP 403), not a redirect to Login. The existence of `AdminOnly` alone does not enforce AUTH-001's Admin-only authentication eligibility.
- The initial Admin is provisioned separately under AUTH-002. Login must not provision accounts or require a first-login password change.
- Identity owns password verification and lockout. Five consecutive failed login attempts per account trigger a 15-minute lockout. AUTH-003 must use the existing configured policy and must not add or weaken a separate attempt limit.
- The application authentication cookie is non-persistent, HttpOnly, and Secure; there is no Remember Me option. Authenticated sessions expire after one hour of inactivity with sliding renewal.
- The current `IsActive` status is enforced by the existing authentication foundation. Inactive users are denied; every authenticated request to a protected resource checks current status in the shared database without caching, and an inactive account's session is invalidated. AUTH-003 must not duplicate or bypass that behavior.
- The existing `AdminOnly` authorization policy, authentication/authorization middleware, HTTPS redirection, and global MVC antiforgery validation remain the enforcement foundation.
- Initial Admin provisioning remains a separate AUTH-002 operation. Its manually accessed `/seed` page exchanges an HTTPS query-string token for a five-minute setup session; it does not use HTTP Basic or Identity authentication, is not part of Web startup or Login, and AUTH-003 adds no navigation link. The query token may appear in browser history and infrastructure/access logs; it is not as secure as POST/header delivery.
- After AUTH-002 setup succeeds, the operator is redirected to Login and sees only a safe success notice; Login continues to perform no provisioning.
- The approved default post-login destination is `Home/Index`; the approved post-logout destination is the Login page.
- The authentication UI supports Arabic (`ar-EG`) and English (`en-US`) under the approved LOC-001 application localization specification. UI language selection, resources, persistence, and RTL/LTR behavior follow LOC-001; this feature does not redefine those policies.
- The required accessibility conformance target is WCAG 2.2 Level AA in both supported languages.

The source foundation is described in `docs/specs/AUTH-001-Identity-Foundation/spec.md`, `docs/specs/AUTH-002-Initial-Admin-Provisioning/spec.md`, and `docs/specs/LOC-001-Application-Localization/spec.md`. Those specifications remain authoritative within their respective scopes if this document appears to conflict with an established policy.

## 4. Functional requirements

### FR-1: Login page and form

- Provide a public Login page reachable by an unauthenticated user.
- Provide exactly one required identifier field labelled to indicate Username or Email, and one required Password field.
- The Password control must mask input. It must not be echoed into validation responses or retained when a failed submission is rendered again.
- Do not provide Remember Me, registration, password reset, or account-provisioning controls.
- Provide a clear submit action. The form must post through the MVC application and use the existing Identity services.

### FR-2: Input validation and authentication failures

- Validate missing identifier and missing password on the server and associate validation feedback with the relevant field. Client-side validation may improve usability but must not replace server-side validation.
- For a submitted, non-empty identifier/password combination that cannot sign in, display generic feedback that does not disclose whether the identifier exists, whether the password was wrong, whether the account is inactive/locked, or whether it belongs to the Admin role.
- Do not disclose lockout duration, attempt count, account status, user-existence, or role-membership details in the Login response. Identity must still apply its configured lockout behavior to incorrect-password attempts. A correct-password attempt for a non-Admin account must be rejected for eligibility without being recorded as an incorrect-password attempt.
- Do not log passwords or expose credentials in URLs, responses, diagnostics, or client-visible state.
- Do not turn authentication-service or persistence failures into a success response. Such failures must follow the application's established safe error handling.

### FR-3: Sign-in behavior

- Use the existing ASP.NET Core Identity services. Resolve the submitted identifier by Username first, then Email as fallback; users provide only one identifier.
- Authentication eligibility requires both valid credentials and membership in the `Admin` role, and the account must be active. Employee accounts and all non-Admin users must be rejected and must never receive an authenticated application cookie, even when their credentials are correct.
- Verify the password without issuing a cookie, using the existing Identity password-check and lockout path. Incorrect passwords continue to increment Identity's configured per-account failure tracking and trigger its existing lockout. A correct-password non-Admin attempt is an eligibility rejection, not an incorrect-password attempt, and must not increment the failed-password counter.
- Check current active-account eligibility and Admin role membership before issuing the authentication cookie. Only after valid credentials, active status, and Admin membership have all been established may the application sign in the user.
- Authentication eligibility and resource authorization are distinct: Admin membership is required to authenticate, and protected application functionality remains guarded by the existing server-side `AdminOnly` policy. Do not treat either check as a substitute for the other.
- Do not change Identity password policy, lockout values (5 consecutive failures / 15 minutes), cookie settings, Security Stamp behavior, or session policy, and do not implement a parallel failure counter.
- On successful Admin authentication, issue only the existing non-persistent application authentication cookie and preserve its configured lifetime/security behavior.

### FR-4: Post-login redirection and open-redirect protection

- When an unauthenticated request to a protected endpoint leads to Login, preserve its intended local return path where possible.
- After successful authentication, redirect to the requested destination only when it is a safe local URL. Authorization remains enforced on the destination by the existing server-side policy; do not treat a successful authentication or local return URL as an authorization grant. Never redirect to an external URL, a protocol-relative URL, or an otherwise invalid/untrusted destination.
- If no safe return destination is available, redirect to the approved default authenticated destination, `Home/Index`.
- A rejected or invalid return destination must not prevent successful authentication; use `Home/Index` instead.

### FR-5: Access denied

- An unauthenticated request for a protected endpoint must be challenged and directed to Login, with only a safe local return destination preserved.
- Authentication verifies identity; authorization determines whether that identity may access the requested resource. All protected application functionality remains guarded server-side by the existing `AdminOnly` policy.
- An authenticated user who is not authorized for a requested endpoint must receive a dedicated Access Denied page with HTTP 403. Do not redirect this user to Login or create an authorization redirect loop. Do not treat successful authentication as authorization.
- The Access Denied page must use the active `ar-EG` or `en-US` resources defined by LOC-001 and must not disclose sensitive account or authorization details.
- Login must not issue an authenticated session to an account that fails Admin-only authentication eligibility. Independently, protected resources remain guarded by `AdminOnly`; the dedicated Access Denied response applies to any authenticated principal that is not authorized for a requested resource.

### FR-6: Logout

- Provide an explicit Logout action to authenticated users.
- Logout must be a state-changing POST protected by the existing antiforgery validation; a GET request must not sign a user out.
- On successful logout, invalidate the current application authentication session/cookie using the existing Identity cookie scheme. Subsequent requests to protected endpoints must require authentication again.
- Redirect after logout to the Login page. Do not carry an unvalidated return URL through logout.

### FR-7: Authentication navigation

- Anonymous users see a Login link.
- Authenticated users see a Logout action; Login is not shown as an available sign-in action while already authenticated.
- Do not render registration, sign-up, or password-reset links as part of this feature.
- Navigation visibility is a usability aid only; all protected endpoints must continue to enforce authentication and authorization server-side.
- The global navigation must remain usable at narrow viewport widths and with keyboard navigation.

## 5. Accessibility and responsive requirements

- Use semantic form controls and a programmatic label for each field; do not rely on placeholder text as the only label.
- Ensure all controls and validation feedback are keyboard accessible, have visible focus, and are understandable to assistive technology.
- Associate field-specific validation messages with their inputs and provide an accessible summary or announcement for form-level authentication errors.
- Preserve entered identifier text after validation where safe; never repopulate the password.
- The page and authentication navigation must adapt to mobile and desktop viewport sizes without clipped controls or horizontal page scrolling at supported viewport widths.
- Maintain readable contrast and text sizing, and do not communicate validation or authorization state by color alone.
- The Login/Logout UI and dedicated Access Denied page must conform to WCAG 2.2 Level AA in both `ar-EG` and `en-US`.
- All authentication user-facing UI, including validation, authentication errors, navigation, and Access Denied, must use the Arabic/English resources and RTL/LTR behavior defined by LOC-001.

## 6. Testing requirements

### Unit-level scenarios

- Required-field validation rejects a missing identifier or password, with no credential data included in validation output.
- Identifier handling accepts either a Username or an Email through the existing Identity account lookup/sign-in behavior.
- Login failure handling produces generic feedback for invalid credentials and does not expose account existence, activation, lockout, or role information.
- Return-destination handling permits only safe local destinations and falls back for external, protocol-relative, malformed, or otherwise invalid values.
- Sign-in eligibility verifies Admin membership before issuing a cookie; a correct-password non-Admin account is rejected without an authenticated session or an increment to the invalid-password counter.
- Incorrect passwords use Identity's existing failure tracking and lockout behavior; authentication failure results remain generic and do not disclose account existence, password correctness, active status, or role membership.
- Resource authorization is separately enforced by `AdminOnly`; authorization policy evaluation denies access to protected resources when an authenticated principal lacks the Admin role.

### Integration scenarios

- Anonymous users can load the Login page; authenticated users are redirected from protected endpoints to Login without losing a safe local return destination.
- Valid active Admin credentials sign in with Username and with Email, where the account has an Email, and redirect only to a safe local destination or the approved default.
- Correct credentials for a non-Admin account are rejected before cookie issuance; the response is generic and the correct-password eligibility rejection does not increment the invalid-password counter. Employee and other non-Admin accounts cannot authenticate in the current phase.
- Missing inputs produce field validation; invalid credentials and non-Admin eligibility failures produce generic feedback that does not distinguish an unknown account, wrong password, inactive account, or non-Admin role.
- Repeated incorrect-password attempts continue to use Identity's existing per-account 5-attempt/15-minute lockout. Locked and inactive accounts cannot obtain an authenticated session; tests must not replace or retune the configured policy.
- Authentication eligibility and resource authorization remain separate: Admin membership is mandatory before cookie issuance, and protected requests independently enforce `AdminOnly`. An authenticated but unauthorized request renders the dedicated Access Denied page with HTTP 403 and is not redirected to Login.
- External and protocol-relative return destinations cannot cause an external redirect. A local but unauthorized destination is still protected by server-side authorization; absent a safe return destination, successful authentication redirects to `Home/Index`.
- Logout requires antiforgery validation, invalidates the session, redirects to the Login page, and makes a subsequent protected request require authentication. A GET request does not log out.
- Authentication navigation shows Login to anonymous users and Logout to authenticated users, with no registration link. Authentication user-facing UI is available in both `ar-EG` and `en-US` according to LOC-001.
- Verify form labels, validation associations/announcements, keyboard access, responsive RTL/LTR layout at representative narrow and desktop viewports, and WCAG 2.2 Level AA conformance for the Login/Logout UI and Access Denied page in both cultures.
- Existing cookie non-persistence, one-hour sliding inactivity behavior, secure cookie settings, and active-account checks remain unchanged; reuse or extend relevant AUTH-001 regression coverage rather than redefining these policies.

## 7. Acceptance criteria

- Only active users who belong to Admin and provide valid credentials can authenticate using either Username or Email. Non-Admin users, including employee accounts, are rejected even with correct credentials and never receive an authenticated application cookie.
- Admin membership is verified before cookie issuance. Incorrect-password attempts use Identity's existing failure tracking and lockout; correct-password non-Admin rejection does not increment the invalid-password counter.
- Authentication eligibility requires Admin membership; resource authorization separately continues to use the existing `AdminOnly` policy for protected functionality.
- Missing credentials have field-level validation; invalid sign-in failures, including non-Admin eligibility failures, do not reveal whether the account exists, whether the password was correct, active status, or role membership.
- Successful authentication uses a safe local return destination when supplied; otherwise it redirects to `Home/Index`. External redirects are impossible, and authorization is enforced at the destination.
- An unauthenticated request to a protected resource is challenged to Login. An authenticated but unauthorized request receives the dedicated Access Denied page with HTTP 403, not a Login redirect.
- Authenticated users can explicitly log out; the logout is antiforgery-protected, invalidates the current session, and redirects to the Login page.
- Authentication navigation exposes Login only to anonymous users and Logout to authenticated users; no registration flow or link is introduced. Login, Logout, and Access Denied UI is localized for `ar-EG` and `en-US` according to LOC-001.
- The Login/Logout UI and Access Denied page conform to WCAG 2.2 Level AA and meet the responsive behaviors in Section 5.
- Unit and integration tests cover the scenarios in Section 6, including open-redirect attempts and regression of existing Identity policies.

## 8. Unresolved product decisions

There are no unresolved Product Owner decisions for AUTH-003 in this specification. The approved decisions are recorded in Sections 3, 4, 5, 6, and 7: default post-login destination `Home/Index`; a dedicated Access Denied page returning HTTP 403; post-logout redirect to Login; Arabic/English authentication UI governed by LOC-001; and WCAG 2.2 Level AA conformance in both supported cultures.

The implementation plan and tasks are separate proposed artifacts and require their own review and approval before implementation. This specification alone does not authorize implementation.

## 9. Implementation boundary

This document is specification-only. It authorizes no source, test, project, package, configuration, database, or migration changes. Once approved, implementation should follow the existing MVC conventions, reuse the existing Identity services and authorization policies, and avoid changing AUTH-001/AUTH-002 security behavior.