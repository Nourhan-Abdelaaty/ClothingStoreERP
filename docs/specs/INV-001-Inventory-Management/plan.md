# Inventory Module — Technical Implementation Plan

**Feature ID:** INV-001  
**Folder:** `docs/specs/INV-001-Inventory-Management/`  
**Status:** Updated — Pending Final Review and Approval  
**Depends On:** `docs/specs/INV-001-Inventory-Management/spec.md`

---

## 1. Architectural Approach

INV-001 adheres strictly to the approved repository architecture (`ARC-001`, `CAT-001`):

- **Single `ApplicationDbContext`** in Infrastructure (no second `DbContext`).
- **No generic repository**, **no generic Unit of Work**, **no new NuGet packages**, and **no speculative abstractions**.
- Module-specific persistence port `IInventoryStore` in `ClothingStoreERP.Application.Inventory`, implemented as `internal sealed class InventoryStore` in `ClothingStoreERP.Infrastructure.Inventory`.
- Application use cases in `InventoryUseCases : IInventoryUseCases` using discriminated outcomes (`InventoryOutcome`), structured errors (`InventoryError`), and a single injected `TimeProvider`.
- Thin MVC controller `InventoryController` protected by `[Authorize(Policy = "AdminOnly")]` with global antiforgery validation (zero business or EF Core logic in controllers).
- Zero changes to Catalog entities, Catalog tables, existing migrations, Identity schema, or authentication.

### Layer Placement

| Layer | Namespace / Path | Responsibility |
|---|---|---|
| **Domain** | `ClothingStoreERP.Domain.Inventory` | `Warehouse`, `StockBalance`, `StockMovement`, `OpeningBalanceBatch`, `StocktakeSession`, `StocktakeLine`, enums (`StockMovementType`, `StockMovementDirection`, `StockMovementSource`, `StocktakeStatus`), `decimal(18,3)` scale/sign guards, and immutable movement design. |
| **Application** | `ClothingStoreERP.Application.Inventory` | `InventoryContracts.cs` (`InventoryOutcome`, `InventoryError`, `InventoryResult`, inputs, search/paging criteria, DTOs, `IInventoryStore`, `IInventoryUseCases`), `InventoryUseCases.cs`, `IDefaultWarehouseSetupWorkflow.cs`. |
| **Infrastructure** | `ClothingStoreERP.Infrastructure.Inventory` + `Persistence/Configurations/Inventory/` + `Persistence/Migrations/` | `InventoryStore.cs` (unified locking helper, atomic transactions, `MapSqlError`, projected queries), `DefaultWarehouseProvisioner.cs` (idempotent transaction + `sp_getapplock`), `InventoryModelConstants.cs`, 6 `IEntityTypeConfiguration<T>` classes, `ApplicationDbContext` updates, DI registration, single additive migration `InventoryFoundation`. |
| **Web** | `ClothingStoreERP.Web` | `InventoryController.cs`, `Models/InventoryViewModels.cs`, `Views/Inventory/*.cshtml`, `wwwroot/js/inventory.js`, `SidebarNavigation.cs` + `_AppSidebar.cshtml`, `SharedResource.resx` & `SharedResource.ar-EG.resx`, plus centralized `/seed` integration (`InitialSetupController.cs` `POST /seed/warehouse`, `InitialSetupViewModel.cs`, `Views/InitialSetup/Index.cshtml`). |
| **Tests** | `UnitTests/Inventory/` + `IntegrationTests/Inventory/` | Pure unit tests (no DB) and explicitly guarded SQL Server integration tests (`INV001_APPROVED_TEST_CONNECTION`). |

---

## 2. Existing Code Impact & Architectural Findings

### Minimal Touchpoints on Existing Files

1. `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs`
   - Add `DbSet`s: `Warehouses`, `StockBalances`, `StockMovements`, `OpeningBalanceBatches`, `StocktakeSessions`, `StocktakeLines`.
   - Call `ApplyInventoryNormalizedKeys()` (for `Warehouse.NormalizedCode`) and `GuardStockMovementImmutability()` (throws `InvalidOperationException` if any `StockMovement` entry is `EntityState.Modified` or `EntityState.Deleted`) in `SaveChanges` / `SaveChangesAsync`.
   - Existing `OnModelCreating` already calls `ApplyConfigurationsFromAssembly`, discovering new configurations automatically.
