# Minimal User Management & Change Password UI — Implementation Plan

**Feature ID:** MVP-05  
**Folder:** `docs/specs/MVP-05-user-management-password-ui/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 5 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → `MVP-02` → **`MVP-05`**)

---

## 1. Files Expected to Change

### Application Layer (New Clean Contracts — Business Logic Outside Controllers)
1. `src/ClothingStoreERP.Application/Authentication/UserManagementContracts.cs` (new)
   - `UserManagementOutcome` (`Succeeded`, `ValidationFailed`, `Conflict`, `NotFound`, `ForbiddenRule`, `Failure`).
   - `UserManagementError(string Code, string? Field = null, string? Message = null)`.
   - `UserManagementResult` & `UserManagementResult<T>`.
   - `UserSummaryResult(string Id, string UserName, string? Email, bool IsActive, bool IsLockedOut, DateTimeOffset? LockoutEndUtc, bool IsAdmin)`.
   - `CreateAdminUserInput(string UserName, string Email, string Password)`.
   - `ResetUserPasswordInput(string UserId, string NewPassword, bool UnlockAccount)`.
   - `IUserManagementWorkflow`:
     - `ChangeOwnPasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken)`
     - `GetUsersAsync(CancellationToken)`
     - `GetUserAsync(string userId, CancellationToken)`
     - `CreateAdminUserAsync(CreateAdminUserInput input, CancellationToken)`
     - `SetUserActiveAsync(string targetUserId, bool isActive, string currentUserId, CancellationToken)`
     - `ResetPasswordAsync(ResetUserPasswordInput input, string currentUserId, CancellationToken)`

### Infrastructure Layer
2. `src/ClothingStoreERP.Infrastructure/Identity/IdentityUserManagementWorkflow.cs` (new)
   - Uses `UserManager<ApplicationUser>`, `RoleManager<IdentityRole>`, `SignInManager<ApplicationUser>`, and `ApplicationDbContext` (for transactional last-active-Admin guard).
   - Implements compensating delete if `AddToRoleAsync` fails on user creation.
   - Maps Identity error codes cleanly to stable `UserManagementError.Code` values (no raw exception leaks, no password logging).
   - Refreshes sign-in cookie on `ChangeOwnPasswordAsync` via `SignInManager.RefreshSignInAsync`.
   - On `ResetPasswordAsync`: validates password via Identity password validators, resets using standard `GeneratePasswordResetTokenAsync` + `ResetPasswordAsync` APIs (never exposing reset tokens to browser or logs; no email workflow), updates security stamp, and optionally clears lockout.
3. `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
   - Register `services.AddScoped<IUserManagementWorkflow, IdentityUserManagementWorkflow>();`.
   - Add `.AddDefaultTokenProviders()` on `AddIdentityCore<ApplicationUser>(...)` (approved decision).
4. `src/ClothingStoreERP.Web/Program.cs`
   - Configure `builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(5));` (approved decision; preserves immediate `IsActive` deactivation check in `ActiveUserCookieEvents`).

### Web Layer
5. `src/ClothingStoreERP.Web/Models/UserManagementViewModels.cs` (new)
   - `ChangePasswordViewModel` (`CurrentPassword`, `NewPassword`, `ConfirmPassword`).
   - `UserListViewModel` (`Users`, `CurrentUserId`).
   - `CreateUserViewModel` (`UserName`, `Email`, `Password`, `ConfirmPassword`).
   - `ResetUserPasswordViewModel` (`UserId`, `UserName`, `Email`, `IsCurrentlyLockedOut`, `NewPassword`, `ConfirmPassword`, `UnlockAccount`).
6. `src/ClothingStoreERP.Web/Controllers/AccountController.cs`
   - Inject `IUserManagementWorkflow`.
   - Add `[Authorize] [HttpGet] ChangePassword()` and `[Authorize] [HttpPost] ChangePassword(ChangePasswordViewModel model, CancellationToken)`.
   - Clear all password fields from `ModelState` and model on error.
