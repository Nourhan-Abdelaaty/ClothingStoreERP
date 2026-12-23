# Opening Balance Entity Selectors — Implementation Plan

**Feature ID:** MVP-04  
**Folder:** `docs/specs/MVP-04-opening-balance-selectors/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 3 of 5 (`MVP-01` → `MVP-03` → **`MVP-04`** → `MVP-02` → `MVP-05`)

---

## 1. Files Expected to Change

### Application & Infrastructure (Minimal Read-Only Warehouse Lookup)
1. `src/ClothingStoreERP.Application/Inventory/InventoryContracts.cs`
   - Add read-only record `WarehouseOptionResult(Guid Id, string Name, string Code, bool IsActive)` (check exact `Warehouse` entity properties in `Domain/Inventory/Warehouse.cs` before naming fields).
   - Add `Task<WarehouseOptionResult?> GetDefaultWarehouseAsync(CancellationToken cancellationToken = default)` (or `InventoryResult<WarehouseOptionResult?>` matching repo conventions) on `IInventoryStore` and `IInventoryUseCases`.
2. `src/ClothingStoreERP.Infrastructure/Inventory/InventoryStore.cs`
   - Implement `GetDefaultWarehouseAsync` querying `Warehouses.AsNoTracking()` for the single active default warehouse (zero write changes).
3. `src/ClothingStoreERP.Application/Inventory/InventoryUseCases.cs`
   - Delegate `GetDefaultWarehouseAsync` to `_store`.

### Web Layer
4. `src/ClothingStoreERP.Web/Models/AccountingViewModels.cs`
   - Add `ReferenceEntityOptionViewModel(Guid Id, string Label, bool IsActive)`.
   - Extend `OpeningBalancesViewModel` with:
     - `IReadOnlyList<ReferenceEntityOptionViewModel> CustomerOptions`
     - `IReadOnlyList<ReferenceEntityOptionViewModel> SupplierOptions`
     - `IReadOnlyList<ReferenceEntityOptionViewModel> WarehouseOptions`
     - `bool DefaultWarehouseMissing`
     - `bool ReferenceLookupsTruncated`
     - `IReadOnlyDictionary<Guid, string> ReferenceEntityDisplayNames` (used in the read-only posted table).
5. `src/ClothingStoreERP.Web/Controllers/AccountingController.cs`
   - Inject `ISalesUseCases`, `IPurchasingUseCases`, and `IInventoryUseCases`.
   - In `PopulateOpeningBalancesViewModelAsync`, load all Customers, Suppliers (paged loop with cap), and default Warehouse, and populate `ReferenceEntityDisplayNames` for posted records.
   - Do **not** alter `PostOpeningBalances` business logic or `AccountingStore`.
6. `src/ClothingStoreERP.Web/Views/Accounting/OpeningBalances.cshtml`
   - Replace `<input placeholder="GUID" />` (`lines 187, 239`) with clean `data-accounting-ref-container` holding:
     - Hidden `<input type="hidden" name="Lines[@i].ReferenceEntityId" value="@Model.Lines[i].ReferenceEntityId" data-accounting-ref-value />` (single authoritative bound field per row!).
     - Three mutually-exclusive UI-only pickers (NO `name` attribute, so zero duplicate POST keys): `data-accounting-ref-select="Customer"`, `"Supplier"`, `"Inventory"`, plus `data-accounting-ref-none` span for `"GeneralLedger"`.
   - Show warning banner if `Model.DefaultWarehouseMissing` or `Model.ReferenceLookupsTruncated`.
   - In `@else` posted records table (`line 273`), render resolved name from `Model.ReferenceEntityDisplayNames` with ID fallback.
7. `src/ClothingStoreERP.Web/wwwroot/js/accounting.js`
   - Extend `initBalancedLinesForm` with `syncReferencePicker(row, clearOnTypeChange)`:
     - Shows the matching picker for `Lines[i].SubledgerType`, hides others.
     - On `SubledgerType` change: clears hidden value (or auto-selects default warehouse when only 1 `Inventory` option exists).
     - On picker change: copies selected GUID into `[data-accounting-ref-value]`.
     - Runs on initial load (preserving POST round-trip selections!), on `Add Line`, and cleanly after `reindexRows()`.
8. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`.

### Tests
9. `tests/ClothingStoreERP.UnitTests/Inventory/` (new test for `GetDefaultWarehouseAsync`).
10. Update any existing unit tests constructing `AccountingController` with the new constructor dependencies.
11. `tests/ClothingStoreERP.UnitTests/Web/OpeningBalancesSelectorsTests.cs` (new) — verify lookup loading beyond 100 rows, inactive party labeling, missing default warehouse flag, display-name resolution for posted records, and unambiguous form binding.

---

## 2. Implementation Sequence

1. Verify `Warehouse` entity columns & existing `IInventoryStore` warehouse queries (avoid duplicating if a private helper already exists in `InventoryStore.cs`).
2. Add `GetDefaultWarehouseAsync` + unit test.
3. Add EN/AR resource keys (`SharedResourceTests`).
4. Update `OpeningBalancesViewModel`, `AccountingController` DI & lookup loader, and fix any test constructor call sites.
5. Update `OpeningBalances.cshtml` and `wwwroot/js/accounting.js`.
6. Verify POST binding, validation round-trip, add/remove row reindexing, and posted table name display.
7. Run Release build and full unit test suite.

---

## 3. Verification Strategy

- **Binding Guarantee:** Because only `<input type="hidden" name="Lines[i].ReferenceEntityId" />` carries a `name`, ASP.NET Core ALWAYS receives exactly one value per row regardless of JS state or browser behavior.
- **No Truncation:** Unit test with mocked 150 customers confirms all 150 appear in `CustomerOptions`.
- **Server Authority Preserved:** Zero edits to `AccountingStore.PostOpeningBalancesAsync`.
- **Build & Test:** Release build `0 Warning(s) / 0 Error(s)`; all unit tests pass.
