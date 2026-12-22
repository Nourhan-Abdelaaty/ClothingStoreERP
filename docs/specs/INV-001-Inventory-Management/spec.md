# Inventory Module — Business and Functional Specification

**Feature ID:** INV-001  
**Folder:** `docs/specs/INV-001-Inventory-Management/`  
**Status:** Updated — Pending Final Review and Approval  
**Module:** Inventory Management  
**Authority:** This specification records the approved business decisions, resolved Open Questions, and technical requirements for INV-001 based on the inspected `D:\Projects\ClothingStoreERP` solution. It does **not** authorize source-code edits, migrations, package installation, database commands, or implementation.

---

## 1. Objective

Define the business requirements, domain model, invariants, workflows, UI screens, localization requirements, authorization rules, and acceptance criteria for Release 1 (R1) of the NourERP **Inventory** module.

Inventory provides accurate, auditable, variant-level (SKU-level) stock tracking on top of the existing Product Catalog (`CAT-001`) while preserving strict ownership boundaries: Catalog owns product definitions and selling prices; Inventory owns stock balances, immutable stock movements, opening balance batches, stock adjustments, and stocktaking.

---

## 2. Existing Solution Context (Verified)

Verified by inspecting `D:\Projects\ClothingStoreERP`:

- **Stack:** .NET 10 (`global.json` SDK `10.0.404`), ASP.NET Core MVC, Entity Framework Core `10.0.16`, SQL Server, ASP.NET Core Identity, xUnit.
- **Architecture:** Modular Monolith with simplified Clean Architecture layers: `Domain`, `Application`, `Infrastructure`, `Web`, `Seed`, `UnitTests`, `IntegrationTests`.
- **Database Context:** Single `ApplicationDbContext` (`IdentityDbContext<ApplicationUser, IdentityRole, string>`) in `ClothingStoreERP.Infrastructure.Persistence`. Configurations are discovered via `builder.ApplyConfigurationsFromAssembly(...)`. Existing migrations:
  - `20261128205347_IdentityFoundationInitial`
  - `20261216150732_CatalogFoundation`
- **Catalog Entities (`ClothingStoreERP.Domain.Catalog`):**
  - `Category` (`Guid Id`, `Name`, optional `Parent`, unique `NormalizedName` with `Latin1_General_100_BIN2`).
  - `Brand` (`Guid Id`, `Name`, unique `NormalizedName` with `Latin1_General_100_BIN2`).
  - `Product` (`Guid Id`, `Name`, `Description?`, `Category`, `Brand?`, `IsActive`, `_variants`). Zero inventory properties.
  - `ProductVariant` (`Guid Id`, `Product?` — `ProductId` is an EF shadow column, `Sku`, `SellingPrice`, `Barcode?`, `Size?`, `Color?`, `IsActive`). Unique `NormalizedSku` (`Latin1_General_100_BIN2`) and filtered unique `Barcode`. Zero inventory properties.
  - `Product.ChangeVariantSku(Guid variantId, string newSku)` allows changing a variant's SKU while keeping `ProductVariant.Id` stable.
- **Persistence Conventions:** Module-specific store port (`ICatalogStore` / `CatalogStore`), discriminated outcome enum (`CatalogOutcome`), error record (`CatalogError`), `ValueGeneratedNever()` GUID keys, `DeleteBehavior.Restrict` on foreign keys, explicit `IDbContextTransaction` for atomic multi-write operations, `MapSqlError` for SQL Server error translation (`2601`, `2627`, `547`), and `ChangeTracker.Clear()` on failure/cancellation.
- **Identity & Authorization:** `ApplicationUser : IdentityUser` (`string Id`, `nvarchar(450)`) with `bool IsActive`. Policy `"AdminOnly"` requires authenticated user in role `"Admin"`. `ActiveUserCookieEvents` validates security stamp and `IsActive` on every protected request. Global `AutoValidateAntiforgeryTokenAttribute` is enabled.
- **Localization & UI:** Default culture `ar-EG` (RTL, `bootstrap.rtl.min.css`), secondary `en-US` (LTR, `bootstrap.min.css`). Shared resources live in `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG`). `SharedResourceTests` enforces exact 1:1 key parity with no blank or duplicate values. Sidebar navigation is built in `SidebarNavigation.cs`.

---

## 3. Scope and Out of Scope

### 3.1 In Scope (Release 1)

- Single-warehouse stock tracking with a warehouse-aware schema ready for future multi-warehouse support.
- Explicit default warehouse provisioning exclusively through the centralized `/seed` Seed Management page (`InitialSetupController`, `POST /seed/warehouse`) — never via startup or read/GET requests.
- Variant/SKU-level current stock balance tracking (`StockBalance`) using `decimal(18,3)` quantities.
- Calculated Product-level stock totals aggregated from SKU balances (never stored on `Product`).
- Immutable append-only stock movement ledger (`StockMovement`) with `SkuSnapshot` and dual `ProductId` + `ProductVariantId` references.
- Multi-SKU Opening Balance batch entry (`OpeningBalanceBatch`), creating one `OpeningBalance` movement per SKU, restricted to at most one Opening Balance per active SKU per warehouse.
- Manual Stock Adjustments (increase/decrease) with mandatory free-text reason and optional notes.
- Physical Stocktaking sessions (`StocktakeSession` / `StocktakeLine`) with `Draft → Posted / Cancelled` lifecycle, full-active or subset SKU selection, per-SKU physical count entry, automatic Product-level physical totals, strict pre-posting drift check against captured system quantity, and `ManualAdjustment` movements created only for non-zero variances.
- Server-side negative-stock prevention with clear localized validation errors showing the exact available quantity.
- Atomic persistence of stock balance updates and movement records under a unified SQL Server locking strategy and single authoritative `TimeProvider` timestamp source.
- Domain, Application/Web, and `ApplicationDbContext` immutability safeguards for `StockMovement`.
- Inventory views (default page size `25`, showing all active SKUs including zero stock), Admin-only sidebar navigation, and full `ar-EG` / `en-US` localization.
- Unit and guarded SQL Server integration tests.

### 3.2 Out of Scope (Release 1)