2. `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
   - Register `services.TryAddSingleton(TimeProvider.System)` (allowing tests to substitute fake time).
   - Register `services.AddScoped<IInventoryStore, InventoryStore>()`, `services.AddScoped<IInventoryUseCases, InventoryUseCases>()`, and `services.AddScoped<IDefaultWarehouseSetupWorkflow, DefaultWarehouseProvisioner>()`.
3. `src/ClothingStoreERP.Web/Controllers/InitialSetupController.cs`, `Models/InitialSetupViewModel.cs`, `Views/InitialSetup/Index.cshtml`
   - Evolve the existing `/seed` page into NourERP's single centralized **Seed Management** page hosting independent module sections (Initial Admin Account preserved unchanged + Inventory Default Warehouse via `POST /seed/warehouse`).
   - All existing `/seed` security checks (`InitialSetupAuthorizationMiddleware`, `InitialSetupSecurityHeadersMiddleware`, `InitialSetup` rate limiter, antiforgery) remain untouched and automatically cover `/seed/warehouse` via `StartsWithSegments("/seed")`.
4. `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs` & `Views/Shared/_AppSidebar.cshtml`
   - Add Admin-only Inventory navigation group (Stock Balances, Movements, Opening Balances, Stocktaking) and SVG icons.
5. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`
   - Add exact 1:1 paired `Inventory_*` and `InitialSetup_DefaultWarehouse*` keys.
6. `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs`
   - Update exact group-count assertions (`groups.Count == 2` → `3` for Admin) and add Inventory route activation tests.
7. **Untouched:** `ClothingStoreERP.Seed` CLI project, `Domain.Catalog.*`, `Application.Catalog.*`, `CatalogStore`, `CatalogController`, all Catalog tables, Identity schema, authentication middleware/cookies, and existing migrations (`20261128205347_IdentityFoundationInitial`, `20261216150732_CatalogFoundation`).

### Architectural Risks & Safeguards

| Finding | Risk / Impact | Mitigation |
|---|---|---|
| **EF Core / Identity / Mvc.Testing packages in `Domain.csproj` and `Application.csproj`** | Violates strict `ARC-001` dependency boundary (unused by source code). | Do not reference those packages in Inventory Domain/Application. Track cleanup separately; do not touch in INV-001. |
| **`ProductVariant` has no public `ProductId` property** | `ProductId` is an EF shadow column (`"ProductId"`). | Use `EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn)` inside `InventoryStore` (same pattern as `CatalogStore.cs:174`). |
| **`Product.ChangeVariantSku` can edit SKU strings** | Linking by SKU would break balance and history identity. | Link strictly by `ProductVariantId` FK; snapshot `SkuSnapshot` on `StockMovement` at posting time. |
| **`IsDefault` filtered unique index only enforces *at most one*** | Database index does **not** guarantee a default warehouse exists. | Provision explicitly via centralized `/seed` (`POST /seed/warehouse` → `DefaultWarehouseProvisioner`); return `DefaultWarehouseMissing` cleanly on reads and writes when absent; never create during GET requests. |
| **`ApplicationUser.Id` is `string` (`nvarchar(450)`)** | Audit user columns must match Identity PK type. | Use `string` (`HasMaxLength(450)`) with FK to `AspNetUsers.Id` (`Restrict`) and join `UserName` for display. |
| **First-time `StockBalance` insert race** | `RowVersion` cannot serialize concurrent inserts when no `StockBalance` row exists yet. | Unified `sp_getapplock` per `(WarehouseId, ProductVariantId)` serializes both first-time inserts and updates; `UX_StockBalances_WarehouseId_ProductVariantId` backs it up. |
| **Decimal precision/culture parsing** | `ar-EG` and `en-US` formatting differences can corrupt `decimal(18,3)` form inputs. | Enforce scale `<= 3` in Domain and Application; use explicit decimal validation and `step="0.001"` HTML inputs. |

---

## 3. Core Technical Designs

### 3.1 Default Warehouse Resolution & Centralized `/seed` Provisioning

