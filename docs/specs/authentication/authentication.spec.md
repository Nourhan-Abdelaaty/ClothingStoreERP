# Authentication Module Specification

**Feature ID:** AUTH-001  
**Status:** Approved  
**Module:** Authentication & User Management

## 1. Objective

Implement secure authentication and initial user management using ASP.NET Core Identity.

The system must allow authorized administrators to create employee accounts and prevent unauthorized registration or access.

## 2. Confirmed Business Decisions

- The system operates with a single branch.
- Public registration is prohibited.
- The only defined role is `Admin`; no Employee or additional roles will be introduced.
- Only Admin users can authenticate in the current phase.
- Employee accounts cannot authenticate in the current phase.
- Employee authentication and permissions are deferred to a future approved feature.
- Only an authenticated and authorized Admin can create employee accounts.
- The Admin sets each employee account's initial password.
- The Admin can reset employee passwords.
- Admin users can change their own passwords.
- Employees are not required to change their initial passwords on first login.
- Employee self-service password changes are available only after employee authentication is approved.
- The Admin can deactivate and reactivate employee accounts.
- Deactivated accounts cannot authenticate and must immediately invalidate all existing authentication sessions.
- Reactivation allows the account to authenticate again only if employee authentication is approved in a future phase.
- The first Admin account is created through a separate, secure, one-time provisioning operation.
- The first Admin must change the initial password after the first login and must be technically forced to do so before accessing any other protected application page.

## 3. Login

### Inputs
- Email
- Password

### Approved Password and Login Policy
- Minimum password length: 12 characters.
- Passwords must contain at least one uppercase letter.
- Passwords must contain at least one lowercase letter.
- Passwords must contain at least one digit.
- Special characters are optional and not required.
- An account is locked after 5 consecutive failed login attempts tracked per account.
- Lockout duration is 15 minutes.
- Remember Me is disabled.
- Authenticated sessions expire after 30 minutes of inactivity measured from the user's last activity.

### Expected Behavior
- Valid Admin credentials authenticate the user.
- Employee accounts cannot authenticate.
- Invalid credentials return a generic error message.
- Deactivated, inactive, and locked-out accounts cannot authenticate.
- Authenticated users without the Admin role are explicitly rejected.
- Successful login redirects the user to an authorized application page.
- Anonymous users cannot access protected pages.

## 4. Logout

- Users can log out through an explicit Logout action.
- The authentication cookie/session must be invalidated.
- Protected pages must require authentication after logout.

## 5. Employee Account Management

### Business Rules
- Public Sign Up is not allowed.
- Only an authenticated and authorized Admin can create employee accounts.
- The Admin provides the employee's account information and initial password.
- Duplicate email addresses are rejected.
- Identity password validation rules must enforce the approved password policy exactly, without requiring special characters or introducing additional complexity requirements.
- Employee accounts must not receive the Admin role.
- Account creation must be validated on the server.
- Employee accounts cannot authenticate in the current phase.

### Initial Employee Password
- The Admin sets the initial password.
- Employees are not required to change their initial password on first login.
- Passwords must never be stored or logged in plain text outside Identity password handling.

### Password Changes and Resets
- The Admin can reset an employee's password.
- Admin users can change their own passwords.
- Employees cannot change their own passwords in the current phase.
- Employee self-service password changes are deferred until employee authentication is approved.

### Deactivation and Reactivation
- The Admin can deactivate and reactivate employee accounts.
- Deactivation prevents authentication and immediately invalidates all existing authentication sessions, rather than merely preventing future logins.
- Reactivation restores the account but does not enable employee authentication or grant Admin privileges under the current policy.

## 6. Authorization

- Anonymous users cannot access protected pages.
- Only Admin users can access account-management functionality.
- Only Admin users can authenticate or access protected application functionality in the current phase.
- Only Admin users can create employee accounts.
- Authorization must be enforced server-side, not only by hiding UI elements.
- Authenticated users without the Admin role must be explicitly rejected.
- No employee account should receive the Admin role.
- No Employee role or additional role or permission model will be introduced in this feature.

## 7. Initial Admin Provisioning

The first Admin account must be created through a separate, controlled, one-time provisioning operation.

Requirements:
- No public registration endpoint is used for provisioning.
- Initial Admin credentials must be supplied through environment variables.
- Initial Admin credentials must never be hardcoded or use default credentials.
- The provisioning operation must prevent duplicate Admin creation.
- Re-running provisioning must not reset or overwrite an existing Admin password.
- The first Admin must change the initial password after the first successful login.
- The first Admin must be technically forced to change the initial password before accessing any other protected application page.
- Provisioning credentials must never appear in application logs.

## 8. Security Requirements

### Authentication
- Use ASP.NET Core Identity for password hashing and validation.
- Never store passwords in plain text.
- Return generic login errors to avoid revealing whether an email exists.
- ASP.NET Core Identity password configuration must require exactly: a minimum length of 12 characters, at least one uppercase letter, at least one lowercase letter, and at least one digit.
- Special characters must not be required by ASP.NET Core Identity configuration or any other password-validation rule.
- Lock an account after 5 consecutive failed login attempts tracked per account.
- Apply a 15-minute lockout duration.
- Apply a 30-minute inactivity timeout to authenticated sessions, measured from the user's last activity.
- Remember Me must be disabled.
- Do not log passwords, password reset values, authentication tokens, or authentication secrets.