- Purchasing, suppliers, purchase invoices, and goods-receipt movements.
- Sales, POS checkout, sales invoices, sales returns/exchanges, and purchase returns.
- Accounting, general ledger integration, inventory costing/valuation (FIFO / Weighted Average), unit cost, or purchase prices.
- Reporting module (sales reports, profit reports, valuation reports, scheduled exports).
- Multi-warehouse management UI, warehouse creation/editing, warehouse selection, inter-warehouse transfers, or branch management.
- Reverse Movement UI and reversal workflow (deferred beyond R1; R1 corrections are performed through new Manual Adjustments).
- Low-stock thresholds and automated low-stock alerts (deferred).
- Database-level triggers on `StockMovements` (immutability is enforced via Domain, Application/Web, and `ApplicationDbContext` safeguards in R1).
- Serial-number, batch/lot, or expiry-date tracking.
- Changes to Catalog entities (`Product`, `ProductVariant`, `Category`, `Brand`), Catalog schema, or existing Catalog/Identity migrations.
- Public registration or changes to authentication.
- Assuming any future module (Purchasing, POS, Accounting, Reports) already exists.

---

## 4. Approved Business Decisions

All decisions below are approved and binding for INV-001:

1. **Quantity Precision:** All stock quantities use `decimal(18,3)` (supporting whole units as well as items sold by weight, length, or fractional quantities). Scale greater than 3 decimal places is rejected.
2. **SKU-Level Tracking:** Inventory is tracked independently for each `ProductVariant` / SKU. Each SKU has its own stock balance and movement history.
3. **Dual Product + Variant Reference:** Every `StockBalance`, `StockMovement`, and `StocktakeLine` references **both** the parent `Product` and the specific `ProductVariant` / SKU.
4. **Aggregated Product Totals:** Product-level stock totals are calculated by aggregating the stock balances of its SKUs.
5. **Catalog Ownership Boundary:** Catalog must not own or store inventory quantities. Existing Catalog entities and Catalog migrations must not be modified.
6. **Single Warehouse First, Multi-Warehouse Ready:** R1 supports one warehouse, while the schema includes `Warehouse` and `WarehouseId` FKs so multiple warehouses can be added later without breaking schema changes.
7. **No Negative Stock:** Negative stock is not allowed. Every stock-out operation validates available stock on the server. If requested quantity exceeds available stock, the operation is rejected with a clear localized message showing the available quantity.
8. **Immutable Stock Movement Ledger:** Every stock-changing operation creates a separate `StockMovement` record. Posted movements cannot be edited or deleted. In R1, corrections are made through new Manual Adjustment movements.
9. **Movement Audit Fields:** Each movement records `ProductId`, `ProductVariantId`, `SkuSnapshot`, movement type, direction, positive quantity, `BalanceAfter`, source type, reason, optional notes, timestamp, and acting user ID.
10. **Atomic Consistency:** Updating stock balance(s) and recording movement(s) must commit or roll back atomically inside one transaction.
11. **Manual Adjustments:** Require a mandatory free-text reason (`Notes` optional), record SKU, increase/decrease direction, quantity, acting user, and timestamp, and must not result in negative stock.
12. **Opening Balances:** Support entering multiple SKUs in one batch, creating one `OpeningBalance` movement per SKU linked to the batch. Allowed **once per SKU per warehouse**, and only for **active** Products and Variants.
13. **Stocktaking:** Conducted per SKU with `Draft → Posted / Cancelled` lifecycle. Supports all active SKUs or a selected subset. Physical totals at the Product level are calculated automatically. Pre-posting validation rejects posting if any SKU's live system quantity changed since capture. Zero-variance lines are retained without creating movements. Non-zero variances generate `ManualAdjustment` movements (`SourceType = Stocktake`). Existing posted movements are never modified.
14. **Quantities Only:** R1 tracks stock quantities only — no unit cost, purchase price, or stock valuation.
15. **Low-Stock Alerts Deferred:** Per-SKU minimum stock thresholds and alerts are deferred out of R1.

> **Alignment Note:** Decision #7 resolves Pending Business Decision #10 ("Negative stock") in `docs/PROJECT_REQUIREMENTS.md` for Inventory. `docs/PROJECT_REQUIREMENTS.md` itself is not modified in this documentation task.

---

## 5. Actors and Authorization

- **Admin (`AdminOnly` policy):** All Inventory screens and write operations require an authenticated, active user in the `Admin` role — matching `CatalogController` (`[Authorize(Policy = "AdminOnly")]`).
- **Acting User Attribution:** Every `StockMovement`, `OpeningBalanceBatch`, and `StocktakeSession` stores the authenticated user's Identity ID (`ClaimTypes.NameIdentifier` → `ApplicationUser.Id`, `nvarchar(450)`, FK to `AspNetUsers.Id` with `DeleteBehavior.Restrict`). Client-supplied user IDs are never accepted.
- **Acting User Display:** Display names are resolved by joining `AspNetUsers.UserName` via the stored user ID (usernames are not snapshotted).
- **Unauthenticated / Unauthorized Access:** Handled by existing cookie authentication, `ActiveUserCookieEvents` (re-checks `ApplicationUser.IsActive` on protected requests), and `"AdminOnly"` policy (HTTP `403` for authenticated non-Admin users).
- **No Auth Changes:** No public registration or authentication changes are part of INV-001.

---

## 6. Proposed Domain Entities and Responsibilities

All entities reside in `ClothingStoreERP.Domain.Inventory` with zero EF Core, Identity, or Web references. All use `Guid` primary keys (`ValueGeneratedNever()`), private parameterless constructors for EF Core, static factory methods, and encapsulated state transitions.

### 6.1 Quantity Validation Rule (Shared Domain Invariant)

Every quantity value in `ClothingStoreERP.Domain.Inventory`:
- Uses `decimal` mapped to SQL Server `decimal(18,3)`.
- Must have scale `<= 3` (matching the scale-validation style of `ProductVariant.SellingPrice`, which validates scale `<= 2`).
- Movement / Adjustment / Opening Balance quantities must be strictly positive (`> 0`).
- `StockBalance.QuantityOnHand`, `StockMovement.BalanceAfter`, `StocktakeLine.SystemQuantitySnapshot`, and non-null `StocktakeLine.PhysicalQuantity` must be non-negative (`>= 0`).

### 6.2 `Warehouse`

