# Dedicated Subledger Reconciliation Screen — Specification

**Feature ID:** MVP-03  
**Folder:** `docs/specs/MVP-03-subledger-reconciliation-ui/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 2 of 5 (`MVP-01` → **`MVP-03`** → `MVP-04` → `MVP-02` → `MVP-05`)  
**Scope:** Single-shop retail MVP (`en-US` LTR / `ar-EG` RTL). UI-only screen exposing `GetSubledgerReconciliationAsync(DateOnly asOfDate)` at `/Accounting/Reconciliation`, defaulting to the current business date, allowing date selection, and transparently disclosing known historical (`G-04`) limitations.  
**References:** `docs/specs/ACC-001-accounting/` (§9), `docs/specs/INT-001/` (`G-04`, `M-02`, `M-03`), `docs/specs/INT-001/activation-runbook.md`

---

## 1. Objective

Give the shop operator / accountant a dedicated, discoverable **Subledger Reconciliation** screen (`/Accounting/Reconciliation`) that compares General Ledger (GL) control accounts against operational subledgers as of today (default) or a user-selected date — **without modifying any accounting calculation**.

Currently, subledger reconciliation is buried inside `Accounting/OpeningBalances.cshtml` (lines 57–106) and hardcoded in `AccountingController.PopulateOpeningBalancesViewModelAsync` (`AccountingController.cs:1136`):

```csharp
var asOfDate = model.Settings?.CutoverDate ?? DateOnly.FromDateTime(DateTime.Today);
```

That means once `CutoverDate` is set (e.g., `2026-01-01`), the UI **always** reconciles against the cutover date instead of today, hiding live operational vs. GL variances unless a developer calls the backend directly.

---

## 2. Current Implementation Findings

- `IAccountingUseCases.GetSubledgerReconciliationAsync(DateOnly asOfDate, CancellationToken)` already exists and is verified by `INT-001` (`INT-S01`–`INT-S12`, zero unexplained variance across all five control accounts at current date with all three integration flags active).
- Verified control accounts returned by `GetSubledgerReconciliationAsync`:
  1. `1120` — `ACCOUNTS_RECEIVABLE` (Customer AR, incl. verified `ExchangeOffsetApplied` per `C-02`).
  2. `2120` — `CUSTOMER_CREDIT_LIABILITY` (Customer credit ledger).
  3. `2110` — `ACCOUNTS_PAYABLE` (Supplier AP, aligned with `INT-BUG-01`).
  4. `1140` — `SUPPLIER_CREDIT_RECEIVABLE` (Supplier credit ledger).
  5. `1130` — `INVENTORY` (live `SUM(StockBalances.RemainingValue)`).
- Known **non-blocking historical limitations** verified during `INT-001` (must be communicated clearly in the UI; **do NOT rewrite calculations in MVP-03**):
  - **`G-04` (Historical `asOfDate` accuracy):**
    - `Inventory` (`1130`) subledger always reflects **live** `SUM(StockBalances.RemainingValue)` and is not reconstructed historically as of a past `asOfDate`.
    - Customer/supplier credit entries filter on `OccurredAtUtc` rather than a dedicated business effective date, which can cause UTC date-boundary mismatches for late-night Cairo (`UTC+2`/`UTC+3`) entries.
    - Voided-payment reversals recorded on cancellation date (`ACC-OQ-04`) can create temporary historical variance when querying dates strictly between the original payment date and the void date.
  - **`M-02` / `M-03` (Cutover / pre-cutover rows):** Reconciliation evaluates full operational history (`UQ-03`) rather than scoping strictly from `CutoverDate` onward.
- `_AccountingTabs.cshtml` (lines 1–42) has no `Reconciliation` tab.
- `SidebarNavigation.cs` (lines 385–447) has no `Reconciliation` item under `Accounting`.
- `_AppSidebar.cshtml` (lines 270–279) defines Accounting SVG icons; a new icon case `"accounting-reconciliation"` will be added.

---

## 3. Functional Requirements

### FR-01: Dedicated Route & Default Date
- Add `GET /Accounting/Reconciliation?asOfDate=YYYY-MM-DD` on `AccountingController` (`[Authorize(Policy = "AdminOnly")]`).
- When `asOfDate` is omitted: default to the **current business date** (`DateOnly.FromDateTime(DateTime.Today)` — consistent with existing `AccountingController.cs:1136` and `PurchasingViewModels.cs:88`).
- Allow the user to pick any date via `<input type="date" />` (`dir="ltr"`), plus quick shortcut buttons: **Today** and **Cutover Date** (shown only when `Settings?.CutoverDate` is set).
- **Do NOT** change `GetSubledgerReconciliationAsync` or any underlying SQL/calculation logic.

### FR-02: Reconciliation Display
1. **Header & Summary Status Strip:**
   - Displays selected `AsOfDate`, integration status pills (`Sales`, `Purchasing`, `Inventory`: Active/Inactive — read-only, **never** editable per `G-01 Option B`), `CutoverDate` (if configured), and overall badge:
     - `All Reconciled` (green) when all available items have `IsReconciled == true`.
     - `Variance Detected` (red) when any available item has `IsReconciled == false`.
     - `Pending / Unavailable` (secondary) when no subledger items are available.
2. **Historical Limitations Disclosure Banner (Always visible, emphasized when `asOfDate != today`):**
   - Clearly explains `G-04` (live Inventory valuation, UTC credit timestamps, voided-payment date behavior, full-history `UQ-03` behavior) in plain English and Arabic.
   - Explicitly states: *"This screen is verified for current-date operational reconciliation. Historical dates may show expected timing differences."*
   - When `asOfDate < today`, upgrades banner tone from `info` to `warning` so operators never mistake an expected historical timing difference for a GL defect.
3. **Reconciliation Table (5 Control Accounts):**
   - Columns: Account Code & Name (localized EN/AR), GL Balance (`EGP`), Subledger Balance (`EGP` or `—` when `!SubledgerAvailable`), Variance (`EGP`), Status badge (`Reconciled` / `Variance` / `Pending`), and **Action** (`View Account Ledger` drill-down linking to `Accounting/AccountLedger` filtered to that `AccountId` and `ToDate = asOfDate`, if `AccountId` is returned on the DTO — verify during T01!).
   - Footer note flagging any row whose variance is non-zero while its module's integration flag is `Inactive` (expected when integration is OFF).
4. **Relationship to `OpeningBalances.cshtml`:**
   - Keep the compact cutover reconciliation card on `OpeningBalances.cshtml` for cutover-time visibility, OR add a prominent header link *"Open Full Reconciliation →"* pointing to `/Accounting/Reconciliation` (recommended: keep compact card + add explicit link pointing to `/Accounting/Reconciliation`, plus label the card header clearly as *"Cutover-Date Reconciliation"* so users understand why it differs from today's date).

### FR-03: Non-Goals / Out of Scope
- Do **not** alter `AccountingStore.GetSubledgerReconciliationAsync`, posting builders, or reconciliation formulas (`G-04` redesign remains deferred).
- Do **not** add Admin UI controls to toggle integration flags (`G-01 Option B` remains unchanged).
- Do **not** add export-to-Excel/PDF in MVP-03.

---

## 4. Authorization, Validation & Localization

- **Authorization:** `[Authorize(Policy = "AdminOnly")]` on `AccountingController` (inherited). Read-only GET endpoint only (zero state mutation).
- **Validation:**
  - Invalid/unparseable `asOfDate` query string → fall back cleanly to today with non-blocking validation message or standard MVC model error.
  - Future `asOfDate` (after today) → allowed (shows warning banner noting future date may omit unposted entries and still compares live Inventory).
  - Reuse existing `AddAccountingErrors(...)` when `GetSubledgerReconciliationAsync` or `GetSettingsAsync` fails.
- **Localization (`en-US` / `ar-EG`):**
  - Add 1:1 keys to `SharedResource.resx` and `SharedResource.ar-EG.resx`:
    - `Accounting_ReconciliationTitle`, `Accounting_ReconciliationSubtitle`
    - `Accounting_AsOfDate`, `Accounting_TodayShortcut`, `Accounting_CutoverDateShortcut`
    - `Accounting_ReconciliationStatus_Reconciled`, `Accounting_ReconciliationStatus_Variance`, `Accounting_ReconciliationStatus_Pending`
    - `Accounting_Reconciliation_AllReconciled`, `Accounting_Reconciliation_VarianceDetected`
    - `Accounting_Reconciliation_G04NoticeTitle`, `Accounting_Reconciliation_G04NoticeBody`
    - `Accounting_Reconciliation_HistoricalWarning`
    - `Accounting_Reconciliation_IntegrationInactiveNote`
    - `Accounting_Reconciliation_OpenFullScreen`, `Accounting_CutoverReconciliationTitle`
    - `Accounting_ViewAccountLedger`
  - **RTL/LTR:** Numeric values, account codes, and dates wrapped in `dir="ltr"`; badges and layout use logical spacing.

---

## 5. Edge Cases & Failure Handling

| Case | Expected Behavior |
|------|-------------------|
| `AccountingSettings` not yet configured / `CutoverDate == null` | Screen still works, defaults `asOfDate` to today, hides `Cutover Date` shortcut, displays integration flags safely as unconfigured/inactive. |
| One or more integration flags are `false` | Clear info notice explains variance on inactive modules is expected until accounting activation. |
| `SubledgerAvailable == false` for a row | Shows `-` for subledger balance and `Pending` badge (never treated as variance `0.00` or red error). |
| `asOfDate < today` | Displays stronger `warning` banner covering `G-04` limitations (live Inventory, UTC timestamps, voided payment dates). |
| `asOfDate > today` | Displays info note explaining Inventory remains live and future operational dates may have unposted transactions. |
| Backend returns error | Renders localized `_AccountingAlerts` / validation summary without crashing or faking `0.00` variance. |
| `AccountId` unavailable on reconciliation item DTO | Hide or fall back safely to `AccountLedger` link without passing empty `Guid` (verify DTO shape in T01). |

---

## 6. Dependencies & Risks

- **Dependencies:** None. Can be implemented independently of MVP-01, MVP-02, MVP-04, MVP-05.
- **Zero schema changes, zero calculation changes.**
- **Risk (Low):** Operators misinterpreting live-Inventory variance on historical dates as a bug. Mitigated by prominent, always-visible `G-04` banner that escalates to warning tone for past dates.
- **Risk (Low):** Misalignment between `DateTime.Today` (server local) and `UTC` around midnight. Documented explicitly in banner and task T01 check.
