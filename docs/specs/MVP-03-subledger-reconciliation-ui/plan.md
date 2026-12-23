# Dedicated Subledger Reconciliation Screen — Implementation Plan

**Feature ID:** MVP-03  
**Folder:** `docs/specs/MVP-03-subledger-reconciliation-ui/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 2 of 5 (`MVP-01` → **`MVP-03`** → `MVP-04` → `MVP-02` → `MVP-05`)

---

## 1. Files Expected to Change

### New Files
1. `src/ClothingStoreERP.Web/Views/Accounting/Reconciliation.cshtml`
   - Dedicated view with `_AccountingTabs` (`AccountingActiveTab = "Reconciliation"`), `_AccountingAlerts`, date filter form (`asOfDate` + `Today` / `Cutover Date` shortcuts), read-only integration flag pills, `G-04` disclosure banner (`info` on today, `warning` on past/future dates), 5-row control account reconciliation table, and `AccountLedger` drill-down links.
2. `tests/ClothingStoreERP.UnitTests/Web/AccountingReconciliationControllerTests.cs`
   - Unit tests verifying default `asOfDate = today`, custom `asOfDate` forwarding, historical-date warning flag, integration-inactive notice flag, error propagation, and `[Authorize(Policy = "AdminOnly")]`.

### Modified Files
3. `src/ClothingStoreERP.Web/Models/AccountingViewModels.cs`
   - Add `SubledgerReconciliationViewModel` (`AsOfDate`, `Today`, `Settings`, `Reconciliation`, `IsHistoricalDate`, `IsFutureDate`, `HasAnyVariance`, `HasAnyUnavailableSubledger`, `AccountLookupByCode` if needed for drill-down links).
4. `src/ClothingStoreERP.Web/Controllers/AccountingController.cs`
   - Add `GET Reconciliation(DateOnly? asOfDate, CancellationToken cancellationToken)`.
   - Reuses `_accounting.GetSettingsAsync`, `_accounting.GetSubledgerReconciliationAsync`, and optionally `_accounting.GetAccountsAsync` ONLY if reconciliation item DTO lacks `AccountId` (avoid modifying `AccountingContracts.cs` unless strictly needed).
5. `src/ClothingStoreERP.Web/Views/Accounting/_AccountingTabs.cshtml`
   - Add `Reconciliation` tab under *Financial Reports* (or *Daily Operations* — recommend right after `TrialBalance` under *Daily Operations* for visibility).
6. `src/ClothingStoreERP.Web/Views/Accounting/OpeningBalances.cshtml`
   - Clarify card title as `Accounting_CutoverReconciliationTitle` and add link button to `Accounting/Reconciliation`.
7. `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs`
   - Add `AccountingReconciliationActions = ["Reconciliation"]` and sidebar item under `Accounting` (*Operations* or *Reports*), plus `GetIconName` mapping to `"accounting-reconciliation"`.
8. `src/ClothingStoreERP.Web/Views/Shared/_AppSidebar.cshtml`
   - Add inline SVG case `"accounting-reconciliation"` in `RenderIcon` (`lines 270–279`).
9. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`.

### Files Explicitly NOT Modified
- `src/ClothingStoreERP.Infrastructure/Accounting/AccountingStore.cs` (zero calculation changes).
- `src/ClothingStoreERP.Application/Accounting/AccountingContracts.cs` (reuse existing DTOs unchanged).

---

## 2. Implementation Sequence

1. Read `SubledgerReconciliationDto` / `SubledgerReconciliationItemDto` in `AccountingContracts.cs` to confirm exact properties (especially whether `AccountId` is present or mapped via `AccountCode` from `GetAccountsAsync`).
2. Add EN/AR localization keys and verify via `SharedResourceTests`.
3. Add `SubledgerReconciliationViewModel` and `AccountingController.Reconciliation`.
4. Add `Views/Accounting/Reconciliation.cshtml`.
5. Wire tab in `_AccountingTabs.cshtml`, sidebar item in `SidebarNavigation.cs`, icon in `_AppSidebar.cshtml`, and link in `OpeningBalances.cshtml`.
6. Write unit/rendering tests and run Release build + unit tests.

---

## 3. Verification Strategy

1. Confirm `AccountingStore.cs` diff is empty (zero calculation modifications).
2. Unit tests verify:
   - Omitting `asOfDate` calls `GetSubledgerReconciliationAsync` with today's date (NOT `CutoverDate`).
   - Passing `?asOfDate=2026-01-15` calls `GetSubledgerReconciliationAsync(2026-01-15)` and flags `IsHistoricalDate = true`.
   - Variance badge and overall status compute correctly for reconciled / variance / pending states.
   - Error from `GetSubledgerReconciliationAsync` surfaces in `ModelState` without faking `0.00`.
3. Localization tests verify 1:1 EN/AR parity via `SharedResourceTests`.
4. Verify sidebar search in both English and Arabic discovers `Reconciliation` / `المطابقة`.
5. Verify Release build passes with `0 Warning(s) / 0 Error(s)`.