Minimal anchor representing the physical stock location so future multi-warehouse support requires no breaking schema migration on historical records.

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `Code` | `string` | Required, trimmed, max 50 (e.g., `"MAIN"`). Unique via shadow `NormalizedCode` (`Latin1_General_100_BIN2`). |
| `Name` | `string` | Required, trimmed, max 200 (e.g., `"Main Warehouse"`). |
| `IsDefault` | `bool` | Filtered unique index `WHERE [IsDefault] = 1` guarantees **at most one** default warehouse (not exactly one). |
| `IsActive` | `bool` | Required. Default warehouse must be active. |

**Provisioning & Missing Default Warehouse Behavior:**
- The unique filtered index `WHERE [IsDefault] = 1` enforces **at most one** default warehouse at the database level; it cannot guarantee that one exists.
- The single default warehouse row (`Code = "MAIN"`, `Name = "Main Warehouse"`, `IsDefault = true`, `IsActive = true`) is provisioned explicitly and exclusively through the centralized `/seed` Seed Management page (`POST /seed/warehouse`, backed by `IDefaultWarehouseSetupWorkflow` / `DefaultWarehouseProvisioner`) — **never** automatically during web startup, **never** as a side effect of a GET/read request, and **never** through the `ClothingStoreERP.Seed` console CLI (which remains unchanged for legacy Admin bootstrap only).
- **Centralized `/seed` page behavior:** `/seed` is the single Seed Management page for NourERP hosting independent per-module seed sections (Initial Admin Account + Inventory Default Warehouse, extensible to future modules without adding pages/endpoints outside `/seed`). All existing `/seed` protections (HTTPS, `InitialSetup:AccessToken` session exchange, antiforgery, rate limiting, security headers, and zero-users Admin bootstrap restriction) remain fully enforced.
- **If no active default warehouse exists:**
  - **Read requests** (`Index`, `Product`, `Movements`, `OpeningBalances`, `Stocktakes`) return a clear localized `DefaultWarehouseMissing` state/message instructing an Admin to provision it via `/seed`. No row is created.
  - **Write requests** (`Adjust`, `CreateOpeningBalance`, `CreateStocktake`, `SaveStocktakeCounts`, `PostStocktake`, `CancelStocktake`) abort cleanly with `InventoryOutcome.Failure` (`DefaultWarehouseMissing`) without modifying any data.
- **R1 Constraint:** No Warehouse CRUD UI, no warehouse dropdown, and no inter-warehouse transfers.

### 6.3 `StockBalance`

Materialized current on-hand stock balance for a single `(Warehouse, ProductVariant)` pair.

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `WarehouseId` | `Guid` | Required FK → `Warehouses.Id` (`Restrict`) |
| `ProductId` | `Guid` | Required FK → `Products.Id` (`Restrict`). Always derived from the persisted `ProductVariant` relationship on the server. |
| `ProductVariantId` | `Guid` | Required FK → `ProductVariants.Id` (`Restrict`) |
| `QuantityOnHand` | `decimal(18,3)` | Required. CHECK `[QuantityOnHand] >= 0`. |
| `UpdatedAtUtc` | `DateTimeOffset` | Required. Set from the single operation timestamp obtained from `TimeProvider`. |
| `RowVersion` | `byte[]` | SQL Server `rowversion` concurrency token (`IsRowVersion()`). |

**Constraints & Semantics:**
- Unique index: `UX_StockBalances_WarehouseId_ProductVariantId` on `(WarehouseId, ProductVariantId)`.
- Check constraint: `CK_StockBalances_QuantityOnHand_NonNegative` (`[QuantityOnHand] >= 0`).
- **Missing row semantics:** A valid `ProductVariant` with no `StockBalance` row yet is treated as having available quantity `0.000`. The row is created atomically on its first stock-changing movement (under exclusive `sp_getapplock`).
- **No direct edit API:** `StockBalance` can only be created or modified atomically alongside a `StockMovement`.

### 6.4 `StockMovement`

Immutable, append-only ledger entry recording every stock change.

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `WarehouseId` | `Guid` | Required FK → `Warehouses.Id` (`Restrict`) |
| `ProductId` | `Guid` | Required FK → `Products.Id` (`Restrict`) — always derived from persisted `ProductVariant` |
| `ProductVariantId` | `Guid` | Required FK → `ProductVariants.Id` (`Restrict`) |
| `SkuSnapshot` | `string` | Required, trimmed, max 200. Exact `ProductVariant.Sku` captured at posting time (preserves historical SKU even if Catalog later renames it). |
| `MovementType` | `StockMovementType` | Required enum: `OpeningBalance = 1`, `ManualAdjustment = 2`. |
| `Direction` | `StockMovementDirection` | Required enum: `Increase = 1`, `Decrease = 2`. |
| `Quantity` | `decimal(18,3)` | Required, strictly positive. CHECK `[Quantity] > 0`. |
| `BalanceAfter` | `decimal(18,3)` | Required snapshot of resulting `StockBalance.QuantityOnHand` after this movement. CHECK `[BalanceAfter] >= 0`. |
| `SourceType` | `StockMovementSource` | Required enum: `OpeningBalance = 1`, `ManualAdjustment = 2`, `Stocktake = 3`. |
| `Reason` | `string` | Required, trimmed, non-empty, max 200. Mandatory free-text for Manual Adjustments; standard reason string for Opening Balance and Stocktake variance adjustments. |
| `Notes` | `string?` | Optional, max 1000. |
| `OpeningBalanceBatchId` | `Guid?` | Nullable FK → `OpeningBalanceBatches.Id` (`Restrict`). Set when `SourceType == OpeningBalance`. |
| `StocktakeSessionId` | `Guid?` | Nullable FK → `StocktakeSessions.Id` (`Restrict`). Set when `SourceType == Stocktake`. |
| `OccurredAtUtc` | `DateTimeOffset` | Required. Set from the single operation timestamp obtained from `TimeProvider`. |
| `PerformedByUserId` | `string` | Required, max 450. FK → `AspNetUsers.Id` (`Restrict`). Username is resolved via join for display. |

**Derived helper (not stored):** `SignedQuantityDelta` returns `+Quantity` for `Increase` and `-Quantity` for `Decrease`.

**Unique Constraint:**
- Filtered unique index `UX_StockMovements_OpeningBalance_Warehouse_Variant` on `(WarehouseId, ProductVariantId) WHERE [MovementType] = 1` guarantees at most one `OpeningBalance` movement per SKU per warehouse, even under concurrency.

