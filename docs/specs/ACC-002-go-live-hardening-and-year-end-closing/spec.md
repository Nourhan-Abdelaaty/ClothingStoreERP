# Accounting Go-Live Hardening & Automated Fiscal Year-End Closing — Specification

**Feature ID:** ACC-002  
**Folder:** `docs/specs/ACC-002-go-live-hardening-and-year-end-closing/`  
**Status:** Implemented & Verified (Unit Tests Passing: `786/786`, `0 Warning(s) / 0 Error(s)`; SQL Server integration test run pending on target host)  
**Scope:** Pre-launch audit remediation across Accounting, Inventory, Purchasing, Sales, Expenses, Reports, Dashboard, and Catalog, plus automated fiscal year-end closing to `3200 Retained Earnings` (`JournalEntryType.Closing`). **Zero EF Core database migrations required.**  
**References:** `docs/specs/ACC-001-accounting/`, `docs/specs/MVP-03-subledger-reconciliation-ui/`, `docs/specs/MVP-04-opening-balance-selectors/`

---

## 1. Objective

Remediate all Critical, High, and core Medium correctness issues identified during the full read-only static audit and mathematical dry-run trace, and add automated fiscal year-end closing so the ERP is ready for live handover to its first retail client.

---

## 2. Requirements & Approved Decisions

### 2.1 Manual Reversal Protection (`CRITICAL`)
- Direct manual reversal via `AccountingUseCases.ReverseJournalEntryAsync` and the `JournalEntryDetails` UI must be **restricted to `JournalEntryType.Manual` posted entries only**.
- Programmatic reversals triggered by source modules (`SalesStore.VoidPaymentAsync`, `PurchasingStore.VoidSupplierPaymentAsync`, `ExpenseStore.VoidAsync`) must continue working via `JournalReversalRequest.AllowSystemEntryReversal` (default `true`).
- Reversal date must be `>= original.EntryDate` (`ReversalDateBeforeOriginalEntryDate`).
- `JournalEntryDetailsViewModel.CanReverse` hides the reversal form for non-manual entries.

### 2.2 Deterministic Discount Proration (`HIGH`)
- Replace order-dependent last-line residual subtraction in both Purchase Invoice costing (`InventoryCosting.ProratePurchaseInvoiceNetCosts`) and Sales Return valuation (`SalesInvoice.GetEffectiveNetLineTotal`) with a single shared deterministic **largest-remainder (Hamilton) allocation** in integer piasters (`MoneyValidation.AllocateProportionalDiscount`).
- Tie-breaking uses descending `LineId` to preserve existing repo convention while guaranteeing:
  - `0 <= share <= lineAmount` for every line.
  - `0 <= netAmount <= lineAmount` for every line (never negative, never exceeds purchase price).
  - Exact sum reconciliation (`Sum(netAmount) == FinalTotal`) regardless of EF Core load order or `0.01`-priced lines.

### 2.3 Opening Balance Integrity & Subledger Integration (`HIGH`)
- Enforce `input.CutoverDate == settings.CutoverDate` in `AccountingStore.PostOpeningBalancesAsync` (`OpeningBalanceCutoverDateMismatch`) and serialize concurrent postings per cutover date via SQL Server `sp_getapplock`.
- Use a deterministic SHA-256 `SourceDocumentId` derived from cutover date and sorted subledger entity keys so duplicate submissions hit `AccountingPostingEngine` idempotency.
- Split `OpeningBalanceSubledgerType` into:
  - `Customer = 2` (`ACCOUNTS_RECEIVABLE`)
  - `CustomerCredit = 5` (`CUSTOMER_CREDIT_LIABILITY`)
  - `Supplier = 3` (`ACCOUNTS_PAYABLE`)
  - `SupplierCredit = 6` (`SUPPLIER_CREDIT_RECEIVABLE`)
  so the same customer or supplier can hold both an AR/AP opening balance and a credit opening balance on the cutover date.
- Add `OpeningBalance` entry types to `CustomerCreditEntryType` (`= 5`) and `SupplierCreditEntryType` (`= 4`) with `CreateOpeningBalance(...)` factories; `PostOpeningBalancesAsync` persists these rows dated at cutover midnight UTC so opening credits are immediately usable and reconciled.
- Include posted, unreversed `AR` and `AP` opening balance journal lines in `GetSubledgerReconciliationAsync`, `ReportsStore.GetPartyBalancesAsync`, and `DashboardStore.LoadBalancesAsync`.

### 2.4 Subledger Reconciliation Date-Basis Alignment (`HIGH`)
- Preserve approved rule `ACC-OQ-04` (void reversal JEs remain dated on the cancellation date in an open period).
- In `AccountingStore.GetSubledgerReconciliationAsync`:
  - Treat `SalesPayment` / `SupplierPayment` rows as active as of `asOfDate` if `PaymentDate <= asOfDate` and (`Status == Active` or effective reversal date `> asOfDate`).
  - Evaluate `CustomerCreditEntries` and `SupplierCreditEntries` using their business/GL effective dates (`SalesReturn.ReturnDate`, `SalesPayment.PaymentDate`, payment void reversal `EntryDate`, `PurchaseReturn.ReturnDate`, `SupplierRefund.RefundDate`, settlement JE `EntryDate`, or cutover date for opening balances).
  - Evaluate historical `StockMovements` using their source document date or `OpeningBalanceBatch` JE `EntryDate` (fixing future-`CutoverDate` drift).

