# Minimal User Management & Change Password UI — Tasks

**Feature ID:** MVP-05  
**Folder:** `docs/specs/MVP-05-user-management-password-ui/`  
**Status:** Closed — Verified (`sp_getapplock` Concurrent Guard, Real Identity Token Reset, Lockout Clear, 5-Min Stamp, Immediate Deactivation, & Browser QA)  
**Execution Order:** 5 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → `MVP-02` → **`MVP-05`**)

---

## Ordered Implementation Tasks

- **Implementation note:** `AcquireActiveAdminsLockAsync` uses SQL Server `sp_getapplock` (`ClothingStoreERP:Identity:ActiveAdmins`) inside `SetUserActiveAsync(!isActive)`. Redundant `UpdateSecurityStampAsync` after `ResetPasswordAsync` removed after verifying native stamp rotation in live Identity test. `SetLockoutEndDateAsync` and `ResetAccessFailedCountAsync` return values are now checked. Compensating delete on `AddToRoleAsync` failure is implemented in code (not fault-injected on live SQL).

### [x] MVP-05-T01 — Configure `.AddDefaultTokenProviders()` & 5-Minute Security Stamp Interval
- **Files:** `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`, `src/ClothingStoreERP.Web/Program.cs` (verify compatibility with existing `AUTH-001`–`AUTH-003` tests)
- **Action:** Add `.AddDefaultTokenProviders()` to `AddIdentityCore<ApplicationUser>` and configure `SecurityStampValidatorOptions.ValidationInterval = TimeSpan.FromMinutes(5)`. Do **not** alter `ActiveUserCookieEvents` immediate `IsActive` deactivation check.
- **Acceptance Criteria:**
  - `GeneratePasswordResetTokenAsync` / `ResetPasswordAsync` supported in-process with zero email dependency.
  - `SecurityStampValidatorOptions.ValidationInterval` verified equal to 5 minutes.
  - Immediate deactivation sign-out in `ActiveUserCookieEvents` preserved unchanged.
  - Existing `AUTH-001`–`AUTH-003` tests remain green.

### [x] MVP-05-T02 — Add `IUserManagementWorkflow` Contracts
- **Files:** `src/ClothingStoreERP.Application/Authentication/UserManagementContracts.cs`
- **Action:** Define `UserManagementOutcome`, `UserManagementError`, `UserManagementResult`, `UserSummaryResult`, input records, and `IUserManagementWorkflow`.
- **Acceptance Criteria:**
  - Clean Application contract with zero EF/Identity leakage.
  - No role-editing or public-registration contracts added.

### [x] MVP-05-T03 — Implement `IdentityUserManagementWorkflow` & Register DI
- **Files:** `src/ClothingStoreERP.Infrastructure/Identity/IdentityUserManagementWorkflow.cs`, `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
- **Action:** Implement all 4 workflows (Change Password, List/Create Admin User with compensating rollback, Activate/Deactivate with self & last-active-Admin guards, Admin Password Reset with security-stamp rotation & optional unlock).
- **Acceptance Criteria:**
  - Self-deactivation and last-active-Admin deactivation strictly blocked server-side (transaction-safe).
  - Role-less user cannot be left behind if `AddToRoleAsync` fails.
  - Password reset uses standard Identity token APIs; reset tokens and passwords never exposed to browser or logs; no email workflow added.
  - `RefreshSignInAsync` keeps current user signed in after `ChangePassword`.

### [x] MVP-05-T04 — Add EN/AR Localization Keys
- **Files:** `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Action:** Add all keys listed in `spec.md` §5 (header/nav, Change Password, Users list/create/reset, Admin-only notice, session invalidation note, error codes).
- **Acceptance Criteria:**
  - 1:1 EN/AR parity verified by `SharedResourceTests`.

### [x] MVP-05-T05 — Add ViewModels, Controller Actions & Views
- **Files:**
  - `Models/UserManagementViewModels.cs`
  - `Controllers/AccountController.cs` (`ChangePassword` GET/POST)
  - `Controllers/UsersController.cs` (`Index`, `Create`, `SetActive`, `ResetPassword`)
  - `Views/Account/ChangePassword.cshtml`
  - `Views/Users/Index.cshtml`, `Create.cshtml`, `ResetPassword.cshtml`
- **Action:** Implement all UI screens with password policy hints, error feedback, cleared password inputs on failure, Admin-only notice, and self-reset redirect.
- **Acceptance Criteria:**
  - `ChangePassword` requires `[Authorize]`; `UsersController` requires `[Authorize(Policy = "AdminOnly")]`.
  - Global antiforgery active on all POST actions.
  - Clean `en-US` LTR and `ar-EG` RTL rendering (`dir="ltr"` on usernames/emails/timestamps).
  - Zero `Cashier` role options, zero public signup, zero user-delete buttons.

### [x] MVP-05-T06 — Wire Header Link, Sidebar Navigation & Icon
- **Files:** `Views/Shared/_AppHeader.cshtml`, `Navigation/SidebarNavigation.cs`, `Views/Shared/_AppSidebar.cshtml`
- **Action:** Add `Change Password` link in header for authenticated users; add Admin-only `Users` item under `Administration` group in sidebar + inline SVG icon `"admin-users"`.
- **Acceptance Criteria:**
  - Active highlight works on `/Users`, `/Users/Create`, `/Users/ResetPassword`.
  - Sidebar search discovers `Users` / `المستخدمون` in both EN and AR.

### [x] MVP-05-T07 — Write Tests & Verify Build
- **Status note:** `sp_getapplock` concurrency, token reset, lockout clear, `RefreshSignIn`, immediate deactivation sign-out, 5-min stamp invalidation, and zero token leakage verified on live `ClothingStoreERP_INT001_Test`. Compensating delete on `AddToRoleAsync` failure is implemented in code (not fault-injected on live SQL).
- **Files:** Workflow unit tests, controller tests, and isolated auth integration test verifying `ActiveUserCookieEvents` deactivation sign-out and password-reset sign-in.
- **Action:** Verify every edge case in `spec.md` §6; run Release build and full unit test suite.
- **Acceptance Criteria:**
  - Release build `0 Warning(s) / 0 Error(s)`.
  - All unit tests pass with zero `AUTH-001`–`AUTH-003` regressions.