- Filtered unique index `IX_Warehouses_IsDefault` (`WHERE [IsDefault] = 1`) guarantees **at most one** default warehouse row in SQL Server, **not** that one exists.
- Provisioning happens **exclusively** through NourERP's centralized `/seed` Seed Management page (`InitialSetupController`):
  - `GET /seed` checks both `IInitialAdminSetupWorkflow.CheckAvailabilityAsync` and `IDefaultWarehouseSetupWorkflow.CheckAvailabilityAsync` (strictly read-only; zero DB writes).
  - `POST /seed` preserves the existing Initial Admin bootstrap action unchanged (only active when zero users exist).
  - `POST /seed/warehouse` invokes `IDefaultWarehouseSetupWorkflow.ProvisionAsync` → `DefaultWarehouseProvisioner`, which opens an explicit transaction, acquires exclusive `sp_getapplock` (`ClothingStoreERP:INV-001:DefaultWarehouse`, validating return code `>= 0`), returns `NoOp` if a default warehouse already exists, or inserts `Warehouse("MAIN", "Main Warehouse", isDefault: true, isActive: true)` and returns `Created`.
  - Future modules register additional independent seed workflow interfaces and add dedicated `POST /seed/<module>` actions + sections inside `InitialSetupController` / `Views/InitialSetup/Index.cshtml`, reusing all `/seed` protections with no separate seed pages or external routes.
- `ClothingStoreERP.Seed` CLI remains completely unchanged and is **not** an entry point for Warehouse or future seed operations.
- **No read request or web startup code ever creates a warehouse.**
- Resolution helper inside `InventoryStore`:
  ```text
  ResolveDefaultWarehouseIdAsync(CancellationToken)
    -> Query Warehouses.AsNoTracking().Where(w => w.IsDefault && w.IsActive)
    -> If none found: return DefaultWarehouseMissing
  ```
  - **Reads:** Return `InventoryOutcome.Failure` with `DefaultWarehouseMissing`; controller renders a clear localized setup banner (`Inventory_DefaultWarehouseMissingHint`) directing the administrator to `/seed`, with zero side effects.
  - **Writes:** Abort immediately (no transaction writes, no balances, no movements) and return `InventoryOutcome.Failure` with `DefaultWarehouseMissing`.

### 3.2 Product and Variant Consistency (No Catalog Changes)

- `StockBalance`, `StockMovement`, and `StocktakeLine` all store required `ProductId` and `ProductVariantId` FKs referencing `Products.Id` and `ProductVariants.Id` (`DeleteBehavior.Restrict`).
- Inside `InventoryStore`, every write loads the target `ProductVariant` record(s) along with:
  - `ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn)`
  - `Sku = variant.Sku` (for `StockMovement.SkuSnapshot`)
  - `VariantIsActive = variant.IsActive`
  - `ProductIsActive = variant.Product!.IsActive`
- Client-supplied `ProductId` values are **never trusted** to populate `StockBalance`, `StockMovement`, or `StocktakeLine`. If an input DTO includes an optional `ProductId` for UI context/validation, the server verifies it equals the persisted parent `ProductId` and rejects any mismatch with `InventoryOutcome.ValidationFailed` (`ProductVariantMismatch`).
- Catalog entities and Catalog migrations are completely untouched.

### 3.3 Unified Concurrency & Locking Strategy

**All** stock-changing operations (`ExecuteOpeningBalanceBatchAsync`, `ExecuteManualAdjustmentAsync`, `ExecuteStocktakePostingAsync`) call the exact same private helper inside `InventoryStore`:

```text
AcquireVariantLocksAsync(IDbContextTransaction transaction, Guid warehouseId, IEnumerable<Guid> variantIds, CancellationToken ct)
  1. Ensure DbConnection is SqlConnection and DbTransaction is SqlTransaction; otherwise abort with LockFailed.
  2. Deduplicate and sort variantIds in ascending Guid order (prevents deadlocks on multi-SKU batches & stocktakes).
  3. For each variantId:
       Execute parameterized sp_getapplock:
         @Resource    = "ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}"
         @LockMode    = 'Exclusive'
         @LockOwner   = 'Transaction'
         @LockTimeout = 30000
       Check returned integer code:
         - If result is not int lockResult OR lockResult < 0:
             Log warning with lockResult and abort (caller rolls back transaction & clears ChangeTracker).
             Map -1 (timeout) / -3 (deadlock) -> InventoryOutcome.Conflict ("LockTimeout" / "ConcurrencyConflict")
             Map -2 (cancel)                  -> InventoryOutcome.Cancelled
             Map any other negative / null    -> InventoryOutcome.Failure ("LockFailed")
         - Only lockResult >= 0 (0 = granted, 1 = granted after wait) continues.
```

