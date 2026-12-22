# Inventory Module — Implementation Tasks

**Feature ID:** INV-001  
**Folder:** `docs/specs/INV-001-Inventory-Management/`  
**Status:** Updated — Pending Final Review and Approval  
**Rule:** Work on one task at a time only after `spec.md`, `plan.md`, and `tasks.md` are approved. Do not modify Catalog entities, Catalog migrations, Identity schema, or authentication.

> **Verification Legend:**
> - **No DB:** Verifiable via `dotnet build` / `dotnet test` with no database connection.
> - **DB Required:** Requires an explicitly approved, isolated local `*_Test` SQL Server database target.

---

## Phase 1: Domain Model (No DB)

- [ ] **T-01: Add Inventory enums, quantity guard, and `Warehouse` entity**
  - **Depends on:** Approval of `spec.md`, `plan.md`, and `tasks.md`
  - **Verification:** No DB
  - **Scope:** Create `StockMovementType` (`OpeningBalance`, `ManualAdjustment`), `StockMovementDirection` (`Increase`, `Decrease`), `StockMovementSource` (`OpeningBalance`, `ManualAdjustment`, `Stocktake`), `StocktakeStatus` (`Draft`, `Posted`, `Cancelled`), shared `decimal(18,3)` scale (`<= 3`) validation helper, and `Warehouse` (`Id`, `Code`, `Name`, `IsDefault`, `IsActive`, `GetCodeComparisonKey()`) in `ClothingStoreERP.Domain.Inventory`. Zero EF/Identity references.

- [ ] **T-02: Add `StockBalance` entity with `decimal(18,3)` negative-stock invariant**
  - **Depends on:** T-01
  - **Verification:** No DB
  - **Scope:** Create `StockBalance` (`Id`, `WarehouseId`, `ProductId`, `ProductVariantId`, `QuantityOnHand` as `decimal`, `UpdatedAtUtc`, `ApplyMovement(direction, quantity, timestampUtc)`). Reject non-positive quantity, scale `> 3`, and decrease below `0`, exposing current `AvailableQuantity`.

- [ ] **T-03: Add immutable `StockMovement` entity with `SkuSnapshot`**
  - **Depends on:** T-01
  - **Verification:** No DB
  - **Scope:** Create `StockMovement` with private setters, zero mutators, dual `ProductId` + `ProductVariantId` references, required `SkuSnapshot`, `MovementType`, `Direction`, positive `Quantity` (`decimal`), `BalanceAfter` (`decimal`), `SourceType`, required `Reason`, optional `Notes`, nullable `OpeningBalanceBatchId` and `StocktakeSessionId`, `OccurredAtUtc`, `PerformedByUserId`, and computed `SignedQuantityDelta`. Factory methods for `OpeningBalance`, `ManualAdjustment`, and `StocktakeVariance`. (No `Reversal` type/fields in R1.)

- [ ] **T-04: Add `OpeningBalanceBatch` entity**
  - **Depends on:** T-03
  - **Verification:** No DB
  - **Scope:** Create `OpeningBalanceBatch` (`Id`, `WarehouseId`, `BatchNumber`, `Notes?`, `PostedAtUtc`, `PerformedByUserId`, `_movements`). Reject empty batch or duplicate `ProductVariantId` lines within the batch.

- [ ] **T-05: Add `StocktakeSession` and `StocktakeLine` entities**
  - **Depends on:** T-01
  - **Verification:** No DB
  - **Scope:** Create `StocktakeSession` (`Draft → Posted / Cancelled` state machine, start/post/cancel timestamps & user IDs, `_lines`) and `StocktakeLine` (`ProductId`, `ProductVariantId`, `SystemQuantitySnapshot` as `decimal`, nullable `PhysicalQuantity` as `decimal?` while drafting, computed `VarianceQuantity`, `AdjustmentMovementId?`, `Notes?`). Enforce scale `<= 3`, non-negative counts, non-null counts required to post, no duplicate variants, and terminal-state guards.

