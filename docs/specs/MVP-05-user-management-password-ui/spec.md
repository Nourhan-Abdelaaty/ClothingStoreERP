# Minimal User Management & Change Password UI — Specification

**Feature ID:** MVP-05  
**Folder:** `docs/specs/MVP-05-user-management-password-ui/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 5 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → `MVP-02` → **`MVP-05`**)  
**Scope:** Single-shop retail MVP (`en-US` LTR / `ar-EG` RTL). Self-service **Change Password** for the currently signed-in user, plus **Admin-only User Management** (list users, create Admin user, activate/deactivate, reset password).  
**References:** `docs/specs/AUTH-001-Identity-Foundation/`, `docs/specs/AUTH-002-Initial-Admin-Provisioning/`, `docs/specs/AUTH-003-Login-Logout/`, `docs/specs/APP-001-Application-Layout-Navigation/`

---

## 1. Objective

Give the single-shop retail MVP complete operational account lifecycle management through the UI without database access or re-running `/initial-setup`:

1. Allow any authenticated user to change their own password (**Change Password**).
2. Allow an Admin to view users, create additional users, activate/deactivate users, and reset another user's password (**User Management**).

### Explicit Authorization Model Constraint (Confirmed MVP Scope)
- **All provisioned users remain `Admin` under the current authorization model.**
- Do **NOT** introduce a `Cashier` role, custom permissions matrix, or role-editing UI in this sprint.
- Do **NOT** introduce public registration, anonymous signup, or self-service account creation.
- Every user created through MVP-05 is assigned the existing `"Admin"` role immediately (`IsActive = true`), matching `IdentityAuthenticationWorkflow.cs:45` and the `"AdminOnly"` policy in `Program.cs:51–55`.

---

## 2. Current Implementation Findings

| Component | Verified Implementation |
|-----------|------------------------|
| Identity configuration | `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs:31–45` — `RequiredLength = 12`, `RequireUppercase = true`, `RequireLowercase = true`, `RequireDigit = true`, `RequireNonAlphanumeric = false`, `RequiredUniqueChars = 0`, `Lockout.MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 15 min`. |
| User entity | `ApplicationUser` extends `IdentityUser` with `public bool IsActive { get; set; }`. |
| Sign-in rule | `IdentityAuthenticationWorkflow.cs:45` requires `user.IsActive && await _userManager.IsInRoleAsync(user, "Admin")`. |
| Session revocation | `ActiveUserCookieEvents.cs:46–130` checks `IsActive` on **every** protected endpoint request (`lines 102–126` → immediate sign-out if deactivated) AND validates `SecurityStamp` via `SecurityStampValidator.ValidatePrincipalAsync` using `SecurityStampValidatorOptions.ValidationInterval` (`line 85`). |
| Existing `AccountController` | `src/ClothingStoreERP.Web/Controllers/AccountController.cs` — only `Login` (GET/POST), `Logout` (POST), `AccessDenied`. |
| Header & Sidebar | `_AppHeader.cshtml` (`lines 56–65`) has language switch + Logout button (no `Change Password` link). `SidebarNavigation.cs` has no `Users` section. |
| Policy & CSRF | `Program.cs:27` registers global `AutoValidateAntiforgeryTokenAttribute`; `Program.cs:51–55` defines `"AdminOnly"`. |

> **Approved Session-Invalidation Policy:** `Program.cs` currently leaves `SecurityStampValidatorOptions.ValidationInterval` at the ASP.NET Core default (30 minutes). Under the approved MVP-05 decision, `Program.cs` will configure `SecurityStampValidatorOptions.ValidationInterval = TimeSpan.FromMinutes(5)`. Existing authenticated sessions may remain valid for **up to 5 minutes** until the next security-stamp validation after a password reset or password change. The existing **immediate** deactivation sign-out behavior in `ActiveUserCookieEvents` (`lines 102–126`) is preserved unchanged.

---

## 3. Four Distinct Functional Workflows

### Workflow 1: Change Password (Currently Authenticated User)
- **Route:** `GET /Account/ChangePassword`, `POST /Account/ChangePassword`
- **Authorization:** `[Authorize]` on `AccountController` (available to any authenticated user).
- **Entry Point:** Compact `Change Password` link/icon in `_AppHeader.cshtml` (between language switch and Logout).
- **Form Fields:**
  - `CurrentPassword` (required, password input, cleared on failure).
  - `NewPassword` (required, password input, policy hint shown inline: min 12 chars, upper, lower, digit).
  - `ConfirmPassword` (required, must match `NewPassword`).
- **Backend Flow:**
  - Calls `UserManager.ChangePasswordAsync(user, currentPassword, newPassword)`.
  - On success: calls `SignInManager.RefreshSignInAsync(user)` so the user's **current** session remains signed in while security stamp updates invalidate other stale sessions (within `ValidationInterval`), clears password fields, redirects with localized success alert.
  - On failure: maps Identity errors (`PasswordMismatch`, `PasswordTooShort`, `PasswordRequiresUpper`, `PasswordRequiresLower`, `PasswordRequiresDigit`) to localized EN/AR messages; **never** logs or echoes passwords; clears password inputs on re-render.

### Workflow 2: Admin-Only User List & Create
- **Routes:** `GET /Users`, `GET /Users/Create`, `POST /Users/Create`
- **Authorization:** `[Authorize(Policy = "AdminOnly")]` on `UsersController`.
- **Entry Point:** New `Users` item in `SidebarNavigation.cs` (e.g., under a compact `Administration` group or direct link visible only to `Admin`), with SVG icon in `_AppSidebar.cshtml`.
- **User List Columns:**
  - `UserName`, `Email`, `Role` (`Admin` badge — read-only), `Status` (`Active` / `Inactive`), `Lockout` (`Locked until ...` badge if currently locked out), `Actions` (`Activate`/`Deactivate`, `Reset Password`).
  - Current user row highlighted with a `"You"` / `"أنت"` badge; `Deactivate` button disabled for own row.
  - Clearly notes at top of page: *"All users currently hold the Admin role. Role-based permissions are not enabled in this release."*
- **Create User Form Fields:**
  - `UserName` (required, unique, trimmed).
  - `Email` (required, valid email, unique, trimmed).
  - `Password` (required, meets existing 12-char Identity policy).
  - `ConfirmPassword` (required, matches `Password`).
  - *(No role dropdown — automatically assigns `"Admin"` and `IsActive = true`.)*
- **Backend Flow:**
  - Ensures `"Admin"` role exists (fail-closed if missing rather than silent privilege drift).
  - Creates `ApplicationUser { UserName, Email, EmailConfirmed = false, IsActive = true }` with `UserManager.CreateAsync(user, password)`.
  - Assigns `"Admin"` role inside a safe flow: if `AddToRoleAsync` fails, deletes the newly created user (rollback compensation) so no role-less orphaned account remains!
  - Handles duplicate `UserName` / `Email` gracefully with localized errors.
  - **Never** signs the Admin out or signs in as the new user.

### Workflow 3: Activate / Deactivate User (Admin-Only)
- **Routes:** `POST /Users/Activate`, `POST /Users/Deactivate` (or single `POST /Users/SetActive` with explicit `id` + `isActive`, antiforgery protected).
- **Authorization:** `[Authorize(Policy = "AdminOnly")]`.
- **Mandatory Safety Guards (enforced server-side inside the workflow service, NOT only hidden in UI):**
  1. **Self-deactivation block:** An Admin **cannot** deactivate their own currently authenticated account (`SelfDeactivationNotAllowed`).
  2. **Last-active-Admin block:** Cannot deactivate the **last active user in the `"Admin"` role** (`LastActiveAdminRequired`) — prevents total system lockout!
  3. **Concurrency awareness:** Wrap check + update carefully (or re-verify active Admin count in a transaction) so two concurrent deactivations cannot leave zero active Admins.
- **Session Effect:** Because `ActiveUserCookieEvents.ValidatePrincipal` queries `user.IsActive` on every protected request (`lines 102–126`), a deactivated user is **immediately** signed out on their next request.
- **Re-activation:** Sets `IsActive = true` cleanly; optional lockout clear note (separate or automatic? Keep activation focused on `IsActive = true`, and allow Password Reset to clear lockout).

### Workflow 4: Admin Password Reset
- **Routes:** `GET /Users/ResetPassword/{id}`, `POST /Users/ResetPassword`
- **Authorization:** `[Authorize(Policy = "AdminOnly")]`.
- **Design Distinction from Workflow 1:**
  - Does **not** require the target user's old password.
  - If the target user ID equals the current user's ID, redirect to `/Account/ChangePassword` with a clear notice (`Users_UseChangePasswordForSelf`) — keeps audit semantics clean and prevents accidental self-lockout.
- **Form Fields:**
  - `UserId` (hidden, validated against DB).
  - Read-only context: `UserName`, `Email`.
  - `NewPassword` (required, meets existing 12-char Identity policy).
  - `ConfirmPassword` (required, matches `NewPassword`).
  - `UnlockAccount` (checkbox, default `true` when user is currently locked out).
- **Backend Flow (Approved Decision):**
  - Add `.AddDefaultTokenProviders()` to `AddIdentityCore<ApplicationUser>(...)` in `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs` (`lines 31–45`) — without it, `GeneratePasswordResetTokenAsync` throws `NotSupportedException`.
  - Use the standard ASP.NET Core Identity password-reset token APIs: `UserManager.GeneratePasswordResetTokenAsync(user)` followed by `UserManager.ResetPasswordAsync(user, token, newPassword)`.
  - **Never** return, render, or log reset tokens or passwords.
  - **Do NOT** introduce an email workflow or any external email dependency.
  - Call `UserManager.UpdateSecurityStampAsync(user)` (if not already rotated by reset) so existing authenticated sessions invalidate within the configured **5-minute** `SecurityStampValidatorOptions.ValidationInterval`.
  - If `UnlockAccount` is checked and user is locked out: call `SetLockoutEndDateAsync(user, null)` and `ResetAccessFailedCountAsync(user)`.
  - Never log or display the submitted password after POST.

---

## 4. Non-Goals / Out of Scope
- Do **not** add a `Cashier` role or granular RBAC permissions.
- Do **not** add public registration, "Forgot Password" email links, or email sending infrastructure.
- Do **not** add user deletion (use deactivation to preserve audit trail references like `CreatedByUserId` / `PerformedByUserId` across Sales, Purchasing, Inventory, and Accounting!).
- Do **not** add 2FA/MFA or profile avatar management.
- Do **not** modify `/initial-setup` (`AUTH-002`) provisioning behavior.

---

## 5. Authorization, Validation & Localization

- **Authorization:**
  - `ChangePassword`: `[Authorize]` (authenticated active user).
  - `UsersController`: `[Authorize(Policy = "AdminOnly")]`.
  - Global antiforgery token applies to all POST actions.
  - Never log passwords, reset tokens, or raw Identity failure payloads containing sensitive data.
- **Validation:**
  - Display exact Identity password policy requirements on all 3 password forms (`min 12 chars`, `uppercase`, `lowercase`, `digit`).
  - Clear password fields from `ModelState` and ViewModel on every validation/error re-render.
  - Return localized error messages for duplicate username/email, wrong current password, password policy failures, self-deactivation, last active Admin, and not-found user.
- **Localization (`en-US` / `ar-EG`):**
  - Add 1:1 keys to `SharedResource.resx` and `SharedResource.ar-EG.resx`:
    - Header/nav: `Navigation_ChangePassword`, `Navigation_Users`, `Navigation_AdministrationGroup`.
    - Change password: `Account_ChangePasswordTitle`, `Account_ChangePasswordSubtitle`, `Account_CurrentPassword`, `Account_NewPassword`, `Account_ConfirmPassword`, `Account_PasswordPolicyHint`, `Account_ChangePasswordSuccess`.
    - Users: `Users_Title`, `Users_Subtitle`, `Users_AdminOnlyNotice`, `Users_CreateUser`, `Users_UserName`, `Users_Email`, `Users_Role`, `Users_Role_Admin`, `Users_LockoutStatus`, `Users_LockedUntil`, `Users_NotLocked`, `Users_CurrentUserBadge`, `Users_ResetPasswordTitle`, `Users_UnlockAccount`, `Users_UserCreatedSuccess`, `Users_UserActivatedSuccess`, `Users_UserDeactivatedSuccess`, `Users_PasswordResetSuccess`, `Users_UseChangePasswordForSelf`, `Users_SessionInvalidationNote`.
    - Errors: `Users_Error_NotFound`, `Users_Error_DuplicateUserName`, `Users_Error_DuplicateEmail`, `Users_Error_SelfDeactivation`, `Users_Error_LastActiveAdmin`, `Users_Error_PasswordMismatch`, `Users_Error_PasswordPolicy`, `Users_Error_PasswordConfirmMismatch`, `Users_Error_RoleMissing`, `Users_Error_Generic`.
  - RTL/LTR: `dir="ltr"` on usernames, emails, lockout timestamps; password inputs behave cleanly in RTL/LTR.

---

## 6. Edge Cases & Failure Handling

| Case | Expected Behavior |
|------|-------------------|
| User enters wrong current password on `ChangePassword` | Rejected with localized error; password fields cleared; session stays active. |
| New password fails length/upper/lower/digit rules | Rejected with localized policy guidance; no change saved. |
| `NewPassword != ConfirmPassword` | Validation error shown before calling Identity. |
| Admin tries to deactivate themselves (via crafted POST) | Blocked server-side (`SelfDeactivationNotAllowed`). |
| Admin tries to deactivate the only remaining active Admin | Blocked server-side (`LastActiveAdminRequired`). |
| Admin A deactivates Admin B while Admin B is signed in | Admin B's very next request to any protected endpoint signs them out via `ActiveUserCookieEvents` (`lines 122–126`). |
| Admin tries to reset their own password via `/Users/ResetPassword/{self}` | Redirects cleanly to `/Account/ChangePassword` with notice. |
| `AddToRoleAsync` fails during user creation | Compensating delete removes orphaned user; returns localized error. |
| Duplicate `UserName` or `Email` (case-insensitive) | Rejected with localized conflict message. |
| Target user is locked out after 5 failed logins | List shows `Locked` badge; Admin password reset unlocks account when `UnlockAccount` is checked. |
| Two Admins concurrently deactivate each other | Transactional active-Admin check ensures at least one active Admin remains. |
| Non-Admin authenticated user hits `/Users` | `403 Forbidden` (handled by `AdminOnly` policy + `AccessDenied`). |
| Unauthenticated user hits `/Account/ChangePassword` or `/Users` | Redirects to `/Account/Login`. |

---

## 7. Dependencies & Risks

- **Dependencies:** None (independent of MVP-01 through MVP-04).
- **Zero schema changes / zero migrations** (uses existing `AspNetUsers` / `AspNetRoles` / `ApplicationUser.IsActive`).
- **Resolved Design Risk — Token Providers (Approved):** `Infrastructure/DependencyInjection.cs:31–45` will add `.AddDefaultTokenProviders()` to support standard `GeneratePasswordResetTokenAsync` / `ResetPasswordAsync` APIs in-process, with zero email workflow and zero token exposure to browsers or logs.
- **Resolved Design Risk — Session Invalidation Window (Approved):** `Program.cs` will set `SecurityStampValidatorOptions.ValidationInterval = TimeSpan.FromMinutes(5)`. UI notice (`Users_SessionInvalidationNote`) documents that existing sessions may remain valid for up to 5 minutes after password reset, while account deactivation remains immediate via `ActiveUserCookieEvents`.
- **Risk (Low):** Accidental deletion of user breaks audit trail FKs — mitigated by disallowing user deletion altogether (deactivate only).
