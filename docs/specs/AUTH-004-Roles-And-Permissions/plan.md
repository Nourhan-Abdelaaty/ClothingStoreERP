# Screen-Based Roles & Permissions — Implementation Plan

**Feature ID:** AUTH-004  
**Folder:** `docs/specs/AUTH-004-Roles-And-Permissions/`  
**Status:** Draft — Pending Approval (No Code Changes Yet)

---

## 1. Architecture Overview

```
Request -> Cookie Auth (ActiveUserCookieEvents: immediate IsActive check)
        -> [HasPermission("screen.<module>.<page>")]
           -> ScreenPermissionPolicyProvider (dynamic policy)
           -> ScreenPermissionAuthorizationHandler
              -> IScreenPermissionService (cached Role -> HashSet<string> from AspNetRoleClaims)
                 -> Invalidated immediately when a Role is edited/deleted
                 -> "Admin" role always granted all screens
        -> Controller Action
        -> SidebarNavigation & Search (filters items by allowed screen keys; hides empty groups)
```

---

## 2. Files Expected to Add / Change

### Phase 1: Application Layer (`ClothingStoreERP.Application`)
1. `Authentication/ScreenPermissions.cs` (new)
   - Static constants for the 31 screen keys matching `spec.md` §3.
   - `ScreenDefinition(string Key, string GroupKey, string LabelResourceKey)` and `ScreenGroupDefinition(string Key, string LabelResourceKey, IReadOnlyList<ScreenDefinition> Screens)`.
   - `ScreenPermissionCatalog` (`Groups`, `AllKeys`, `IsValid(key)`).
2. `Authentication/RoleManagementContracts.cs` (new)
   - `RoleSummaryResult(string Id, string Name, string? Description, bool IsSystemRole, int ScreenCount, int UserCount)`.
   - `RoleDetailsResult(string Id, string Name, string? Description, bool IsSystemRole, IReadOnlyList<string> ScreenKeys)`.
   - `CreateRoleInput(string Name, string? Description, IReadOnlyList<string> ScreenKeys)`.
   - `UpdateRoleInput(string RoleId, string Name, string? Description, IReadOnlyList<string> ScreenKeys)`.
   - `IRoleManagementWorkflow` (`GetRolesAsync`, `GetRoleAsync`, `CreateRoleAsync`, `UpdateRoleAsync`, `DeleteRoleAsync`).
   - `IScreenPermissionService` (`GetAllowedScreensAsync(ClaimsPrincipal user)`, `HasScreenAsync(ClaimsPrincipal user, string screenKey)`, `HasAnyScreenAsync(ClaimsPrincipal user, IReadOnlyList<string> screenKeys)`).
3. `Authentication/UserManagementContracts.cs` (update)
   - Include `string RoleId` & `string RoleName` on `UserSummaryResult`.
   - Accept `RoleId` in user creation (`CreateUserInput`) and add `UpdateUserAsync(UpdateUserInput input, string currentUserId, CancellationToken)` + `GetRolesForSelectionAsync(CancellationToken)`.

### Phase 2: Infrastructure Layer (`ClothingStoreERP.Infrastructure`)
4. `Identity/ApplicationRole.cs` (new) + `ApplicationDbContext.cs` + `ApplicationRoleConfiguration.cs` + EF Core migration (`AddRoleMetadata`)
   - Minimal extension on `IdentityRole`: `Description` (nullable string) and `IsSystemRole` (bool).
5. `Identity/IdentityAuthenticationWorkflow.cs` (update)
   - Remove the hardcoded `IsInRoleAsync(user, AdminRoleName)` restriction so any active user can sign in.
6. `Identity/ScreenPermissionService.cs` (new)
   - Implements `IScreenPermissionService` with `IMemoryCache` + instant `Invalidate()` called on every role create/edit/delete.
   - Reads `AspNetRoleClaims` (`ClaimType == "screen_permission"`).
   - `"Admin"` role always resolves to `ScreenPermissionCatalog.AllKeys`.
