# Opening Balance Entity Selectors — Tasks

**Feature ID:** MVP-04  
**Folder:** `docs/specs/MVP-04-opening-balance-selectors/`  
**Status:** Completed — Live SQL & Read-Only Browser Verified (JS form add/remove/type-switch browser QA pending a fresh unposted DB)  
**Execution Order:** 3 of 5 (`MVP-01` → `MVP-03` → **`MVP-04`** → `MVP-02` → `MVP-05`)

---

## Ordered Implementation Tasks

### [x] MVP-04-T01 — Audit `Warehouse` Entity & `AccountingController` Test Call Sites
- **Files (Read-Only):** `Domain/Inventory/Warehouse.cs`, `Infrastructure/Inventory/InventoryStore.cs`, `tests/` (grep `new AccountingController`)
- **Action:** Confirm exact `Warehouse` fields (`Id`, `Name`, `Code`, `IsDefault`, `IsActive`), check for existing default-warehouse helper in `InventoryStore`, and locate every test instantiating `AccountingController`.
- **Acceptance Criteria:**
  - Exact field names and existing test impact documented before editing.

### [x] MVP-04-T02 — Add Read-Only `GetDefaultWarehouseAsync`
- **Files:** `InventoryContracts.cs`, `InventoryUseCases.cs`, `InventoryStore.cs`
- **Action:** Add minimal read-only query returning the active default warehouse (zero schema changes, zero write changes).
- **Acceptance Criteria:**
  - Returns `null` cleanly when no active default warehouse exists.
  - Reuses existing `IsDefault && IsActive` convention in `InventoryStore`.

### [x] MVP-04-T03 — Add EN/AR Localization Keys
- **Files:** `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Action:** Add keys from `spec.md` §4 (`Accounting_SelectCustomer`, `Accounting_SelectSupplier`, `Accounting_SelectWarehouse`, `Accounting_ReferenceNotRequired`, `Accounting_NoDefaultWarehouseWarning`, `Accounting_LookupTruncatedWarning`).
- **Acceptance Criteria:**
  - 1:1 EN/AR parity verified by `SharedResourceTests`.

### [x] MVP-04-T04 — Update `OpeningBalancesViewModel` & `AccountingController`
- **Files:** `Models/AccountingViewModels.cs`, `Controllers/AccountingController.cs`, impacted test constructors
- **Action:** Inject `ISalesUseCases`, `IPurchasingUseCases`, `IInventoryUseCases`; load full paged Customer/Supplier options (marking inactive entries) + default Warehouse; populate `ReferenceEntityDisplayNames` for posted records.
- **Acceptance Criteria:**
  - Handles > 100 customers/suppliers without silent truncation (loop with safety cap & warning flag).
  - Sets `DefaultWarehouseMissing = true` when no active default warehouse exists.
  - Existing `AccountingController` tests updated and green.

### [x] MVP-04-T05 — Update `OpeningBalances.cshtml` & `wwwroot/js/accounting.js`
- **Status note:** Read-only posted table name resolution & `!Model.HasExistingRecords` guard verified in live EN/AR browser QA. Live JS add/remove/type-switch browser testing requires a fresh DB with zero opening-balance records (not yet executed).
- **Files:** `Views/Accounting/OpeningBalances.cshtml`, `wwwroot/js/accounting.js`
- **Action:** Replace raw GUID `<input>` (both existing rows and `<template>`) with single bound hidden `ReferenceEntityId` + type-driven UI-only selectors (`Customer`, `Supplier`, `Inventory`, `GeneralLedger`). Resolve names in `@else` posted records table.
- **Acceptance Criteria:**
  - Exactly one `name="Lines[i].ReferenceEntityId"` per row in DOM.
  - Changing `SubledgerType` swaps picker and clears stale ID (auto-selects default warehouse for `Inventory`).
  - Works seamlessly on initial load, POST validation error round-trip, `Add Line`, and `Remove Line`.
  - Posted table preserves the `@if (!Model.HasExistingRecords)` guard (no additional opening-balance posting allowed after existing records exist) and shows human-readable entity names with ID fallback.
  - Clean RTL/LTR rendering in both `ar-EG` and `en-US`.

### [x] MVP-04-T06 — Write Tests & Verify Build
- **Files:** Unit tests for `GetDefaultWarehouseAsync` and `OpeningBalances` selector loading/binding.
- **Action:** Verify >100 lookup paging, inactive labels, missing warehouse flag, display name resolution, and zero edits to `AccountingStore.PostOpeningBalancesAsync`.
- **Acceptance Criteria:**
  - Release build `0 Warning(s) / 0 Error(s)`.
  - Full unit test suite green.