**Why this handles first-time `StockBalance` inserts safely:**
When two concurrent requests hit a SKU with **no** `StockBalance` row yet, `RowVersion` alone cannot coordinate because there is no row to lock or version-check. The exclusive transaction-owned `sp_getapplock` on `(WarehouseId, ProductVariantId)` serializes both requests: Request A enters, inserts the new `StockBalance` + `StockMovement`, and commits; Request B then acquires the lock, reads Request A's committed `StockBalance` row, and evaluates availability accurately. `UX_StockBalances_WarehouseId_ProductVariantId` and `CK_StockBalances_QuantityOnHand_NonNegative` remain database-level backstops.

**Standard atomic write sequence for every stock-changing operation:**
1. Receive single `operationTimestampUtc` from `InventoryUseCases`.
2. `BeginTransactionAsync(cancellationToken)`.
3. Resolve active default `Warehouse`; abort with `DefaultWarehouseMissing` if absent.
4. Collect all affected `ProductVariantId`s and call `AcquireVariantLocksAsync(...)`; abort on any non-success lock result.
5. Re-read canonical `ProductVariant` metadata (`ProductId`, `Sku`, active flags) and tracked `StockBalance` rows (missing row = `0m`).
6. Validate operation rules inside the lock:
   - Opening Balance: active Product & Variant; no existing `OpeningBalance` movement for `(WarehouseId, ProductVariantId)`.
   - Manual Adjustment: `available >= requested` for `Decrease`.
   - Stocktake Posting: session still `Draft`; every line has non-null `PhysicalQuantity >= 0`; **every line's live balance equals `SystemQuantitySnapshot`** (otherwise abort with `StocktakeBalanceDrifted` carrying latest live quantities); `liveBalance + variance >= 0`.
7. Stage `StockBalance` inserts/updates, immutable `StockMovement` inserts (with `SkuSnapshot`, `BalanceAfter`, `OccurredAtUtc = operationTimestampUtc`), and batch/session header updates using the **same** `ApplicationDbContext`.
8. Call `SaveChangesAsync(cancellationToken)` and `transaction.CommitAsync(cancellationToken)`.
9. On cancellation, `DbUpdateConcurrencyException`, `DbUpdateException`, `DbException`, or `InvalidOperationException`: call `RollbackSafelyAsync`, `ChangeTracker.Clear()`, map SQL error via `MapSqlError`, and return clean `InventoryOutcome`.

### 3.4 Authoritative Timestamp Source (`TimeProvider`)

- Register `services.TryAddSingleton(TimeProvider.System)` in `Infrastructure/DependencyInjection.cs`.
- Inject `TimeProvider` into `InventoryUseCases` **only** (never call `DateTime.UtcNow`, `DateTimeOffset.UtcNow`, or SQL `GETUTCDATE()` in Domain, `InventoryStore`, or Controllers).
- Each command in `InventoryUseCases` captures **once**:
  ```csharp
  var operationTimestampUtc = _timeProvider.GetUtcNow();
  ```
- That exact `DateTimeOffset` is passed into `IInventoryStore` and stamped across:
  - **Opening Balance:** `OpeningBalanceBatch.PostedAtUtc`, every child `StockMovement.OccurredAtUtc`, and every updated/created `StockBalance.UpdatedAtUtc`.
  - **Manual Adjustment:** `StockMovement.OccurredAtUtc` and `StockBalance.UpdatedAtUtc`.
  - **Stocktake Create / Refresh:** `StocktakeSession.StartedAtUtc`.
  - **Stocktake Post:** `StocktakeSession.PostedAtUtc`, every variance `StockMovement.OccurredAtUtc`, and every updated/created `StockBalance.UpdatedAtUtc`.
  - **Stocktake Cancel:** `StocktakeSession.CancelledAtUtc`.

### 3.5 Stocktake Drift Detection & Recount Flow