### Cookies and Sessions
- Authentication cookies must be configured securely.
- Use HTTPS in production.
- Enable `HttpOnly` and `Secure` cookie settings.
- Use an appropriate `SameSite` policy.
- Configure session expiration and inactivity expiration deliberately.
- Remember Me must remain disabled.
- Deactivation must immediately invalidate all existing authentication sessions, rather than merely preventing future logins.

### Web Application Security
- Use Anti-Forgery protection for state-changing MVC requests.
- Validate and authorize all sensitive operations on the server.
- Protect account creation and password changes against CSRF.
- Do not expose sensitive configuration or credentials to the client.

### Account Management
- Prevent unauthorized users from creating accounts or changing account status.
- Account activation/deactivation must be enforced during authentication.
- Deactivated accounts must not authenticate.
- Reactivating an employee account must not grant Admin privileges or enable employee authentication while the current policy remains active.
- Avoid exposing sensitive user information in responses and logs.

### Audit Logging
- Record account creation.
- Record password resets.
- Record password changes.
- Record account deactivation.
- Record account reactivation.
- Record failed login attempts.
- Each audit record must contain the actor, action, target account, timestamp, and operation result.
- Retain audit records for 90 days.
- Never log passwords, authentication tokens, or secrets.

## 9. Technical Requirements

- ASP.NET Core Identity.
- Identity user based on `IdentityUser`, unless a justified extension is required.
- EF Core with SQL Server.
- Dependency Injection.
- Authentication and authorization middleware configured in the correct order.
- Keep business operations outside MVC Controllers.
- Use dedicated ViewModels for input and output.
- Server-side validation.
- Anti-Forgery protection.
- No plain-text password storage.
- No unnecessary packages or abstractions.
- Technical implementation choices must not introduce business requirements beyond this specification.

## 10. Out of Scope

Unless explicitly approved later:
- Public customer or employee registration.
- Employee authentication.
- Employee roles or permissions.
- Employee self-service password changes.
- Password reset through email.
- Email verification.
- Two-Factor Authentication.
- External authentication providers.
- Multiple branches.
- Advanced role/permission management.
- Employee self-service registration.

## 11. Acceptance Criteria

### Login
- Valid Admin credentials allow login.
- Employee accounts cannot log in.
- Invalid credentials are rejected with a generic message.
- Deactivated, locked, and inactive accounts cannot log in.
- Accounts are locked after 5 consecutive failed login attempts tracked per account and remain locked for 15 minutes.
- Authenticated sessions expire after 30 minutes of inactivity measured from the user's last activity.
- Remember Me is unavailable.
- Authenticated users without the Admin role are rejected.
- Anonymous users cannot access protected pages.

### Logout
- Logout invalidates the authentication session.
- Protected pages cannot be accessed after logout without logging in again.

### Account Creation
- Only an authenticated and authorized Admin can create employee accounts.
- Public registration is unavailable.
- Duplicate emails are rejected.
- Passwords contain at least 12 characters, at least one uppercase letter, at least one lowercase letter, and at least one digit; special characters are optional and not required.
- New employee accounts do not receive the Admin role.

### Password Management
- The Admin can set initial employee passwords and reset employee passwords.
- Admin users can change their own passwords.
- Employees cannot change their own passwords in the current phase.
- Employees are not required to change initial passwords on first login.
- The first Admin must change the initial password after the first login and must be technically forced to do so before accessing any other protected application page.
- Passwords are never stored or logged in plain text.

### Account Lifecycle
- The Admin can deactivate and reactivate employee accounts.
- Deactivation prevents authentication and immediately invalidates all existing authentication sessions, rather than merely preventing future logins.
- Reactivation restores the account but does not enable employee authentication or grant Admin privileges during the current phase.

### Audit Logging
- Account creation, password resets, password changes, deactivation, reactivation, and failed login attempts produce audit records.
- Every audit record contains actor, action, target account, timestamp, and operation result.
- Audit records are retained for 90 days.
- Audit records and application logs contain no passwords, authentication tokens, or secrets.

### Initial Admin
- A separate one-time provisioning operation creates the first Admin.
- Provisioning credentials are supplied through environment variables.
- Credentials are not hardcoded, defaulted, or logged.
- Repeated provisioning does not create duplicate Admin accounts or overwrite an existing Admin password.

### Security
- Sensitive operations are authorized server-side.
- Anti-Forgery validation is applied.
- Authentication cookies use secure settings.
- HTTP production traffic is redirected to HTTPS.
- Login attempts follow the approved lockout policy.

## 12. Pending Technical Decisions

All authentication business decisions are approved. The following implementation details remain unresolved and must not introduce additional business rules:

1. Audit record storage mechanism and retrieval interface.
2. Environment-variable names and secrets-provider integration for Admin provisioning.
3. Cookie `SameSite` setting and environment-specific secure-cookie configuration, provided approved security requirements remain satisfied.
4. Exact mechanism for immediately invalidating sessions after account deactivation.
5. Exact organization of protected routes and the post-login authorized destination.
6. Exact audit timestamp representation and operation-result values.

## 13. Implementation Workflow

1. Review and approve this specification.
2. Analyze the existing solution architecture and Identity integration points.
3. Prepare an implementation plan without modifying files.
4. Review and approve the plan.
5. Implement incrementally.
6. Add unit and integration tests.
7. Run build and tests.
8. Update implementation notes and documentation.