7. `src/ClothingStoreERP.Web/Controllers/UsersController.cs` (new)
   - `[Authorize(Policy = "AdminOnly")]`.
   - `GET Index`, `GET Create`, `POST Create`, `POST SetActive`, `GET ResetPassword(string id)`, `POST ResetPassword`.
   - Redirects self-reset cleanly to `Account/ChangePassword`.
8. `src/ClothingStoreERP.Web/Views/Account/ChangePassword.cshtml` (new).
9. `src/ClothingStoreERP.Web/Views/Users/Index.cshtml`, `Create.cshtml`, `ResetPassword.cshtml` (new).
10. `src/ClothingStoreERP.Web/Views/Shared/_AppHeader.cshtml` — add compact localized `Change Password` link next to Language Switch / Logout for authenticated users.
11. `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs` — add `Administration` group (Admin-only) containing `Users` item (actions: `Index`, `Create`, `ResetPassword`), plus icon mapping `"admin-users"`.
12. `src/ClothingStoreERP.Web/Views/Shared/_AppSidebar.cshtml` — add SVG case `"admin-users"` in `RenderIcon`.
13. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`.

### Tests
14. `tests/ClothingStoreERP.UnitTests/Identity/IdentityUserManagementWorkflowTests.cs` (new) — or integration test using EF Core / Identity stores verifying:
    - `ChangeOwnPasswordAsync` success, wrong current password, weak password.
    - `CreateAdminUserAsync` assigns `"Admin"` role and `IsActive = true`, rejects duplicate username/email, compensates on role assignment failure.
    - `SetUserActiveAsync` blocks self-deactivation, blocks last active Admin deactivation, permits deactivation when >=2 active Admins exist, allows reactivation.
    - `ResetPasswordAsync` rejects self-reset, updates password + security stamp, clears lockout when requested.
15. `tests/ClothingStoreERP.UnitTests/Web/AccountAndUsersControllerTests.cs` (new) — verifies `[Authorize]`, `[Authorize(Policy = "AdminOnly")]`, password clearing on error, self-reset redirect, error localization mapping.
16. `tests/ClothingStoreERP.IntegrationTests/Auth/` (new or extend existing `AUTH-003` test) — verifies deactivated user cookie is immediately rejected by `ActiveUserCookieEvents`, and password reset works end-to-end (old password fails, new password succeeds, lockout cleared, no token exposed in HTTP response, and `SecurityStampValidatorOptions.ValidationInterval == TimeSpan.FromMinutes(5)`).

---

## 2. Implementation Sequence

1. Check existing `AUTH-001` / `AUTH-002` / `AUTH-003` tests and verify adding `.AddDefaultTokenProviders()` causes zero regressions.
2. Add `UserManagementContracts.cs` (`Application`).
3. Implement `IdentityUserManagementWorkflow.cs` and DI registration (`Infrastructure`).
4. Add EN/AR localization keys and verify `SharedResourceTests`.
5. Add ViewModels, `AccountController.ChangePassword`, `UsersController`, and Razor views.
6. Wire `_AppHeader.cshtml`, `SidebarNavigation.cs`, and `_AppSidebar.cshtml`.
7. Write unit + controller + auth-revocation integration tests.
8. Run Release build and full unit test suite (plus approved isolated auth integration tests).

---

## 3. Verification Strategy

- Confirm **zero** `Cashier` role or public registration endpoints exist.
- Confirm every password form enforces the exact 12-char / upper / lower / digit policy from `Infrastructure/DependencyInjection.cs:34–38`.
- Confirm zero passwords or reset tokens appear in logs or rendered HTML after POST error.
- Confirm `ActiveUserCookieEvents` signs out a deactivated user on their very next protected request.
- Confirm Release build `0 Warning(s) / 0 Error(s)` and `SharedResourceTests` green.