- [ ] **T-06: Write Inventory domain unit tests**
  - **Depends on:** T-01 to T-05
  - **Verification:** No DB
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Inventory/InventoryDomainTests.cs` covering `decimal(18,3)` fractional values and scale `> 3` rejection, zero/negative rejections, negative-stock rejection exposing available quantity, `SkuSnapshot` and `BalanceAfter` / `SignedQuantityDelta`, immutability surface, duplicate-SKU rejections, nullable `PhysicalQuantity` guard at post time, and Stocktake lifecycle transitions.

---

## Phase 2: Application Contracts & Use Cases (No DB)

- [ ] **T-07: Define Inventory application contracts**
  - **Depends on:** T-01 to T-05
  - **Verification:** No DB
  - **Scope:** Create `src/ClothingStoreERP.Application/Inventory/InventoryContracts.cs`: `InventoryOutcome` (incl. `InsufficientStock`), `InventoryError` (`Sku`, `decimal? RequestedQuantity`, `decimal? AvailableQuantity`, `decimal? CapturedQuantity`), `InventoryResult` / `InventoryResult<T>`, `PagedResult<T>` (default `PageSize = 25`), inputs (with optional `ProductId` for mismatch check only — never authoritative), search criteria (incl. `IncludeInactive`, stock state, Stocktake scope), DTOs (incl. `SkuSnapshot`, live `CurrentSku`, `PerformedByUserName`, Product-level stock totals, Product-level physical totals, `StocktakeDriftItem`), `IInventoryStore`, and `IInventoryUseCases`. Never expose `IQueryable`.

- [ ] **T-08: Implement `InventoryUseCases` with single `TimeProvider` timestamp source**
  - **Depends on:** T-07
  - **Verification:** No DB
  - **Scope:** Create `src/ClothingStoreERP.Application/Inventory/InventoryUseCases.cs`. Inject `TimeProvider` as the sole timestamp source and capture `operationTimestampUtc = _timeProvider.GetUtcNow()` **once** per command, passing it into `IInventoryStore`. Validate mandatory free-text reason, `decimal(18,3)` quantities (`> 0` for adjustments/opening balances; `>= 0` for stocktake counts), non-empty batches, duplicate SKU lines, non-empty acting user ID, `PageSize` bounds (default `25`), and `OperationCanceledException` → `Cancelled`.

- [ ] **T-09: Write Inventory use-case unit tests**
  - **Depends on:** T-08
  - **Verification:** No DB
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Inventory/InventoryUseCasesTests.cs` using fake `IInventoryStore` and fake `TimeProvider`. Verify single consistent timestamp propagation, `decimal(18,3)` validations, `InsufficientStock` payload, mandatory free-text reason, inactive SKU rules (blocked for Opening Balance, allowed for Adjustment/Stocktake), repeat Opening Balance rejection, `ProductVariantMismatch`, `StocktakeBalanceDrifted`, `DefaultWarehouseMissing`, default page size `25`, and cancellation handling.

---

## Phase 3: Infrastructure Persistence, Store, Migration & Seed

- [ ] **T-10: Add EF Core entity configurations and constants**
  - **Depends on:** T-01 to T-05
  - **Verification:** No DB
  - **Scope:** Create `InventoryModelConstants.cs` and 6 `IEntityTypeConfiguration<T>` classes under `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Inventory/`: `WarehouseConfiguration`, `StockBalanceConfiguration`, `StockMovementConfiguration`, `OpeningBalanceBatchConfiguration`, `StocktakeSessionConfiguration`, `StocktakeLineConfiguration`. Configure `decimal(18,3)` (`HasPrecision(18, 3)`), `ValueGeneratedNever()`, `DeleteBehavior.Restrict`, `Latin1_General_100_BIN2` on `Warehouse.NormalizedCode`, filtered unique `IX_Warehouses_IsDefault` (`WHERE [IsDefault] = 1` — at most one), `UX_StockBalances_WarehouseId_ProductVariantId`, filtered unique `UX_StockMovements_OpeningBalance_Warehouse_Variant` (`WHERE [MovementType] = 1`), `RowVersion`, all `CHECK` constraints, and query indexes. No DB trigger in R1.

- [ ] **T-11: Update `ApplicationDbContext` with Inventory `DbSet`s and immutability guard**
  - **Depends on:** T-10
  - **Verification:** No DB
  - **Scope:** Add the 6 `DbSet`s to `ApplicationDbContext.cs`. Add `ApplyInventoryNormalizedKeys()` (for `Warehouse.NormalizedCode`) and `GuardStockMovementImmutability()` (throws `InvalidOperationException` on `EntityState.Modified` or `EntityState.Deleted` for `StockMovement`) to `SaveChanges` / `SaveChangesAsync`. Preserve existing Identity and Catalog behavior unchanged.

