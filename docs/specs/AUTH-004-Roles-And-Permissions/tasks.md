# Screen-Based Roles & Permissions — Tasks

**Feature ID:** AUTH-004  
**Folder:** `docs/specs/AUTH-004-Roles-And-Permissions/`  
**Status:** Implemented — Verified (Release Build `0 Warning(s) / 0 Error(s)`, Unit & Reflection Tests Green)

---

## Ordered Implementation Tasks

### [ ] AUTH-004-T01 — Define Screen Permission Catalog & Application Contracts
- **Files:**
  - `src/ClothingStoreERP.Application/Authentication/ScreenPermissions.cs`
  - `src/ClothingStoreERP.Application/Authentication/RoleManagementContracts.cs`
  - `src/ClothingStoreERP.Application/Authentication/UserManagementContracts.cs`
- **Action:** Define all 31 screen keys grouped identically to `SidebarNavigation.cs`, `IRoleManagementWorkflow`, `IScreenPermissionService`, and extend `IUserManagementWorkflow` for role selection & user editing.
- **Acceptance Criteria:**
  - Zero duplicate screen keys.
  - Clean Application layer with zero EF/Identity references.

### [ ] AUTH-004-T02 — Add `ApplicationRole` Metadata & EF Core Migration
- **Files:**
  - `src/ClothingStoreERP.Infrastructure/Identity/ApplicationRole.cs`
  - `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs`
  - `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/ApplicationRoleConfiguration.cs`
  - EF Core migration (`AddRoleMetadata`)
- **Action:** Add `Description` and `IsSystemRole` to `ApplicationRole : IdentityRole` and generate additive migration.
- **Acceptance Criteria:**
  - Applies cleanly on existing database without data loss.

### [ ] AUTH-004-T03 — Implement `ScreenPermissionService`, Fix Non-Admin Login & Update Seed
- **Files:**
  - `src/ClothingStoreERP.Infrastructure/Identity/ScreenPermissionService.cs`
  - `src/ClothingStoreERP.Infrastructure/Identity/IdentityAuthenticationWorkflow.cs`
  - `src/ClothingStoreERP.Infrastructure/Identity/InitialAdminProvisioner.cs`
  - `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
- **Action:**
  - Implement cached `IScreenPermissionService` with instant invalidation.
  - Allow any active user to sign in (`IdentityAuthenticationWorkflow.cs:45`).
  - Ensure `/seed` creates `"Admin"` with `IsSystemRole = true` and **all screen claims**, assigning it to the first user (no extra seeded roles).
- **Acceptance Criteria:**
  - Only the `"Admin"` role exists after fresh seed.
  - Existing `"Admin"` role automatically holds all 31 screens.

### [ ] AUTH-004-T04 — Implement `IdentityRoleManagementWorkflow` & Upgrade `IdentityUserManagementWorkflow`
- **Files:**
  - `src/ClothingStoreERP.Infrastructure/Identity/IdentityRoleManagementWorkflow.cs`
  - `src/ClothingStoreERP.Infrastructure/Identity/IdentityUserManagementWorkflow.cs`
- **Action:** Role CRUD + claim sync + cache invalidation + `SystemRoleProtected`/`RoleInUse` guards; user create/edit with selected role + `sp_getapplock` last-active-Admin guard on role change.
- **Acceptance Criteria:**
  - Cannot delete or strip screens from `Admin`.
  - Cannot delete a role assigned to users.
  - Cannot move the last active `Admin` to another role.

### [ ] AUTH-004-T05 — Add Dynamic Screen Authorization & EN/AR Localization
- **Files:**
  - `src/ClothingStoreERP.Web/Authentication/HasScreenPermissionAttribute.cs`
  - `src/ClothingStoreERP.Web/Authentication/ScreenPermissionPolicyProvider.cs`
  - `src/ClothingStoreERP.Web/Authentication/ScreenPermissionAuthorizationHandler.cs`
  - `src/ClothingStoreERP.Web/Program.cs`
  - `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`
- **Action:** Wire policy provider/handler, idempotent Admin claim sync, and 1:1 EN/AR localization keys.
- **Acceptance Criteria:**
  - `SharedResourceTests` passes.
  - Unauthorized AJAX/JSON endpoints return clean `403`.

### [ ] AUTH-004-T06 — Build Roles Screen (`/Roles`) & Upgrade Users Screen (`/Users`)
- **Files:**
  - `Models/RoleManagementViewModels.cs`, `Controllers/RolesController.cs`, `Views/Roles/*`
  - `Models/UserManagementViewModels.cs`, `Controllers/UsersController.cs`, `Views/Users/Index.cshtml`, `Create.cshtml`, `Edit.cshtml`
- **Action:** Build simple Roles list + Create/Edit screen checklist (with Select All / per-module toggle); add Role dropdown to Create User & new Edit User page.
- **Acceptance Criteria:**
  - Clean EN LTR and AR RTL rendering.
  - Global antiforgery active on all POST actions.

### [ ] AUTH-004-T07 — Apply Screen Permissions to All Controllers & Update Sidebar
- **Files:**
  - All protected controllers (`Sales`, `Inventory`, `Purchasing`, `Catalog`, `Accounting`, `Reports`, `Users`, `InitialSetup`)
  - `Navigation/SidebarNavigation.cs`, `Views/Shared/_AppSidebar.cshtml`, `Views/Account/AccessDenied.cshtml`
- **Action:** Replace `AdminOnly` with `[HasScreenPermission(...)]` across all actions; filter Sidebar & Search by allowed screens; hide empty groups; add `Roles & Permissions` link.
- **Acceptance Criteria:**
  - Users only see their assigned screens in the Sidebar.
  - Direct URL access to unassigned screens returns `403`.

### [ ] AUTH-004-T08 — Write Tests & Verify Build
- **Files:** Unit tests, controller reflection test, and RBAC integration tests.
- **Action:** Verify fresh seed (`Admin` only), custom role login & sidebar filtering, immediate permission update, guards, Release build `0 Warning(s) / 0 Error(s)`.
- **Acceptance Criteria:**
  - All unit and integration tests pass with zero regressions.
