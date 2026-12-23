# Opening Balance Entity Selectors — Specification

**Feature ID:** MVP-04  
**Folder:** `docs/specs/MVP-04-opening-balance-selectors/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 3 of 5 (`MVP-01` → `MVP-03` → **`MVP-04`** → `MVP-02` → `MVP-05`)  
**Scope:** Single-shop retail MVP (`en-US` LTR / `ar-EG` RTL). Replace raw `GUID` text inputs for `ReferenceEntityId` on `Accounting/OpeningBalances.cshtml` with dynamic, human-readable `Customer`, `Supplier`, and `Warehouse` selectors driven by `SubledgerType`.  
**References:** `docs/specs/ACC-001-accounting/` (§5.4, `DEC-09-01`), `docs/specs/INV-001-Inventory-Management/`, `docs/specs/INT-001/`

---

## 1. Objective

Eliminate a severe onboarding usability blocker: when posting accounting opening balances on `/Accounting/OpeningBalances`, users currently must paste raw database `GUID` strings into `<input placeholder="GUID" />` (`OpeningBalances.cshtml:187` and `:239`) for `Customer`, `Supplier`, and `Inventory` subledger lines.

No normal retail shop owner or accountant knows internal `Customer.Id`, `Supplier.Id`, or `Warehouse.Id` GUIDs. Replacing those text inputs with type-specific dropdown selectors makes opening-balance setup usable through the UI without database queries.

---

## 2. Current Implementation Findings

1. **Raw GUID input:** `src/ClothingStoreERP.Web/Views/Accounting/OpeningBalances.cshtml`:
   - Existing row (`line 187`): `<input name="Lines[@i].ReferenceEntityId" value="@Model.Lines[i].ReferenceEntityId" ... placeholder="GUID" />`
   - Template row (`line 239`): `<input name="Lines[0].ReferenceEntityId" value="" ... placeholder="GUID" />`
2. **Existing client-side JS:** `src/ClothingStoreERP.Web/wwwroot/js/accounting.js` (`initBalancedLinesForm`, lines 20–120+) already manages adding/removing rows, reindexing `Lines[i].*`, and live Debit/Credit totals.
3. **Controller DI:** `AccountingController.cs` (lines 18–27) currently injects only `IAccountingUseCases` and `IStringLocalizer<SharedResource>`.
4. **Cross-module lookup caps verified:**
   - `SalesDefaults.MaxPageSize = 100` (`SalesContracts.cs:10`).
   - `PurchasingDefaults.MaxPageSize = 100` (`PurchasingContracts.cs:9`).
   - Using `SearchCustomersAsync(PageSize = 100)` or `SearchSuppliersAsync(PageSize = 100)` alone would **silently truncate** shops with >100 customers or suppliers! We must either loop pages cleanly (bounded safeguard) or expose a lightweight lookup query.
5. **Missing Warehouse lookup:** `IInventoryUseCases` does **not** currently expose a read-only `GetDefaultWarehouseAsync()` method. (Inventory opening balances bind `ReferenceEntityId` to the active default `Warehouse.Id` per approved decision **`DEC-09-01`**.)
6. **Single-posting guard preserved (Approved Decision):** `OpeningBalances.cshtml:110` wraps the entire posting form inside `@if (!Model.HasExistingRecords)`. Once **any** opening-balance record exists, the UI switches to read-only table view (`lines 251–285`) and does **not** allow additional opening-balance posting through this UI. In that read-only posted table (`line 273`), `rec.ReferenceEntityId?.ToString()` currently displays a raw GUID — MVP-04 resolves and displays human-readable entity names there instead of raw GUIDs while preserving the `!Model.HasExistingRecords` guard intact (`DEC-09-01`).

---

## 3. Functional Requirements

### FR-01: Dynamic Reference Entity Selectors by `SubledgerType`
For each row in `OpeningBalances.cshtml` (both rendered rows and `<template data-accounting-line-template>`):
- Render a single bound hidden/submitted field OR visible `<select>` per type mapped to `Lines[i].ReferenceEntityId` (ensure **only one** active `name="Lines[i].ReferenceEntityId"` submits per row so ASP.NET Core model binding is unambiguous!):
  - **`GeneralLedger`:** Reference selector disabled/cleared (displays `—` / *"Not required"*). Submits empty/null.
  - **`Customer`:** `<select>` populated with shop Customers (label: `{Name}` + phone/inactive tag when relevant, value: `Customer.Id`).
  - **`Supplier`:** `<select>` populated with shop Suppliers (label: `{Name}` + phone/inactive tag when relevant, value: `Supplier.Id`).
  - **`Inventory`:** `<select>` populated with the active default `Warehouse` (auto-selected when single default warehouse exists, per `DEC-09-01`, label: `{Warehouse.Name} ({Code})` or active default label, value: `Warehouse.Id`).
- When a user changes `Lines[i].SubledgerType`:
  - Immediately switch visible picker to the matching list.
  - Clear the previous `ReferenceEntityId` so a Customer ID can never accidentally be submitted on a Supplier/Inventory line.
  - For `Inventory`, auto-select the default warehouse if available.
- Newly added rows (via `[data-accounting-add-line]`) and reindexed rows preserve selector behavior and `Lines[i].ReferenceEntityId` binding.
- Validation round-trip (POST failure): preserve each row's selected `SubledgerType` AND selected `ReferenceEntityId` on re-render.

### FR-02: Human-Readable Display in Posted Opening Balances Table
On the `@else` read-only table (`OpeningBalances.cshtml:251–285`), resolve `rec.ReferenceEntityId` using the loaded Customer / Supplier / Warehouse lookup maps to display:
- Name (e.g., `"Ahmed Ali"`, `"Cairo Textiles"`, `"Main Warehouse"`).
- Fallback cleanly to the short/full ID only if an entity was somehow deleted/missing.

### FR-03: Complete Lookup Loading (No Silent Truncation at 100)
- **Customers & Suppliers:** Load all entries by iterating pages (`PageSize = 100`, `PageNumber = 1, 2, ...` up to `TotalCount`, with a sensible safety ceiling e.g., 20 pages / 2,000 records — or display a localized notice if truncated).
  - Include inactive customers/suppliers too (marked `(Inactive)` / `(غير نشط)`) because a shop may carry an opening AR/AP balance for an inactive party!
- **Warehouse:** Add minimal read-only `GetDefaultWarehouseAsync(CancellationToken)` on `IInventoryStore` and `IInventoryUseCases` (returns `WarehouseLookupResult(Guid Id, string Name, string Code, bool IsActive)` or nullable/result matching `InventoryContracts` conventions).
  - If no active default warehouse exists when user tries to pick `Inventory`, display a clear inline warning (linking or referring to `/seed` provisioning per existing architecture — never auto-creating a warehouse).

### FR-04: Non-Goals / Out of Scope
- Do **not** alter `AccountingStore.PostOpeningBalancesAsync` validation (`InvalidInventoryOpeningBalanceReference`, `OpeningBalanceOwnershipAmbiguous`, balanced entry checks, cutover rules).
- Do **not** remove the `@if (!Model.HasExistingRecords)` single-batch UI guard.
- Do **not** add inline modal creation of new Customers/Suppliers on this page.
- Do **not** change database schema or add migrations.

---

## 4. Authorization, Validation & Localization

- **Authorization:** `[Authorize(Policy = "AdminOnly")]` on `AccountingController` (inherited). Global antiforgery token applies to `PostOpeningBalances`.
- **Validation:**
  - Client-side UX prevents picking a mismatched entity type and disables/clears `ReferenceEntityId` for `GeneralLedger`.
  - Server-side `AccountingStore.PostOpeningBalancesAsync` remains strictly authoritative (validates entity existence, `DEC-09-01` Warehouse ID for `Inventory`, balanced Debit/Credit, open period on `CutoverDate`).
  - If `SubledgerType != GeneralLedger` and `ReferenceEntityId` is empty, return clear localized error (`Accounting_Error_ReferenceEntityRequired` or existing backend error code — verify exact code in `AccountingStore.cs` during T01).
- **Localization (`en-US` / `ar-EG`):**
  - Add 1:1 keys to `SharedResource.resx` and `SharedResource.ar-EG.resx`:
    - `Accounting_SelectCustomer`, `Accounting_SelectSupplier`, `Accounting_SelectWarehouse`
    - `Accounting_ReferenceNotRequired`
    - `Accounting_NoDefaultWarehouseWarning`
    - `Accounting_LookupTruncatedWarning`
  - Reuse existing `Common_Inactive` suffix for inactive customers/suppliers.
  - RTL/LTR: `<select>` elements inherit page direction; phone numbers/codes/IDs formatted with `dir="ltr"`.

---

## 5. Edge Cases & Failure Handling

| Case | Expected Behavior |
|------|-------------------|
| User submits `GeneralLedger` line | `ReferenceEntityId` submits empty/null; no JS errors. |
| User picks `Customer`, selects a customer, then switches `SubledgerType` to `Supplier` | Old Customer ID is immediately cleared; Supplier dropdown appears with blank placeholder. |
| User adds a 3rd/4th row via `Add Line` | Clone initializes `SubledgerType = GeneralLedger` with disabled picker; changing type activates matching picker with correctly reindexed `Lines[index].ReferenceEntityId`. |
| User removes a row and remaining rows reindex | Each remaining row keeps its selected `SubledgerType` and `ReferenceEntityId`. |
| Shop has 0 customers or 0 suppliers | Dropdown renders placeholder only (no crash). |
| Shop has > 100 customers or suppliers | Page loop fetches full set beyond 100 (up to safety cap with explicit warning if exceeded). |
| No active default warehouse provisioned | `Inventory` dropdown shows empty/disabled with warning message; backend still rejects invalid reference fail-closed. |
| POST fails validation (e.g., unbalanced entry) | Re-rendered form restores exact `SubledgerType` and selected `ReferenceEntityId` for every row. |
| `HasExistingRecords == true` (read-only view) | Posted table shows resolved entity names instead of raw GUIDs. |

---

## 6. Dependencies & Risks

- **Dependencies:** None (independent of MVP-01, MVP-02, MVP-03, MVP-05).
- **Zero schema changes / zero migrations.**
- **Risk (Low):** Duplicate `name="Lines[i].ReferenceEntityId"` attributes in DOM causing wrong value to bind on POST if multiple hidden `<select>`s remain enabled. **Mitigation:** Keep inactive pickers `disabled` (without `name` or with `disabled`, using a single hidden/active `name="Lines[i].ReferenceEntityId"` synced by JS) AND add an MVC controller/integration test posting a mixed GL + Customer + Supplier + Inventory opening balance form.
- **Risk (Low):** `AccountingController` constructor signature change (`+ ISalesUseCases`, `+ IPurchasingUseCases`, `+ IInventoryUseCases`) breaking existing unit tests that instantiate `AccountingController` directly. **Mitigation:** Search all references to `new AccountingController(` during implementation and update test wiring cleanly.