- [ ] **T-12: Implement `InventoryStore` with unified `sp_getapplock` helper and drift checks**
  - **Depends on:** T-07, T-11
  - **Verification:** No DB (compile/cancel/error-mapper/lock-result helper); SQL behavior verified in Phase 5
  - **Scope:** Create `src/ClothingStoreERP.Infrastructure/Inventory/InventoryStore.cs` (`internal sealed class`). Implement:
    - `ResolveDefaultWarehouseIdAsync` (never creates a warehouse; returns `DefaultWarehouseMissing` when absent).
    - Unified `AcquireVariantLocksAsync` helper used by **all** stock-changing operations: deduplicated ascending `ProductVariantId` order, exclusive transaction-owned `sp_getapplock`, **explicit return-code validation (`>= 0`)**, aborting and rolling back on any negative/timeout/null result via a testable internal `MapAppLockResult(object? result)` helper.
    - Server-side derivation of `ProductId`, `SkuSnapshot`, and active flags from persisted `ProductVariant` (`EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn)`), rejecting any mismatched client-supplied `ProductId`.
    - Inactive SKU enforcement (block Opening Balance; allow Adjustment, Stocktake, and History).
    - Repeat Opening Balance check (inside lock) + unique filtered index fallback.
    - Stocktake pre-posting drift check comparing live balance vs. `SystemQuantitySnapshot` for every line; reject with `StocktakeBalanceDrifted` and live quantities on mismatch; retain zero-variance lines without movements.
    - `AsNoTracking()` projected queries with paging (default `25`), active SKUs incl. `0` stock, Product-level `SUM(QuantityOnHand)`, and `AspNetUsers.UserName` join via `PerformedByUserId`.
    - `RollbackSafelyAsync`, `ChangeTracker.Clear()` on failure/cancellation, and `MapSqlError` (`2601`, `2627`, `547`). Zero `DateTime.UtcNow`/`DateTimeOffset.UtcNow` calls.

- [ ] **T-13: Register Inventory services and `TimeProvider` in `DependencyInjection.cs`**
  - **Depends on:** T-08, T-12
  - **Verification:** No DB
  - **Scope:** Register `services.TryAddSingleton(TimeProvider.System)`, `AddScoped<IInventoryStore, InventoryStore>()`, and `AddScoped<IInventoryUseCases, InventoryUseCases>()` in `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`.