### 2.5 Sales Report `TopProducts` & Cross-Month Expense Void Alignment (`HIGH`)
- `ReportsStore.GetSalesReportAsync` (`TopProducts`) must apply prorated invoice-level discounts (using `MoneyValidation.AllocateProportionalDiscount`), subtract approved `SalesReturnLines` (`BaseQuantity` and `ReturnAmount`), and subtract `ReversedCogsAmount` so row totals reconcile with summary KPIs.
- `ExpenseStore.SearchAsync` (when no explicit `Status` filter is applied and date bounds are supplied) and `DashboardStore.LoadExpensesSummaryAsync` compute net period expenses as:
  `Sum(Expense.Amount where ExpenseDate in range) - Sum(Expense.Amount where Status == Voided and reversal EntryDate in range)`
  so cross-month voids match the GL Income Statement while preserving `ACC-OQ-04`.

### 2.6 Medium & Go-Live Hardening
- Require configured `AccountingSettings.CutoverDate` before posting Inventory Manual Adjustments and Stocktake Sessions (`CutoverDateNotConfigured`), matching Opening Balances.
- Keep hidden `ProductId` synced with selected SKU in `/Inventory/Adjust` (`Adjust.cshtml` + `inventory.js`).
- Automatically cancel the newly created Draft transfer if `CreateStockTransferAsync(..., PostImmediately: true)` fails during posting.
- Reject converted base quantities that round from positive to `0.000` in `QuantityValidation.ComputeBaseQuantity`, and catch `ArgumentOutOfRangeException` in `InventoryController.CreateOpeningBalance`.
- Replace raw localization key strings in `InventoryViewModels` validation results with localized `SharedResource` properties.
- Enforce `UnitOfMeasure.AllowFractions` on Purchase Returns (create/update) and Sales Returns.
- Block issuing `CustomerCreditAmount` on a Sales Return while unpaid invoice balance remains unreduced (`CustomerCreditWhileUnpaidBalanceRemains`).
- Validate `NormalBalance` in `AccountingStore.RemapAccountAsync` (`AccountNormalBalanceMismatch`).
- Enforce `PurchaseInvoice.SupplierId == model.SupplierId` in `PurchasingController.CreatePayment`, paginate all eligible invoices/payments in `PurchasingController` and `SalesController`, add missing `ModelState.IsValid` checks (`AccountingController.PostOpeningBalances`, `SalesController.UpdateCreditLimit`, `CompletePos`, `CreateInvoice`, `EditInvoice`), repopulate `VariantUnitsByVariantId` on `EditInvoice` validation errors, and strip unused/blank `ReplacementPayments` `ModelState` entries on `SalesController.CreateReturn`.
- Save new/updated `ProductVariantUnit` **before** clearing old default flags in `CatalogUseCases` so failed saves never leave a variant without defaults.
- Align Dashboard `AverageOrderValue` with Reports (pre-returns, never negative) and exclude `CustomerCredit` redemptions from Reports `TotalCollections`.
- Add missing EN/AR localization keys across Accounting, Inventory, Purchasing, and Sales.

### 2.7 Automated Fiscal Year-End Closing (`JournalEntryType.Closing`)
- Add `JournalEntryType.Closing = 5` (no DB migration required; stored as `int`).
- When closing an **annual** period (`ClosePeriodAsync` with `period.IsAnnual == true`):
  - All 12 monthly periods must already be closed (existing rule).
  - Skip if an unreversed `Closing` JE already exists for that fiscal year, or if all Revenue/Expense balances in the year are `0.00`.
  - Compute net balances across all posted entries in `[Jan 1, Dec 31]` excluding `OpeningBalance`, `Closing`, and `FiscalYearClosing` reversals.
  - Post a balanced `Closing` JE dated `Dec 31` (attached to December's monthly period when present, otherwise annual period) that zeroes every non-zero Revenue/Expense (including contra accounts) and transfers net income (`Cr`) or net loss (`Dr`) to `RETAINED_EARNINGS (3200)`. Omit `RETAINED_EARNINGS` line on break-even (`0.00`).
  - Manual reversal of `Closing` JEs is blocked automatically (`OnlyManualEntryCanBeReversed`).
- When reopening a closed **annual** period (`ReopenPeriodAsync` with `period.IsAnnual == true`):
  - Automatically reverse any unreversed `Closing` JE for that fiscal year (using `ReverseClosingEntryCoreAsync`) so subsequent adjustments and re-closing work cleanly without unique-index collisions.
- Report behavior:
  - **Income Statement** & **Cash Flow Statement**: exclude `EntryType == Closing` and `SourceDocumentType == "FiscalYearClosing"` (and its reversals) so prior-year P&L and cash flow are never zeroed out.
  - **Balance Sheet**: includes `Closing` JE in both `cumulativeTotals` (moving net income into `3200 Retained Earnings`) and `pnlTotalsByBucket` (zeroing `CurrentYearEarnings` / `PriorYearsEarnings` for the closed year) — zero double counting.
  - **Trial Balance**: Revenue and Expense accounts start the next fiscal year at `0.00`, with net income carried in `3200 Retained Earnings`.

---

## 3. Non-Goals / Out of Scope
- No database migrations or schema changes are required for `ACC-002`.
- No new void/cancel UI workflows for already-approved Sales/Purchase Returns, Supplier Refunds, or Customer Credit cash payouts.
- No change to `ACC-OQ-09` (Purchase Returns continue deducting exact original net cost with zero PPV).
- No change to `ACC-OQ-04` (void reversal JEs stay dated on the cancellation date in an open period).
- Local timezone conversion for reversal dates (UTC vs `Africa/Cairo`) remains a deployment configuration note (set server timezone / monitor midnight boundary).