- On **Draft creation**, `StocktakeLine.SystemQuantitySnapshot` is populated from the current `StockBalance.QuantityOnHand` (defaulting to `0m` if absent), and `PhysicalQuantity` starts as `null`.
- On **Save Counts / Refresh Snapshots** (while `Draft`), when a count is recorded/re-recorded (or explicitly refreshed), `SystemQuantitySnapshot` captures the current live balance at that moment.
- On **Post**, inside the exclusive locked transaction, `InventoryStore` compares the live balance against `line.SystemQuantitySnapshot` for **every** line in the session (including zero-variance lines!).
- If **any** line differs (`liveQuantity != line.SystemQuantitySnapshot`):
  - **Abort posting immediately** (rollback transaction, zero movements inserted, zero balances modified, session stays `Draft`).
  - Return `InventoryOutcome.Conflict` with error code `StocktakeBalanceDrifted` and a structured list of `StocktakeDriftItem(ProductVariantId, Sku, CapturedQuantity, CurrentQuantity)`.
  - The UI renders those exact numbers so the admin can review what changed, click **Refresh System Quantities**, recount if needed, save, and post again.
- No balance is ever silently overwritten or adjusted based on a stale snapshot.

### 3.6 `StockMovement` Immutability Safeguards (R1)

- Domain: private setters, zero mutators.
- Application/Web: no update/delete methods or routes.
- `ApplicationDbContext`: `GuardStockMovementImmutability()` runs in both `SaveChanges` and `SaveChangesAsync` and throws `InvalidOperationException` if any `StockMovement` entry is in `EntityState.Modified` or `EntityState.Deleted`.
- **No SQL Server trigger** is added in R1.

---

## 4. Database Schema & Migration Plan

Single additive migration `InventoryFoundation` generated only after approval (zero changes to Identity or Catalog tables).

### Tables & Key Constraints

| Table | Primary Key | Foreign Keys (`Restrict`) | Unique Indexes | Check Constraints |
|---|---|---|---|---|
| `Warehouses` | `Id` (`uniqueidentifier`, non-generated) | — | `IX_Warehouses_NormalizedCode` (`BIN2`); `IX_Warehouses_IsDefault` (filtered `WHERE [IsDefault] = 1` — **at most one**) | — |
| `StockBalances` | `Id` (`uniqueidentifier`, non-generated) | `WarehouseId`, `ProductId`, `ProductVariantId` | `UX_StockBalances_WarehouseId_ProductVariantId` | `CK_StockBalances_QuantityOnHand_NonNegative` (`[QuantityOnHand] >= 0`) |
| `StockMovements` | `Id` (`uniqueidentifier`, non-generated) | `WarehouseId`, `ProductId`, `ProductVariantId`, `OpeningBalanceBatchId?`, `StocktakeSessionId?`, `PerformedByUserId` (`AspNetUsers`) | `UX_StockMovements_OpeningBalance_Warehouse_Variant` on `(WarehouseId, ProductVariantId)` filtered `WHERE [MovementType] = 1` | `CK_StockMovements_Quantity_Positive` (`[Quantity] > 0`); `CK_StockMovements_BalanceAfter_NonNegative` (`[BalanceAfter] >= 0`) |
| `OpeningBalanceBatches` | `Id` (`uniqueidentifier`, non-generated) | `WarehouseId`, `PerformedByUserId` (`AspNetUsers`) | `IX_OpeningBalanceBatches_BatchNumber` | — |
| `StocktakeSessions` | `Id` (`uniqueidentifier`, non-generated) | `WarehouseId`, `StartedByUserId`, `PostedByUserId?`, `CancelledByUserId?` (`AspNetUsers`) | `IX_StocktakeSessions_ReferenceNumber` | — |
| `StocktakeLines` | `Id` (`uniqueidentifier`, non-generated) | `StocktakeSessionId`, `ProductId`, `ProductVariantId`, `AdjustmentMovementId?` | `UX_StocktakeLines_StocktakeSessionId_ProductVariantId` | `CK_StocktakeLines_SystemQuantitySnapshot_NonNegative` (`[SystemQuantitySnapshot] >= 0`); `CK_StocktakeLines_PhysicalQuantity_NonNegative` (`[PhysicalQuantity] IS NULL OR [PhysicalQuantity] >= 0`) |

All quantity columns use SQL Server `decimal(18,3)` (`HasPrecision(18, 3)`). `StockBalances.RowVersion` uses `rowversion` (`IsRowVersion()`).