**Immutability Safeguards (R1):**
1. Domain entity has private setters and zero mutating methods after construction.
2. Application and Web layers expose no edit or delete use cases or endpoints.
3. `ApplicationDbContext.SaveChanges` / `SaveChangesAsync` throws `InvalidOperationException` if any `StockMovement` entry is `EntityState.Modified` or `EntityState.Deleted`.
4. No database-level trigger is added in R1.

### 6.5 `OpeningBalanceBatch`

Header record preserving the relationship between a multi-SKU opening balance submission and its individual `StockMovement` entries.

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `WarehouseId` | `Guid` | Required FK → `Warehouses.Id` (`Restrict`) |
| `BatchNumber` | `string` | Required, unique, max 50. Server-generated (e.g., `OB-yyyyMMdd-XXXXXXXX`). |
| `Notes` | `string?` | Optional, max 1000. |
| `PostedAtUtc` | `DateTimeOffset` | Required. Uses the exact same operation timestamp as its child `StockMovement` and `StockBalance` updates. |
| `PerformedByUserId` | `string` | Required, max 450. FK → `AspNetUsers.Id` (`Restrict`). |
| `Movements` | `IReadOnlyCollection<StockMovement>` | Child `OpeningBalance` movements (`OpeningBalanceBatchId`). Line count and total units are computed by query. |

### 6.6 `StocktakeSession` & `StocktakeLine`

Captures a physical stock count event (`Draft → Posted` or `Draft → Cancelled`), preserves counted lines (including zero-variance lines), detects drift before posting, and links variance adjustment movements back to the session.

**`StocktakeSession`**

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `WarehouseId` | `Guid` | Required FK → `Warehouses.Id` (`Restrict`) |
| `ReferenceNumber` | `string` | Required, unique, max 50. Server-generated (e.g., `ST-yyyyMMdd-XXXXXXXX`). |
| `Status` | `StocktakeStatus` | Required enum: `Draft = 1`, `Posted = 2`, `Cancelled = 3`. |
| `Notes` | `string?` | Optional, max 1000. |
| `StartedAtUtc` | `DateTimeOffset` | Required. Set from `TimeProvider` when Draft is created. |
| `StartedByUserId` | `string` | Required, max 450. FK → `AspNetUsers.Id` (`Restrict`). |
| `PostedAtUtc` | `DateTimeOffset?` | Set from `TimeProvider` on posting (same timestamp as generated movements & updated balances). |
| `PostedByUserId` | `string?` | Max 450. FK → `AspNetUsers.Id` (`Restrict`). |
| `CancelledAtUtc` | `DateTimeOffset?` | Set from `TimeProvider` on cancellation. |
| `CancelledByUserId` | `string?` | Max 450. FK → `AspNetUsers.Id` (`Restrict`). |
| `Lines` | `IReadOnlyCollection<StocktakeLine>` | Child SKU lines. |

**`StocktakeLine`**

| Property | Type | Rules / Notes |
|---|---|---|
| `Id` | `Guid` | PK, `ValueGeneratedNever()` |
| `StocktakeSessionId` | `Guid` | Required FK → `StocktakeSessions.Id` (`Restrict`) |
| `ProductId` | `Guid` | Required FK → `Products.Id` (`Restrict`) — derived from persisted `ProductVariant` |
| `ProductVariantId` | `Guid` | Required FK → `ProductVariants.Id` (`Restrict`) |
| `SystemQuantitySnapshot` | `decimal(18,3)` | Required (`>= 0`). Recorded system stock quantity captured when the count is recorded/refreshed. |
| `PhysicalQuantity` | `decimal(18,3)?` | Nullable while in `Draft` (uncounted lines are not silently defaulted to `0`). Required non-null `>= 0` for every line when posting. |
| `AdjustmentMovementId` | `Guid?` | Nullable FK → `StockMovements.Id` (`Restrict`). Populated when posted and `VarianceQuantity != 0`. |
| `Notes` | `string?` | Optional, max 500. |

**Derived helper (not stored):** `VarianceQuantity` = `PhysicalQuantity.HasValue ? PhysicalQuantity.Value - SystemQuantitySnapshot : (decimal?)null`.
- `> 0`: Surplus → `Increase` adjustment of `VarianceQuantity`.
- `< 0`: Shortage → `Decrease` adjustment of `|VarianceQuantity|`.
- `== 0`: Match → line retained in session, **no** movement created.

**Constraints:**
- Unique index: `UX_StocktakeLines_StocktakeSessionId_ProductVariantId`.
- Check constraints:
  - `CK_StocktakeLines_SystemQuantitySnapshot_NonNegative` (`[SystemQuantitySnapshot] >= 0`)
  - `CK_StocktakeLines_PhysicalQuantity_NonNegative` (`[PhysicalQuantity] IS NULL OR [PhysicalQuantity] >= 0`)

---

## 7. Relationships with Existing Catalog Entities

```mermaid
erDiagram
    Category ||--o{ Product : classifies
    Brand o|--o{ Product : brands
    Product ||--|{ ProductVariant : contains

    Warehouse ||--o{ StockBalance : stores
    Product ||--o{ StockBalance : aggregates
    ProductVariant ||--o| StockBalance : "tracked by (1 per warehouse)"

    Warehouse ||--o{ StockMovement : records
    Product ||--o{ StockMovement : references
    ProductVariant ||--o{ StockMovement : references
    OpeningBalanceBatch o|--o{ StockMovement : groups
    StocktakeSession o|--o{ StockMovement : adjusts

    Warehouse ||--o{ OpeningBalanceBatch : scopes
    Warehouse ||--o{ StocktakeSession : scopes
    StocktakeSession ||--|{ StocktakeLine : counts
    Product ||--o{ StocktakeLine : rolls_up
    ProductVariant ||--o{ StocktakeLine : counts
    StockMovement o|--o| StocktakeLine : resolves
```

**Product & Variant Consistency Rules:**
- **Zero Catalog changes:** No properties, columns, or migrations are added to `Product`, `ProductVariant`, `Category`, or `Brand`.
- **Stable Identity Linking:** All Inventory FKs reference `ProductVariant.Id` and `Product.Id` — never `Sku`. `StockMovement.SkuSnapshot` preserves the SKU text at the time the movement was posted.
- **Server-Side Derivation:** Every Inventory write loads the target `ProductVariant` from persistence and derives `ProductId` from the persisted `ProductVariant` → `Product` relationship (`EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn)`). Client-supplied `ProductId` values are **never trusted**; if a request supplies a `ProductId` for context, the server verifies it matches the variant's persisted parent `ProductId` and rejects any mismatch with a validation error (`ProductVariantMismatch`).
- **Delete Protection:** All FKs use `DeleteBehavior.Restrict`.