7. `Identity/IdentityRoleManagementWorkflow.cs` (new)
   - Role CRUD + `AspNetRoleClaims` sync inside transaction + cache invalidation.
   - Enforces `SystemRoleProtected` (`Admin`) and `RoleInUse` guards.
8. `Identity/IdentityUserManagementWorkflow.cs` (update)
   - Assign selected role on create (with compensating delete if role assignment fails).
   - Support updating `Email` & `Role` with `sp_getapplock` last-active-Admin guard when changing an active Admin to another role.
   - Rotate `SecurityStamp` when a user's role changes.
9. `Identity/InitialAdminProvisioner.cs` (update)
   - Ensure `"Admin"` role exists with `IsSystemRole = true` and **all screen permission claims** in `AspNetRoleClaims` when seeding the first user.
   - Do **not** seed any other roles.
10. `DependencyInjection.cs` (update)
    - Switch `AddRoles<IdentityRole>()` → `AddRoles<ApplicationRole>()`.
    - Register `IMemoryCache`, `IScreenPermissionService`, `IRoleManagementWorkflow`.

### Phase 3: Web Authorization & UI (`ClothingStoreERP.Web`)
11. `Authentication/HasScreenPermissionAttribute.cs`, `ScreenPermissionPolicyProvider.cs`, `ScreenPermissionAuthorizationHandler.cs` (new).
12. `Program.cs` (update)
    - Register policy provider & authorization handler.
    - Keep `"AdminOnly"` policy intact for compatibility.
    - On startup (idempotent, only if `"Admin"` role already exists): ensure `"Admin"` has `IsSystemRole = true` and all current screen keys.
13. `Models/RoleManagementViewModels.cs`, `Controllers/RolesController.cs`, `Views/Roles/Index.cshtml`, `Create.cshtml`, `Edit.cshtml`, `_ScreenChecklist.cshtml` (new).
14. `Models/UserManagementViewModels.cs`, `Controllers/UsersController.cs`, `Views/Users/Index.cshtml`, `Create.cshtml`, `Edit.cshtml` (update/new)
    - Add Role dropdown on Create, new Edit page, localized role badge in list, remove outdated MVP-05 single-role notice.

### Phase 4: Apply Screen Permissions to All Controllers & Sidebar
15. Replace class-level `[Authorize(Policy = "AdminOnly")]` with `[Authorize]` + action-level `[HasScreenPermission(...)]` (and `[HasAnyScreenPermission(...)]` on `Sales/LookupVariant`, `Sales/SearchVariants`) in:
    - `SalesController.cs`
    - `InventoryController.cs`
    - `PurchasingController.cs`
    - `CatalogController.cs`
    - `AccountingController.cs`
    - `ReportsController.cs` (`Index` redirects to first allowed report)
    - `UsersController.cs`
    - `InitialSetupController.cs` (`SetCutoverDate`, `ConfigureAccountingIntegration`)
16. `Navigation/SidebarNavigation.cs` & `Views/Shared/_AppSidebar.cshtml` (update)
    - Filter every item by its screen key; hide empty groups.
    - Add `Roles & Permissions` (`Navigation_Roles`) under `Administration` with icon `"admin-roles"`.
17. `Views/Account/AccessDenied.cshtml` — clear localized 403 page with link back to Home.
18. `Resources/SharedResource.resx` & `SharedResource.ar-EG.resx` — 1:1 EN/AR keys for Roles UI and error messages.

### Phase 5: Tests & Verification
19. Unit tests for `ScreenPermissionCatalog`, `IdentityRoleManagementWorkflow`, updated `IdentityUserManagementWorkflow`, and `SidebarNavigation` filtering/search.
20. Reflection test ensuring **every** protected action on every controller has explicit authorization (`[HasScreenPermission]`, `[HasAnyScreenPermission]`, `[Authorize]`, or `[AllowAnonymous]`).
21. Integration test verifying:
    - `/seed` creates first user with `Admin` role + all screens (and zero extra roles).
    - Custom role (e.g., POS-only) can log in, sees only POS in Sidebar, can open POS, gets `403` on Accounting/Users/Purchasing.
    - Editing a role's screens takes effect immediately on the next request.