### Query Indexes
- `StockBalances`: `(ProductId, WarehouseId)` for Product-level `SUM(QuantityOnHand)` aggregation.
- `StockMovements`: `(WarehouseId, ProductVariantId, OccurredAtUtc DESC)`, `(WarehouseId, ProductId, OccurredAtUtc DESC)`, filtered `(OpeningBalanceBatchId) WHERE [OpeningBalanceBatchId] IS NOT NULL`, filtered `(StocktakeSessionId) WHERE [StocktakeSessionId] IS NOT NULL`.
- `OpeningBalanceBatches`: `(PostedAtUtc DESC)`.
- `StocktakeSessions`: `(Status, StartedAtUtc DESC)`.

### Migration Safety (per `ARC-001`)
- Migration creation and migration application are separate, explicitly approved steps.
- Never call `Database.Migrate()` on Web startup.
- Review generated migration, `Designer.cs`, and `ApplicationDbContextModelSnapshot.cs` to confirm zero alterations to Identity or Catalog tables.

---

## 5. Application Contracts Outline

### Outcomes & Errors
```text
InventoryOutcome:
  Succeeded
  ValidationFailed
  InsufficientStock
  Conflict
  NotFound
  Failure
  Cancelled

InventoryError(
  string Code,
  string? Field = null,
  string? Message = null,
  string? Sku = null,
  decimal? RequestedQuantity = null,
  decimal? AvailableQuantity = null,
  decimal? CapturedQuantity = null)

PagedResult<T>(
  IReadOnlyList<T> Items,
  int PageNumber,
  int PageSize,
  int TotalCount)
```
Default `PageSize` constant: `25`.

### `IInventoryUseCases`
- **Queries:**
  - `SearchBalancesAsync(StockBalanceSearchCriteria criteria, CancellationToken)` (default `PageSize = 25`, all active SKUs incl. `0` stock)
  - `GetProductStockAsync(Guid productId, CancellationToken)`
  - `GetVariantStockAsync(Guid variantId, CancellationToken)`
  - `SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken)` (default `PageSize = 25`)
  - `ListOpeningBalanceBatchesAsync(int pageNumber = 1, int pageSize = 25, CancellationToken)`
  - `GetOpeningBalanceBatchAsync(Guid batchId, CancellationToken)`
  - `ListStocktakeSessionsAsync(StocktakeStatus? status, int pageNumber = 1, int pageSize = 25, CancellationToken)`
  - `GetStocktakeSessionAsync(Guid sessionId, CancellationToken)`
- **Commands:**
  - `PostManualAdjustmentAsync(ManualAdjustmentInput input, string performedByUserId, CancellationToken)`
  - `PostOpeningBalanceBatchAsync(CreateOpeningBalanceBatchInput input, string performedByUserId, CancellationToken)`
  - `CreateStocktakeDraftAsync(CreateStocktakeInput input, string startedByUserId, CancellationToken)`
  - `SaveStocktakeCountsAsync(SaveStocktakeCountsInput input, CancellationToken)`
  - `RefreshStocktakeSnapshotsAsync(Guid sessionId, CancellationToken)`
  - `PostStocktakeAsync(Guid sessionId, string postedByUserId, CancellationToken)`
  - `CancelStocktakeAsync(Guid sessionId, string cancelledByUserId, CancellationToken)`

---

## 6. Testing Strategy

### 6.1 Unit Tests (No Database Required)
- **Domain:** `decimal(18,3)` precision/scale (`<= 3`) enforcement, negative/zero rejections, `StockBalance.ApplyMovement` increase/decrease & insufficient-stock error with available quantity, `StockMovement` immutability (no mutators, `SkuSnapshot`, `BalanceAfter`, `SignedQuantityDelta`), `OpeningBalanceBatch` empty/duplicate-SKU rejection, `StocktakeSession` `Draft → Posted / Cancelled` state machine, nullable `PhysicalQuantity` guard at post time, and variance calculation.
- **Use Cases:** Fake `IInventoryStore` + fake `TimeProvider` verifying single authoritative timestamp propagation across headers/movements/balances, mandatory free-text reason, `InsufficientStock` decimal payload, inactive SKU rules (blocked for Opening Balance, allowed for Adjustment/Stocktake), repeat Opening Balance rejection, `ProductVariantMismatch`, `StocktakeBalanceDrifted`, `DefaultWarehouseMissing`, paging defaults (`25`), and cancellation.
- **Persistence Model Metadata (no DB):** `IDesignTimeModel` verification mirroring `CatalogPersistenceModelTests`: `decimal(18,3)` precision/scale on all quantity columns, `ValueGenerated.Never`, `DeleteBehavior.Restrict`, filtered unique indexes (`IsDefault`, `OpeningBalance` uniqueness), check constraints, `RowVersion`, `MapSqlError` (`2601`, `2627`, `547`), `sp_getapplock` return-code interpretation helper (positive/zero vs. `-1`, `-2`, `-3`, `-999`), `ApplyInventoryNormalizedKeys`, `GuardStockMovementImmutability` throwing on `Modified`/`Deleted`, DI registrations, and no `*Repository`/`*UnitOfWork` types.
- **Web / Localization / Nav:** `InventoryViewModelTests`, `SharedResourceTests` (1:1 `ar-EG` ↔ `en-US` parity), updated `SidebarNavigationTests`.

