# Dedicated Subledger Reconciliation Screen — Tasks

**Feature ID:** MVP-03  
**Folder:** `docs/specs/MVP-03-subledger-reconciliation-ui/`  
**Status:** Closed — Verified (Unit, HTTP HTML, & Bilingual Browser QA; minor note: Arabic sidebar search matches `مطابقة`, not `المطابقة`)  
**Execution Order:** 2 of 5 (`MVP-01` → **`MVP-03`** → `MVP-04` → `MVP-02` → `MVP-05`)

---

## Ordered Implementation Tasks

### [x] MVP-03-T01 — Verify Reconciliation DTO & `DateOnly` Convention
- **Files (Read-Only):** `src/ClothingStoreERP.Application/Accounting/AccountingContracts.cs`, `src/ClothingStoreERP.Infrastructure/Accounting/AccountingStore.cs` (read-only check only)
- **Action:** Confirm exact fields of `SubledgerReconciliationDto` / item DTO (specifically `AccountId`, `AccountCode`, `IsReconciled`, `SubledgerAvailable`, `Variance`) and check `DateTime.Today` vs `TimeProvider` behavior.
- **Acceptance Criteria:**
  - Verified exact property names for ViewModel mapping and drill-down links to `AccountLedger`.
  - Confirmed zero changes required to `AccountingStore.cs`.

### [x] MVP-03-T02 — Add EN/AR Localization Keys
- **Files:** `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Action:** Add all keys from `spec.md` §4 (titles, shortcuts, badges, `G-04` notice, historical warning, inactive-integration notice, link labels).
- **Acceptance Criteria:**
  - Exact 1:1 EN/AR key parity (`SharedResourceTests` green).
  - Clear, accurate business Arabic explaining `G-04` timing limitations.

### [x] MVP-03-T03 — Add `SubledgerReconciliationViewModel` & Controller Action
- **Files:** `Models/AccountingViewModels.cs`, `Controllers/AccountingController.cs`
- **Action:** Add `SubledgerReconciliationViewModel` and `GET Reconciliation(DateOnly? asOfDate, CancellationToken)`.
- **Acceptance Criteria:**
  - Defaults `asOfDate` to today (never hardcoded to `CutoverDate`).
  - Sets `IsHistoricalDate` / `IsFutureDate` accurately.
  - Handles missing `AccountingSettings` and backend errors gracefully without faking reconciled state.
  - Read-only `[Authorize(Policy = "AdminOnly")]`.

### [x] MVP-03-T04 — Create `Reconciliation.cshtml` View
- **Files:** `Views/Accounting/Reconciliation.cshtml`
- **Action:** Render tabs, alerts, date picker with Today / Cutover shortcuts, read-only integration flag pills, `G-04` disclosure banner (`info` on today, `warning` on past/future), 5-row control account table, and `AccountLedger` drill-down links.
- **Acceptance Criteria:**
  - No integration flag toggle controls rendered (`G-01 Option B`).
  - `G-04` notice explicitly visible in both EN and AR.
  - `dir="ltr"` applied to codes, amounts, and dates; RTL layout clean in `ar-EG`.
  - `SubledgerAvailable == false` renders `Pending` badge, never `0.00` variance.

### [x] MVP-03-T05 — Wire Tabs, Sidebar, Icon & `OpeningBalances` Link
- **Files:** `Views/Accounting/_AccountingTabs.cshtml`, `Navigation/SidebarNavigation.cs`, `Views/Shared/_AppSidebar.cshtml`, `Views/Accounting/OpeningBalances.cshtml`
- **Action:** Add `Reconciliation` tab, sidebar nav item + icon, update `OpeningBalances.cshtml` reconciliation card heading to clarify cutover date, and add link to `/Accounting/Reconciliation`.
- **Acceptance Criteria:**
  - Active highlight works on `/Accounting/Reconciliation`.
  - Sidebar search finds the screen in both English and Arabic.

### [x] MVP-03-T06 — Write Unit & Rendering Tests & Verify Build
- **Files:** `tests/ClothingStoreERP.UnitTests/Web/AccountingReconciliationControllerTests.cs`
- **Action:** Test default today date, explicit historical date, future date, missing settings, inactive flags, backend error handling, and `AccountLedger` link resolution; run Release build and full unit test suite.
- **Acceptance Criteria:**
  - Zero edits to `AccountingStore.cs`.
  - Release build `0 Warning(s) / 0 Error(s)`.
  - All unit tests pass.