- [ ] **T-14: Write no-DB Inventory persistence model tests**
  - **Depends on:** T-10 to T-13
  - **Verification:** No DB
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Inventory/InventoryPersistenceModelTests.cs` verifying DI lifetimes, `TimeProvider` registration, no `*Repository`/`*UnitOfWork`, Identity + Catalog schemas untouched, `decimal(18,3)` precision/scale, `ValueGenerated.Never`, `DeleteBehavior.Restrict`, filtered unique indexes (`IsDefault`, `OpeningBalance`), check constraints, `RowVersion`, `MapSqlError`, `MapAppLockResult` (0, 1 vs. -1, -2, -3, -999, null), `ApplyInventoryNormalizedKeys`, `GuardStockMovementImmutability`, and `ChangeTracker.Clear()` on cancellation.

- [ ] **T-15: Generate and review additive EF Core migration (`InventoryFoundation`)**
  - **Depends on:** T-14
  - **Verification:** No DB (generation & review only; do **not** apply yet)
  - **Scope:** Generate `InventoryFoundation` under `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/`. Review `Up`/`Down`, designer metadata, and `ApplicationDbContextModelSnapshot.cs` to verify zero changes to Identity or Catalog tables, zero DB triggers, and correct `decimal(18,3)` / filtered unique / check constraints.

- [ ] **T-16: Implement `IDefaultWarehouseSetupWorkflow` and `DefaultWarehouseProvisioner` for centralized `/seed`**
  - **Depends on:** T-10, T-11, T-13, T-15
  - **Verification:** No DB (unit tests for availability/lock-result mapping & DI); SQL behavior verified in T-23
  - **Scope:** Add `IDefaultWarehouseSetupWorkflow` (`CheckAvailabilityAsync`, `ProvisionAsync`, outcome/availability enums mirroring `IInitialAdminSetupWorkflow`) in `src/ClothingStoreERP.Application/Inventory/` and `DefaultWarehouseProvisioner` in `src/ClothingStoreERP.Infrastructure/Inventory/` (explicit transaction, exclusive `sp_getapplock` `"ClothingStoreERP:INV-001:DefaultWarehouse"` checking return code `>= 0`, idempotent `NoOp` if an active default warehouse already exists, inserts `Warehouse("MAIN", "Main Warehouse", isDefault: true, isActive: true)` otherwise, rollback + `ChangeTracker.Clear()` on failure/cancellation). Register in `Infrastructure/DependencyInjection.cs`. Leave `ClothingStoreERP.Seed` CLI untouched.

---

## Phase 4: Web UI, Navigation & Localization (No DB)

- [ ] **T-17: Add paired `en-US` and `ar-EG` Inventory and `/seed` Warehouse localization keys**
  - **Depends on:** Approval of `spec.md` Section 11
  - **Verification:** No DB (`SharedResourceTests`)
  - **Scope:** Add all `Inventory_*` and `InitialSetup_DefaultWarehouse*` keys (excluding deferred reversal/low-stock/costing keys) with exact 1:1 parity to `SharedResource.resx` and `SharedResource.ar-EG.resx`.

- [ ] **T-18: Create Inventory ViewModels**
  - **Depends on:** T-07, T-17
  - **Verification:** No DB
  - **Scope:** Create `src/ClothingStoreERP.Web/Models/InventoryViewModels.cs` with `decimal(18,3)` fields, localized validation attributes, default page size `25`, Balance Search, Product Stock, Movement Search, Manual Adjustment (mandatory free-text reason), Opening Balance Batch Create/List/Details, and Stocktake Create (all active / subset) / Count / Refresh / List / Details.

- [ ] **T-19: Implement `InventoryController`**
  - **Depends on:** T-08, T-17, T-18
  - **Verification:** No DB
  - **Scope:** Create `src/ClothingStoreERP.Web/Controllers/InventoryController.cs` with `[Authorize(Policy = "AdminOnly")]`. Resolve acting user solely from `User.FindFirstValue(ClaimTypes.NameIdentifier)`. Handle `DefaultWarehouseMissing` cleanly on reads and writes, map `InsufficientStock` (SKU, requested, available) and `StocktakeBalanceDrifted` (SKU, captured, latest live balance) to localized messages. Keep controller free of business/EF logic.

- [ ] **T-20: Build Inventory Razor views and `inventory.js`**
  - **Depends on:** T-18, T-19
  - **Verification:** No DB (build/render; browser/UI verified in Phase 5)
  - **Scope:** Create `Views/Inventory/*.cshtml` (`Index`, `Product`, `Movements`, `Adjust`, `OpeningBalances`, `CreateOpeningBalance`, `OpeningBalanceDetails`, `Stocktakes`, `CreateStocktake`, `StocktakeDetails`, `_InventoryAlerts`) and `wwwroot/js/inventory.js` (dynamic multi-SKU lines for Opening Balance and client-side live variance/Product-total preview on Stocktake, `step="0.001"` decimal inputs). Full RTL (`ar-EG`) and LTR (`en-US`) support.

- [ ] **T-21: Integrate Default Warehouse into centralized `/seed`, add Admin-only Inventory sidebar group**
  - **Depends on:** T-16, T-17, T-19
  - **Verification:** No DB
  - **Scope:**
    - Extend `InitialSetupController.cs` with `IDefaultWarehouseSetupWorkflow`, populating read-only warehouse status on `GET /seed` and adding explicit `[HttpPost("warehouse")]` (`[ValidateAntiForgeryToken]`, `[EnableRateLimiting("InitialSetup")]`). Preserve `GET /seed` and `POST /seed` Admin bootstrap behavior and all `/seed` middleware security protections unchanged.
    - Extend `InitialSetupViewModel.cs` and `Views/InitialSetup/Index.cshtml` to render `/seed` as the centralized Seed Management page with independent sections: **Initial Admin Account** (existing) and **Inventory Default Warehouse** (new, available even after Admin exists).
    - Update `SidebarNavigation.cs` and `Views/Shared/_AppSidebar.cshtml` to add the Admin-only Inventory group (`Index`, `Movements`, `OpeningBalances`, `Stocktakes`).

- [ ] **T-22: Write Web unit tests and update `SidebarNavigationTests`**
  - **Depends on:** T-17 to T-21
  - **Verification:** No DB
  - **Scope:** Add `tests/ClothingStoreERP.UnitTests/Inventory/InventoryViewModelTests.cs`, add unit tests for `InitialSetupController`'s `/seed` Warehouse status & `POST /seed/warehouse` outcomes (preserving existing Admin bootstrap tests in `InitialSetupWebWorkflowTests`), update exact-count assertions in `SidebarNavigationTests.cs` + add Inventory route activation tests, and verify `SharedResourceTests` passes with full `ar-EG` / `en-US` parity.

---

## Phase 5: SQL Server & End-to-End Integration Verification (DB Required)

> **Guardrail:** Create `Inv001SqlServerFactAttribute` requiring `INV001_APPROVED_TEST_CONNECTION` pointing to an explicitly approved local `*_Test` SQL Server database with Integrated Security.

- [ ] **T-23: Apply `InventoryFoundation` migration and verify centralized `/seed` Warehouse provisioning on `*_Test` DB**
  - **Depends on:** T-15, T-16, T-21 (and explicit approval of exact test target)
  - **Verification:** DB Required
  - **Scope:** Apply migration to approved `*_Test` DB only; confirm Identity and Catalog tables remain intact; verify missing-warehouse behavior **before** provisioning (no warehouse created on GET); trigger `POST /seed/warehouse` via the token-authenticated `/seed` session (both unprovisioned → `Created` and repeated/concurrent → `NoOp`); confirm existing Admin bootstrap flow and all `/seed` security checks (HTTPS, access token, session, antiforgery, rate limit, security headers) remain enforced.

- [ ] **T-24: Write & run SQL Server persistence, atomicity, concurrency, and drift tests**
  - **Depends on:** T-23
  - **Verification:** DB Required
  - **Scope:** Add `tests/ClothingStoreERP.IntegrationTests/Inventory/InventoryPersistenceSqlTests.cs` verifying:
    - `decimal(18,3)` fractional persistence, unique filtered indexes (`IX_Warehouses_IsDefault`, `UX_StockMovements_OpeningBalance_Warehouse_Variant`), and `CHECK` constraints (`547`).
    - Opening Balance batch full rollback when any line fails, is inactive, or already has an Opening Balance.
    - Manual Adjustment atomicity, `SkuSnapshot` preserved after `Product.ChangeVariantSku`, `ProductId` always derived from persisted variant, and `InsufficientStock` leaving balance/ledger untouched.
    - **Concurrent stock-out test** (parallel decreases exceeding stock → one succeeds, balance stays `>= 0`, no lost update).
    - **Concurrent first-time `StockBalance` insert test** (parallel operations on an uninitialized SKU → serialized cleanly via `sp_getapplock`, no duplicate balance row, duplicate Opening Balance rejected).
    - **Lock failure/timeout abort test** (verify negative `sp_getapplock` result aborts cleanly with rollback).
    - **Stocktake drift test** (reject posting when live balance differs from captured snapshot, returning latest live balance; verify Refresh + Recount + Post succeeds; retain zero-variance lines without movements; existing movements untouched).
    - Single consistent `TimeProvider` timestamp across batch/session headers, movements, and balances.
    - `StockMovement` immutability guard in `ApplicationDbContext` throws `InvalidOperationException`.

- [ ] **T-25: Write & run Inventory MVC UI integration tests**
  - **Depends on:** T-23, T-20
  - **Verification:** DB Required
  - **Scope:** Add `tests/ClothingStoreERP.IntegrationTests/Inventory/InventoryUiIntegrationTests.cs` covering `AdminOnly` enforcement (`302` anonymous, `403` non-Admin), antiforgery protection, default page size `25` with zero-stock active SKUs, `DefaultWarehouseMissing` banner without side effects, end-to-end Opening Balance / Adjustment / Ledger / Stocktake workflows, and localized `ar-EG` / `en-US` `InsufficientStock` and `StocktakeBalanceDrifted` errors.

---

## Phase 6: Final Build & Regression Verification

- [ ] **T-26: Full solution build and regression test pass**
  - **Depends on:** T-22 (and T-24/T-25 once test target approved)
  - **Verification:** No DB (build/unit tests); DB Required (guarded SQL tests)
  - **Scope:** Run `dotnet build` and relevant xUnit suites; confirm zero regressions in Auth, Localization, Layout, and Catalog; confirm `git diff` touches only INV-001 files.

---

## Cross-Reference — Accounting Integration (`ACC-001` Phase 9)

Inventory GL integration (`ACC-001` Phase 9, Tasks `9.0`–`9.2b` covering `DEC-09-01` Option A + Option 1, `DEC-09-02`, and `DEC-09-03`) is **formally CLOSED** (`6/6` SQL tests passed on isolated `ClothingStoreERP_ACC001_Test`; all 3 integration flags `false`). Preserved informational items: global cross-module GL reconciliation with all 3 flags active remains pending; `12` legacy uncosted `StockBalance` rows remain untouched; `16` pre-existing `InitialSetupWebWorkflowTests` failures remain baseline exclusions. Tracked in [ACC-001 `tasks.md`](../ACC-001-accounting/tasks.md).