### 6.2 Integration Tests (SQL Server Required — Guarded)
Use `Inv001SqlServerFactAttribute` requiring `INV001_APPROVED_TEST_CONNECTION` (local server + `*_Test` database + Integrated Security):
- Additive migration compatibility leaving Identity and Catalog schemas intact.
- Missing default warehouse behavior (clean failure on reads & writes, no silent insert).
- Centralized `/seed` default warehouse provisioning idempotency (`Created`, repeated `NoOp`, concurrent `POST /seed/warehouse`, existing `/seed` security checks intact, and legacy Admin bootstrap behavior preserved).
- Unique filtered indexes (`IX_Warehouses_IsDefault`, `UX_StockMovements_OpeningBalance_Warehouse_Variant`) and `CHECK` constraints (`547`) with `decimal(18,3)` quantities.
- Opening Balance batch atomicity & full rollback when one line fails or already has an Opening Balance.
- Manual adjustment atomicity, `SkuSnapshot` preserved after `Product.ChangeVariantSku`, and `InsufficientStock` rejection.
- **Concurrent stock-out test** (parallel decreases exceeding stock → exactly one succeeds, balance stays `>= 0`, no lost updates).
- **Concurrent first-time `StockBalance` insert test** (parallel increases/opening balances on an uninitialized SKU → serialized cleanly via `sp_getapplock`, no duplicate balance row, duplicate Opening Balance rejected cleanly).
- **`sp_getapplock` timeout/failure abort test** (verify negative return code rolls back cleanly with no partial state).
- **Stocktake drift test** (post rejected with latest live quantity when balance changed after capture; recount/refresh enables successful post; zero-variance lines retained without movements; existing movements untouched).
- `StockMovement` immutability via `ApplicationDbContext` throws `InvalidOperationException`.
- End-to-end MVC UI integration tests (`AdminOnly`, antiforgery, RTL/LTR, default page size `25`, localized decimal insufficient-stock & drift errors).

---

## 7. Implementation Phases

0. **Phase 0 — Final Approval:** Review updated `spec.md`, `plan.md`, and `tasks.md` and approve start of Phase 1.
1. **Phase 1 — Domain Model (No DB):** Entities, enums, `decimal(18,3)` invariants, domain tests (`T-01`–`T-06`).
2. **Phase 2 — Application Layer (No DB):** Contracts, `InventoryUseCases` with single `TimeProvider` timestamp, use-case tests (`T-07`–`T-09`).
3. **Phase 3 — Infrastructure & Migration:** EF configurations, `ApplicationDbContext` updates + immutability guard, `InventoryStore` (unified `sp_getapplock` helper + transactions + `MapSqlError`), `IDefaultWarehouseSetupWorkflow` + `DefaultWarehouseProvisioner`, DI, no-DB model/provisioner tests, and additive `InventoryFoundation` migration (`T-10`–`T-16`).
4. **Phase 4 — Web UI, Centralized `/seed`, Navigation & Localization (No DB):** Paired `ar-EG`/`en-US` resources, ViewModels, `InventoryController`, Razor views, `inventory.js`, `/seed` integration (`POST /seed/warehouse`), `SidebarNavigation`, and unit/nav/localization tests (`T-17`–`T-22`).
5. **Phase 5 — SQL Server & UI Integration Verification (DB Required):** Guarded `*_Test` target migration, `/seed` provisioning verification, concurrency/lock/drift/immutability tests, and MVC UI integration tests (`T-23`–`T-25`).
6. **Phase 6 — Solution Build & Regression Verification:** Full build and test suite confirmation (`T-26`).