---

## 8. Functional Requirements & Workflows

### FR-1: Stock Balances & Product Totals

- Display current SKU-level stock balances for the active default warehouse.
- Show **all active SKUs** by default, including SKUs with `0` stock and SKUs that do not yet have a `StockBalance` row (displayed as `0`).
- Support `IncludeInactive` toggle so admins can inspect remaining stock on inactive Products or Variants and jump to Adjustments, Stocktaking, or History.
- Default page size: **25** items per page (server-side paging).
- Support filtering by Product Name (partial), SKU (exact normalized match), Barcode (exact match), Category, Brand, Size (partial), Color (partial), and stock state (`All` / `In Stock` / `Out of Stock`).
- Display calculated **Product-level total stock** (`SUM(StockBalance.QuantityOnHand)` across the Product's SKUs) on both the Product Stock Details view and summary column/rollup.
- Read-only view: quantities cannot be edited directly.

### FR-2: Stock Movement Ledger (Read-Only)

- Display chronological, immutable stock movement history (newest first), paginated (default page size **25**).
- Filter by Product, SKU/Variant, Barcode, Movement Type, Direction, Source Type, Opening Balance Batch, Stocktake Session, Date Range, and Acting User.
- Columns: Timestamp, Product Name, SKU Snapshot (plus indicator/live SKU if the variant's current SKU changed), Movement Type, Direction, Quantity (`+X` / `-X`), `BalanceAfter`, Source/Batch/Session link, Reason, Notes, and Acting User (`AspNetUsers.UserName`).
- Zero edit or delete actions anywhere in UI, Controller, Application, or Store.

### FR-3: Opening Balance Batch Entry

1. Admin submits optional batch notes and one or more lines `(ProductVariantId, Quantity)`. (Any client-supplied `ProductId`, if sent, is verified against the persisted variant and never trusted as authoritative.)
2. Validation rules:
   - At least one line is required.
   - No duplicate `ProductVariantId` within the same batch.
   - Every `ProductVariantId` must exist and both the Variant and its parent Product must be **active** (inactive SKUs are rejected).
   - Every `Quantity` must be strictly positive (`> 0`) with scale `<= 3`.
   - Each SKU may have **only one** Opening Balance per warehouse; if an `OpeningBalance` movement already exists for a submitted SKU, reject the entire batch with a clear error listing the conflicting SKU(s).
3. Execution (single atomic DB transaction with single `TimeProvider` timestamp + unified `sp_getapplock` locking):
   - Resolve active default `Warehouse`.
   - Acquire exclusive transaction-owned `sp_getapplock` locks for all submitted variants in ascending `ProductVariantId` order; abort if any lock call fails or times out.
   - Re-verify variant existence, active flags, parent `ProductId`, and absence of existing Opening Balance movement inside the lock.
   - Create `OpeningBalanceBatch` (`BatchNumber`, `Notes`, `PostedAtUtc`, `PerformedByUserId`).
   - For each line: create/load `StockBalance`, apply `Increase`, insert immutable `StockMovement` (`MovementType = OpeningBalance`, `SourceType = OpeningBalance`, `SkuSnapshot`, `Reason = "Opening balance"`, `OpeningBalanceBatchId = batch.Id`, `BalanceAfter = newBalance`, `OccurredAtUtc = operationTimestampUtc`).
   - Commit atomically. Any error rolls back the entire batch — zero partial postings.
4. Redirect to Opening Balance Batch details displaying the header and all linked movements.

### FR-4: Manual Stock Adjustment

1. Admin selects a SKU (active or inactive — inactive SKUs are allowed so remaining stock can be cleared/corrected), selects **Direction** (`Increase` / `Decrease`), enters **Quantity** (`> 0`, scale `<= 3`), mandatory free-text **Reason**, and optional **Notes**.
2. Server validation rules:
   - `ProductVariantId` must exist; derive canonical `ProductId` from persistence (reject mismatch if a `ProductId` was supplied).
   - `Quantity` must be `> 0` with scale `<= 3`.
   - `Reason` must be non-empty after trimming (max 200 chars).
   - `Notes` is optional (max 1000 chars).
   - If `Direction == Decrease`, validate `availableQuantity >= requestedQuantity` inside the locked transaction.
   - If insufficient, reject without modifying balance or creating a movement, returning localized error including SKU, requested quantity, and available quantity.
3. Execution (single atomic DB transaction with single `TimeProvider` timestamp + unified `sp_getapplock` locking):
   - Resolve active default `Warehouse`.
   - Acquire exclusive `sp_getapplock` for `(WarehouseId, ProductVariantId)`; abort if lock acquisition fails or times out.
   - Load/create `StockBalance`, apply movement, insert immutable `StockMovement` (`MovementType = ManualAdjustment`, `SourceType = ManualAdjustment`, `SkuSnapshot`, `BalanceAfter`, `OccurredAtUtc = operationTimestampUtc`), update `StockBalance.UpdatedAtUtc = operationTimestampUtc`, commit.

### FR-5: Stocktaking (Physical Count)

1. **Create Draft Session:**
   - Admin selects scope: **all active SKUs** or a **selected subset** (by Product, Category, Brand, or explicit SKU selection — allowing inactive SKUs when selected to reconcile remaining stock).
   - System creates `StocktakeSession` (`Status = Draft`, `StartedAtUtc` from `TimeProvider`, `StartedByUserId`) and one `StocktakeLine` per selected SKU capturing `SystemQuantitySnapshot` from live `StockBalance` (defaulting to `0` when no row exists) and `PhysicalQuantity = null`.
2. **Record / Update Counts (Draft):**
   - Admin enters `PhysicalQuantity` (`>= 0`, scale `<= 3`) and optional line notes for each SKU.
   - When a count is recorded/refreshed for a line, the server captures `SystemQuantitySnapshot` from the current balance at that time.
   - **Automatic Rollups:**
     - Per SKU: `VarianceQuantity = PhysicalQuantity - SystemQuantitySnapshot`.
     - Per Product (calculated, never stored): `ProductSystemTotal = SUM(SystemQuantitySnapshot)`, `ProductPhysicalTotal = SUM(PhysicalQuantity)`, `ProductVarianceTotal = SUM(VarianceQuantity)`.
   - Admin may also trigger an explicit **Recount / Refresh System Snapshot** action on a `Draft` session (or drifted lines) to re-capture the latest live system quantity before re-entering physical counts.
3. **Post Session (Single Atomic Transaction):**
   - Verify session is in `Draft` status.
   - Verify every line has a non-null `PhysicalQuantity >= 0` (scale `<= 3`).
   - Acquire exclusive `sp_getapplock` locks for all line variants in ascending `ProductVariantId` order; abort if any lock acquisition fails or times out.
   - **Pre-posting drift validation:** For **every** line, compare live `StockBalance.QuantityOnHand` (or `0` if absent) against `line.SystemQuantitySnapshot`.
     - If **any** line's live balance differs from `SystemQuantitySnapshot`, **reject posting**, roll back immediately, do **not** create any movements or alter any balances, and return `InventoryOutcome.Conflict` (`StocktakeBalanceDrifted`) containing each drifted SKU, its captured snapshot quantity, and its latest live system quantity so the user can review and recount.
   - For each line with `VarianceQuantity != 0`:
     - Verify `liveBalance + VarianceQuantity >= 0`.
     - Apply `Increase` (if `VarianceQuantity > 0`) or `Decrease` (if `VarianceQuantity < 0`) of `|VarianceQuantity|` to `StockBalance`.
     - Insert immutable `StockMovement` (`MovementType = ManualAdjustment`, `SourceType = Stocktake`, `StocktakeSessionId = session.Id`, `SkuSnapshot`, `Reason = "Stocktake variance"`, optional line/session notes, `BalanceAfter`, `OccurredAtUtc = operationTimestampUtc`, `PerformedByUserId`).
     - Link `line.AdjustmentMovementId = movement.Id`.
   - For lines with `VarianceQuantity == 0`: keep the line in the session for audit proof and create **no** movement.
   - Set `Status = Posted`, `PostedAtUtc = operationTimestampUtc`, `PostedByUserId`, and commit atomically.
   - Existing posted movements are **never** modified.
4. **Cancel Draft Session:**
   - Admin may transition a `Draft` session to `Cancelled` (`CancelledAtUtc`, `CancelledByUserId`) without affecting stock balances or movements. `Posted` and `Cancelled` sessions are terminal and immutable.

### FR-6: Negative Stock, Concurrency & Consistent Timestamps

- **No negative stock:** Enforced on the server across Domain, Application, locked transaction, and SQL `CHECK` constraint. Localized error messages display the SKU, requested quantity, and available quantity.
- **Unified concurrency strategy:** All stock-changing operations (`OpeningBalanceBatch`, `ManualAdjustment`, `StocktakePosting`) acquire exclusive transaction-owned `sp_getapplock` locks in sorted `ProductVariantId` order, **verify the return code (`>= 0`) of every call**, and abort on failure or timeout. Combined with `RowVersion` and `UX_StockBalances_WarehouseId_ProductVariantId`, this prevents lost updates, negative stock, and first-time `StockBalance` insert races.
- **Single authoritative timestamp source:** Every command captures `DateTimeOffset operationTimestampUtc = _timeProvider.GetUtcNow();` **once** at the start of the use case and passes that exact timestamp into the store, domain entities, movements, balances, and batch/session headers.

---

## 9. Multi-Warehouse Readiness (Minimal R1 Footprint)

- **Included now:** `Warehouse` table (`Code`, `Name`, `IsDefault`, `IsActive`), required `WarehouseId` FK on `StockBalance`, `StockMovement`, `OpeningBalanceBatch`, `StocktakeSession`, and composite unique indexes scoped by `WarehouseId`.
- **Excluded in R1:** No warehouse CRUD UI, no warehouse selector dropdowns, no warehouse transfer entities, no `IWarehouseService`, and no branch/tenant abstractions.
- **Future path:** Adding multiple warehouses later introduces warehouse management use cases and passes an explicit `WarehouseId` into Inventory contracts with zero destructive changes to historical data.

---

## 10. UI Screens & Navigation

Follow existing `ClothingStoreERP.Web` design tokens (`erp-panel`, `erp-table`, `erp-page-header`, Bootstrap 5 RTL/LTR, SVG icons in `_AppSidebar.cshtml`):

1. **Stock Balances** (`Inventory/Index`) — active SKUs (including `0` stock), default page size `25`, `IncludeInactive` filter, Product-level totals, links to Product Stock / History / Adjust.
2. **Product Stock Details** (`Inventory/Product?id={productId}`) — Product summary with calculated total stock and per-SKU balance table.
3. **Stock Movement Ledger** (`Inventory/Movements`) — read-only paginated movement history (page size `25`), showing `SkuSnapshot` (with current SKU indicator if renamed) and resolved `UserName`.
4. **Manual Stock Adjustment** (`Inventory/Adjust`) — SKU selection (active or inactive), live available stock display, Direction, `decimal(18,3)` Quantity, mandatory free-text Reason, optional Notes.
5. **Opening Balance Batches List** (`Inventory/OpeningBalances`) — paginated list of posted batches.
6. **Create Opening Balance Batch** (`Inventory/CreateOpeningBalance`) — multi-SKU dynamic line entry (active SKUs only, `decimal(18,3)` quantities).
7. **Opening Balance Batch Details** (`Inventory/OpeningBalanceDetails?id={batchId}`) — header and all linked `OpeningBalance` movements.
8. **Stocktake Sessions List** (`Inventory/Stocktakes`) — paginated list of `Draft`, `Posted`, and `Cancelled` sessions.
9. **Create Stocktake Session** (`Inventory/CreateStocktake`) — choose all active SKUs or selected subset (Product / Category / Brand / explicit SKU list, allowing inactive SKUs when explicitly picked).
10. **Stocktake Session Details / Count Entry** (`Inventory/StocktakeDetails?id={sessionId}`) — per-SKU count entry (`decimal(18,3)`), Product-level physical totals, variance indicators, drift error banner showing latest system quantity with **Refresh System Quantities / Recount** action, Save Draft / Post / Cancel actions.

**Sidebar Navigation (`SidebarNavigation.cs`):**
Add Admin-only `"Inventory_Title"` group with:
- Stock Balances (`Inventory/Index`)
- Movements (`Inventory/Movements`)
- Opening Balances (`Inventory/OpeningBalances`)
- Stocktaking (`Inventory/Stocktakes`)

---

## 11. Localization Requirements (`ar-EG` and `en-US`)

All UI strings must be added to **both** `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG`) with exact 1:1 key parity (verified by `SharedResourceTests`).

Reuse existing keys where applicable (`Common_*`, `Catalog_Product`, `Catalog_Sku`, `Catalog_Barcode`, `Catalog_Size`, `Catalog_Color`, `Catalog_Category`, `Catalog_Brand`).

Required `Inventory_*` key groups:
- **Navigation & Titles:** `Inventory_Title`, `Inventory_BalancesTitle`, `Inventory_ProductStockTitle`, `Inventory_MovementsTitle`, `Inventory_AdjustTitle`, `Inventory_OpeningBalancesTitle`, `Inventory_CreateOpeningBalanceTitle`, `Inventory_OpeningBalanceDetailsTitle`, `Inventory_StocktakesTitle`, `Inventory_CreateStocktakeTitle`, `Inventory_StocktakeDetailsTitle`.
- **Fields & Columns:** `Inventory_QuantityOnHand`, `Inventory_TotalProductStock`, `Inventory_AvailableQuantity`, `Inventory_Quantity`, `Inventory_Direction`, `Inventory_MovementType`, `Inventory_SourceType`, `Inventory_Reason`, `Inventory_Notes`, `Inventory_BalanceAfter`, `Inventory_SkuSnapshot`, `Inventory_CurrentSku`, `Inventory_OccurredAt`, `Inventory_PerformedBy`, `Inventory_BatchNumber`, `Inventory_LineCount`, `Inventory_TotalUnits`, `Inventory_ReferenceNumber`, `Inventory_SystemQuantity`, `Inventory_PhysicalQuantity`, `Inventory_Variance`, `Inventory_Status`, `Inventory_InStock`, `Inventory_OutOfStock`, `Inventory_StocktakeScope_AllActive`, `Inventory_StocktakeScope_Subset`.
- **Enums:** `Inventory_Direction_Increase`, `Inventory_Direction_Decrease`, `Inventory_MovementType_OpeningBalance`, `Inventory_MovementType_ManualAdjustment`, `Inventory_Source_OpeningBalance`, `Inventory_Source_ManualAdjustment`, `Inventory_Source_Stocktake`, `Inventory_StocktakeStatus_Draft`, `Inventory_StocktakeStatus_Posted`, `Inventory_StocktakeStatus_Cancelled`.
- **Actions & Alerts:** `Inventory_AdjustStock`, `Inventory_NewOpeningBalance`, `Inventory_NewStocktake`, `Inventory_SaveDraft`, `Inventory_PostStocktake`, `Inventory_CancelStocktake`, `Inventory_RefreshSnapshots`, `Inventory_ViewHistory`, `Inventory_AddLine`, `Inventory_AdjustmentPosted`, `Inventory_OpeningBalancePosted`, `Inventory_StocktakeSaved`, `Inventory_StocktakePosted`, `Inventory_StocktakeCancelled`, `Inventory_SnapshotsRefreshed`.
- **Validation & Errors:**
  - `Inventory_Error_InsufficientStock` (includes SKU, requested quantity, and available quantity)
  - `Inventory_Error_QuantityPositive`
  - `Inventory_Error_QuantityScale` (max 3 decimal places)
  - `Inventory_Error_PhysicalQuantityNonNegative`
  - `Inventory_Error_PhysicalQuantityRequiredForPost`
  - `Inventory_Error_ReasonRequired`
  - `Inventory_Error_VariantNotFound`
  - `Inventory_Error_ProductNotFound`
  - `Inventory_Error_ProductVariantMismatch`
  - `Inventory_Error_DuplicateVariantLine`
  - `Inventory_Error_AtLeastOneLine`
  - `Inventory_Error_OpeningBalanceExists`
  - `Inventory_Error_InactiveSkuNotAllowedForOpeningBalance`
  - `Inventory_Error_StocktakeNotDraft`
  - `Inventory_Error_StocktakeBalanceDrifted` (includes drifted SKU, captured snapshot, and latest live quantity)
  - `Inventory_Error_MovementImmutable`
  - `Inventory_Error_LockFailed`
  - `Inventory_Error_ConcurrencyConflict`
  - `Inventory_Error_DefaultWarehouseMissing`
  - `Inventory_Error_Persistence`
- **Seed Management (`/seed`):** `InitialSetup_DefaultWarehouseTitle`, `InitialSetup_DefaultWarehouseAvailable`, `InitialSetup_DefaultWarehouseExists`, `InitialSetup_DefaultWarehouseCreated`, `InitialSetup_DefaultWarehouseStatusFailure`, `InitialSetup_DefaultWarehouseProvisionFailure`, `InitialSetup_DefaultWarehouseSubmit`.
- **Hints & Empty States:** `Inventory_NoBalances`, `Inventory_NoMovements`, `Inventory_NoOpeningBalances`, `Inventory_NoStocktakes`, `Inventory_ReadOnlyLedgerHint`, `Inventory_ProductTotalHint`, `Inventory_StocktakeVarianceHint`, `Inventory_StocktakeDriftHint`, `Inventory_DefaultWarehouseMissingHint`.

---

## 12. Acceptance Criteria

1. Stock balance is tracked independently per `ProductVariant` / SKU using `decimal(18,3)` inside the single default warehouse; Catalog entities and migrations remain untouched.
2. `Inventory/Index` shows all active SKUs (including `0` stock and uninitialized variants) with default page size `25`.
3. Product-level total stock equals `SUM(StockBalance.QuantityOnHand)` across the Product's SKUs.
4. Every `StockBalance`, `StockMovement`, and `StocktakeLine` references both `ProductId` and `ProductVariantId`, with `ProductId` always derived from the persisted `ProductVariant` on the server.
5. Every `StockMovement` stores `SkuSnapshot`, `MovementType`, `Direction`, positive `Quantity` (`decimal(18,3)`), `BalanceAfter`, `SourceType`, required `Reason`, optional `Notes`, authoritative `TimeProvider` timestamp, and `PerformedByUserId` (username resolved from Identity).
6. Balance updates and movement inserts commit or roll back atomically inside one transaction using the unified `sp_getapplock` helper (verifying return code `>= 0` on every call) plus `RowVersion` and SQL `CHECK` constraints.
7. Any stock-out exceeding available stock is rejected server-side with a clear localized message showing available quantity, leaving balance and ledger unchanged.
8. Posted `StockMovement` records cannot be edited or deleted via UI, Application, Store, or `ApplicationDbContext` (no DB trigger in R1).
9. Manual Adjustments require a mandatory free-text reason, accept optional notes, and are allowed on inactive SKUs to clear remaining stock.
10. Opening Balance batches accept multiple active SKUs in one submission, create one `OpeningBalance` movement per SKU linked to the batch, reject inactive SKUs, and enforce at most one Opening Balance per SKU per warehouse (including filtered unique index in SQL Server).
11. Stocktaking supports `Draft → Posted / Cancelled`, all-active or subset selection, inactive SKUs when selected, nullable `PhysicalQuantity` while drafting, automatic Product-level physical totals, retention of zero-variance lines without movements, and **pre-posting drift validation** that rejects posting with latest live quantities if any line's balance changed since capture.
12. All operations share one authoritative `TimeProvider` timestamp per command so batch/session headers, movements, and balance updates carry consistent timestamps.
13. When no active default warehouse exists, read requests display `DefaultWarehouseMissing` and write requests abort cleanly without silently creating a warehouse.
14. All Inventory routes enforce `[Authorize(Policy = "AdminOnly")]` and all UI keys have 1:1 `en-US` / `ar-EG` parity.

---

## 13. Resolved Open Questions

All Open Questions identified in Phase 1 have been resolved and applied throughout `spec.md`, `plan.md`, and `tasks.md`:

| ID | Status | Approved Decision |
|---|---|---|
| **OQ-1** | Resolved | Use `decimal(18,3)` for all stock quantities (scale `<= 3`). |
| **OQ-2** | Resolved | Store `SkuSnapshot` on `StockMovement` at posting time. |
| **OQ-3** | Resolved | Use mandatory free-text adjustment `Reason` in R1 (`Notes` optional). |
| **OQ-4** | Resolved | Defer Reverse Movement UI in R1. Corrections use new Manual Adjustment movements. |
| **OQ-5** | Resolved | Allow only **one** Opening Balance per SKU per warehouse. Subsequent corrections use Stock Adjustments. |
| **OQ-6** | Resolved | Allow viewing history and using Adjustments/Stocktaking for inactive SKUs (e.g., to clear remaining stock). Disallow Opening Balances for inactive SKUs. |
| **OQ-7** | Resolved | `Draft → Posted / Cancelled` lifecycle; capture system quantity when count is recorded; pre-posting validation rejects posting on drift and displays latest system quantity for review/recount; support all active SKUs or selected subset; keep zero-variance lines without creating movements. |
| **OQ-8** | Resolved | All seed operations are initiated exclusively through the centralized `/seed` Seed Management page (`InitialSetupController`). Default Warehouse provisioning uses `IDefaultWarehouseSetupWorkflow` / `DefaultWarehouseProvisioner` via `POST /seed/warehouse` (preserving all `/seed` security checks and idempotency) — never via GET/read requests, web startup, or `ClothingStoreERP.Seed` CLI. `ClothingStoreERP.Seed` CLI remains unchanged. Missing default warehouse fails cleanly on Inventory reads and writes. |
| **OQ-9** | Resolved | R1 tracks quantities only. No stock valuation, unit cost, or costing method. |
| **OQ-10** | Resolved | Low-stock thresholds and alerts are deferred out of R1. |
| **OQ-11** | Resolved | Enforce `StockMovement` immutability through Domain, Application/Web, and `ApplicationDbContext` safeguards. Do **not** add a database trigger in R1. |
| **OQ-12** | Resolved | Use `docs/specs/INV-001-Inventory-Management/` to match the repository's feature-spec naming convention. |
| **OQ-13** | Resolved | Resolve acting user's display name from Identity (`AspNetUsers.UserName`) using stored `PerformedByUserId` (no username snapshot). |
| **OQ-14** | Resolved | Display all active SKUs on `Inventory/Index`, including zero stock (and SKUs with no `StockBalance` row yet). Default page size: `25`. |

**Remaining Open Questions / Blockers:** None. Ready for final approval to begin implementation.

---

## 14. Cross-Reference — Accounting Integration (`ACC-001` Phase 9)

Inventory GL integration rules are owned by [ACC-001 `spec.md`](../ACC-001-accounting/spec.md) (§8.10, §8.11, §12.2) and [ACC-001 `plan.md`](../ACC-001-accounting/plan.md) §5 (`DEC-09-01`, `DEC-09-02`, `DEC-09-03`). Summary of binding cross-module constraints once Phase 9 is implemented and `IsInventoryIntegrationActive` is explicitly enabled:

- **`DEC-09-01` (Opening Balance Ownership — Option A Approved, Zero Migration):** `OpeningBalanceRecord.ReferenceEntityId` for `Inventory` is standardized to `WarehouseId`. `AccountingStore.PostOpeningBalancesAsync` exclusively owns GL posting of accounting cutover opening balances; `InventoryStore.ExecuteOpeningBalanceBatchAsync` owns operational inventory balance creation. Symmetric cross-workflow checks fail closed on overlap, ambiguous ownership, or legacy records whose meaning cannot be safely established. Post-cutover additions use `ManualAdjustment` Increase or `PurchaseInvoice`.
- **`DEC-09-02` (Zero-Cost Positive-Quantity Validation):** When `IsInventoryIntegrationActive == true`, positive-quantity Opening Balance lines, Manual Adjustment Increases, and zero-stock Stocktake Surpluses require `TotalValue > 0`. Negative values are always rejected; flag-off behavior and zero-variance Stocktake lines are preserved unchanged.
- **`DEC-09-03` (Stocktake Session Lock):** Stocktake posting, cancellation (explicit transaction), count saving, and snapshot refresh acquire the **`Stocktake Session Lock`** (`ClothingStoreERP:Inventory:Stocktake:{sessionId:N}`) **before** checking `Draft` status, acquiring sorted `Inventory:Balance` locks, or calling `IAccountingPostingEngine`. *(Note: `StocktakeSession` has no `RowVersion` column.)*
- **No Reversal Workflow:** R1 immutability remains preserved; corrections use compensating `ManualAdjustment` movements.
