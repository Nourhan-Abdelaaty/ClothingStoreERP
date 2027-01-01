# Cross-Module Accounting Integration & Reconciliation — Specification

**Feature ID:** INT-001  
**Folder:** `docs/specs/INT-001/`  
**Status:** **Completed & Verified on Isolated `ClothingStoreERP_INT001_Test` (Operational Flags Remain `false` Pending Separate Explicit Approval)**  
**Scope:** Final cross-module accounting integration verification, gap closure, reconciliation verification, Dashboard parity check, and isolated SQL Server test suite across `Sales & POS`, `Purchasing`, `Inventory`, `Accounting`, and `Dashboard` in NourERP (`D:\Projects\ClothingStoreERP`).  
**Authority:** Approved decisions applied (**G-01 Option B**, **G-02**, **G-03**, **G-06**, **`INT-BUG-01` Option 1**, **Pattern A** isolated DB `ClothingStoreERP_INT001_Test`). **G-05** was subsequently closed in **MVP-02** (and extended with `VoidSupplierRefund` on `2027-01-01`). **G-04** remains explicitly deferred outside `INT-001`. Permanent activation of integration flags in any operational database is **NOT** authorized and requires a separate explicit approval using [activation-runbook.md](activation-runbook.md). *(Note: operational GL gating across Purchasing, Sales, and Inventory now checks `AccountingSettings.CutoverDate != null`.)*

---

## 1. Objective

Complete and verify the final cross-module accounting integration for NourERP **without rebuilding the existing General Ledger (GL)**. Specifically:

1. Confirm complete, balanced, idempotent GL posting coverage across **Sales & POS**, **Purchasing**, and **Inventory** through the centralized `IAccountingPostingEngine`.
2. Confirm clean, non-overlapping **transaction and posting ownership** with zero duplicate GL entries when all three integration flags (`IsSalesIntegrationActive`, `IsPurchasingIntegrationActive`, `IsInventoryIntegrationActive`) are enabled simultaneously.
3. Verify exact reconciliation between operational subledgers, GL control accounts, GL-only financial reports (`Trial Balance`, `Income Statement`, `Balance Sheet`, `Cash Flow Statement`, `Purchase Discount Report`), and the **Dashboard** (`DASH-001`).
4. Identify and propose minimal, surgical fixes for verified edge-case gaps without altering approved business rules.
5. Design a comprehensive, isolated SQL Server integration test suite (`ClothingStoreERP_ACC001_Test`) covering end-to-end cross-module workflows with all three flags enabled simultaneously.

---

## 2. Preserved Business & Architectural Rules (Inherited — Do Not Alter)

All rules below are already approved in `ACC-001` (`spec.md`, `financial-reports-spec.md`), `PUR-001`, `SALES-001`, `INV-001`, and `DASH-001`:

- **Single branch, POS in-store sales, default currency `EGP`, 2 decimal places (`MidpointRounding.AwayFromZero`).**
- **GL Authority:** Posted `JournalEntry` rows are the sole authoritative source for financial balances and financial reports. All automatic postings route exclusively through `IAccountingPostingEngine` inside the operational module's ambient SQL Server `IDbContextTransaction`.
- **No Hardcoded Account Codes:** Posting builders and financial reports resolve GL accounts dynamically via `AccountingMappingKeys` / `AccountMappings`.
- **Immutability & Reversals:** Posted `JournalEntry`, `StockMovement`, `CustomerCreditEntry`, `SupplierCreditEntry`, and `AccountingPeriodAuditLog` records are immutable (guarded in Domain and `ApplicationDbContext`). Corrections use linked reversals (`ACC-OQ-04`: voided payments reverse on the cancellation date in an open period).
- **Idempotency:** Filtered unique index `UX_JournalEntries_SourceIdempotency` on `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` where `SourceDocumentId IS NOT NULL AND IsReversal = 0`, plus pre-sequence application-level duplicate checks.
- **Purchasing Rules:**
  - `ACC-OQ-01` & `ACC-OQ-08`: Two-stage gross discount recognition (`InvoiceApproval`, `DiscountPostingRole.Recognition`) + immediate 100% allocation to Inventory (`DiscountAllocation`, `DiscountPostingRole.Allocation`). `5110` clearing balance remains `0.00`; historical discount reports sum `Recognition - Reversal`.
  - `ACC-OQ-03`: Purchase Invoice and Initial Payment post as separate JEs in the same atomic transaction.
  - `ACC-OQ-06`: Immutable `SupplierCreditEntry` and separate `SupplierRefund` document; return approval never assumes cash refund.
  - `ACC-OQ-07` & `ACC-OQ-09`: Purchase Returns value at **original net discounted invoice cost** via `PurchaseInvoiceLineId` (never pooled MWAC, zero PPV), posting linked **JE A** (`ReturnApproval`, `Reversal`) and **JE B** (`ReturnDiscountAllocationReversal`, `Allocation`).
- **Sales Rules:**
  - `SALES-001` (`UD-01`–`UD-08`, `EC-01`): Walk-in full payment; Walk-in returns/exchanges are cash refund only (no `CustomerCreditEntry`).
  - `C-01`: Exchange `SalesReturnRevenue` credits `1120` AR for `BalanceReductionAmount + ExchangeValueApplied`.
  - `C-02`: AR reconciliation subtracts bidirectionally verified `ExchangeOffsetApplied`.
  - `UQ-01`: `SalesReturn.CashRefundAmount` credits `1110` `CASH_ON_HAND` in V1.
  - `UQ-02`: Combined `SalesInvoice.DiscountAmount` posts to `4120` `SALES_DISCOUNTS`.
  - `UQ-03`: Full-history reconciliation preserved unless cutover-scoped redesign is explicitly approved.
  - `UQ-04`: Voiding a payment with a missing original posted JE strictly fails closed (`OriginalJournalEntryNotFound`).
  - Zero-amount lines omitted, zero-total JEs skipped; 100%-discounted sales invoices still post `InvoiceCogs` when `COGS > 0.00`.
- **Inventory Rules:**
  - `ACC-OQ-02` & `ACC-OQ-10`: Pooled MWAC (`StockBalance.RemainingValue`), `TotalValue` primary user input for `OpeningBalance`, `ManualAdjustment` Increase, and zero-stock `Stocktake` Surplus; `AdjustmentCategory` (`Shortage` → `5210`, `WriteOff` → `5200`).
  - `DEC-09-01` (Option A + Option 1): `AccountingStore.PostOpeningBalancesAsync` exclusively owns cutover GL opening balance posting (`ReferenceEntityId = WarehouseId`). `InventoryStore.ExecuteOpeningBalanceBatchAsync` permits pre-cutover operational-only batches (zero GL), rejects `entryDate == CutoverDate` (`OpeningBalanceOwnedByAccounting`), and unconditionally rejects `entryDate > CutoverDate` (`OpeningBalanceNotAllowedAfterCutover`).
  - `DEC-09-02` *(Superseded by Phase 2 V1 Zero-Cost Inventory Policy)*: Positive-quantity zero-cost inventory (`RemainingValue == 0.00` / `TotalValue == 0.00`) is valid for both newly received free supplier goods and existing/legacy unknown-cost inventory regardless of `IsInventoryIntegrationActive`. Negative values and zero-quantity/non-zero-value residuals remain rejected; zero-total JEs are skipped; `null` cost snapshots remain blocked; and the Dashboard displays a non-blocking zero-cost warning notice explaining potential COGS/gross-profit impact.
  - `DEC-09-03`: Transaction-scoped `Stocktake` session lock acquired before reading `Status` and before sorted `Inventory:Balance` locks.
- **No Unapproved Changes:** Integration flags remain `false` on any operational database until explicitly authorized. No schema migrations, Seed runs, or DB mutations are authorized by this document.

---

## 3. Verified Cross-Module Integration Inventory

### 3.1 Posting Ownership Matrix (Disjoint — Zero Cross-Module Duplicate Postings)

| Module / Flag | Operation | Store Method | Posting Builder / Keys | GL Entry (Debit / Credit) | Status |
|---|---|---|---|---|---|
| **Accounting** *(always active)* | Opening Balances (Cutover) | `AccountingStore.PostOpeningBalancesAsync` | Direct `JournalPostingRequest` (`OpeningBalance:{yyyyMMdd}`) | Dr Assets / Cr Liabilities / Cr `3900` Opening Balance Equity | Implemented |
| **Accounting** *(always active)* | Manual Journal Entry / Reversal | `AccountingStore` → `AccountingPostingEngine` | Manual `Draft → Posted` / `ReverseAsync` | User-specified balanced lines | Implemented |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Purchase Invoice Approval (Stage 1) | `PurchasingStore.ApprovePurchaseInvoiceAsync` | `PurchasingPostingBuilder.BuildInvoiceRecognitionRequest` (`InvoiceApproval`) | Dr `1130` Subtotal / Cr `2110` FinalTotal / Cr `5110` Discount | Implemented *(see **G-03** for 100% discount / zero total)* |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Purchase Invoice Approval (Stage 2) | `PurchasingStore.ApprovePurchaseInvoiceAsync` | `BuildImmediateDiscountAllocationRequest` (`DiscountAllocation`) | Dr `5110` Discount / Cr `1130` Discount | Implemented |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Initial Supplier Payment | `PurchasingStore.ApprovePurchaseInvoiceAsync` | `BuildSupplierPaymentRequest` (`PaymentPost`, doc `SupplierPayment`) | Dr `2110` / Cr Tender (`1110`/`1111`/`1112`) | Implemented |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Supplier Payment | `PurchasingStore.RecordSupplierPaymentAsync` | `BuildSupplierPaymentRequest` (`PaymentPost`) | Dr `2110` / Cr Tender (`1110`/`1111`/`1112`) | Implemented |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Void Supplier Payment | `PurchasingStore.VoidSupplierPaymentAsync` | `IAccountingPostingEngine.ReverseAsync` | Reversal on cancellation date (`ACC-OQ-04`); fails closed if original JE missing | Implemented |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Purchase Return Approval (JE A) | `PurchasingStore.ApprovePurchaseReturnAsync` | `BuildReturnApprovalRequest` (`ReturnApproval`) | Dr `2110` + Dr `1140` + Dr `5110` / Cr `1130` Gross | Implemented *(see **G-02** for missing original JE)* |
| **Purchasing** (`IsPurchasingIntegrationActive`) | Purchase Return Approval (JE B) | `PurchasingStore.ApprovePurchaseReturnAsync` | `BuildReturnDiscountAllocationReversalRequest` (`ReturnDiscountAllocationReversal`) | Dr `1130` / Cr `5110` ProratedDiscount | Implemented *(see **G-02**)* |
| **Purchasing** (`CutoverDate != null`) | Supplier Credit Settlement | `PurchasingStore.SettleSupplierCreditAsync` | `BuildSupplierCreditSettlementRequest` (`CreditSettlement`) | Dr `2110` / Cr `1140` | Implemented *(Web UI shipped in **MVP-02**)* |
| **Purchasing** (`CutoverDate != null`) | Supplier Refund & Void | `PurchasingStore.RecordSupplierRefundAsync` / `VoidSupplierRefundAsync` | `BuildSupplierRefundRequest` (`SupplierRefund`) / `ReverseAsync` | Dr Tender / Cr `1140` (Void: reversal on cancellation date + `RefundVoidReversal`) | Implemented *(Web UI shipped in **MVP-02** + Void support `2027-01-01`)* |
| **Sales** (`IsSalesIntegrationActive`) | POS Sale / Invoice Draft Approval (Rev) | `SalesStore.CompletePosSaleAsync` / `ApproveInvoiceDraftAsync` | `SalesPostingBuilder.BuildInvoiceRevenueRequest` (`InvoiceRevenue`) | Dr `1120` FinalTotal + Dr `4120` Discount / Cr `4100` Subtotal | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | POS Sale / Invoice Draft Approval (COGS) | Same (`PostSalesInvoiceEntriesAsync`) | `BuildInvoiceCogsRequest` (`InvoiceCogs`) | Dr `5100` COGS / Cr `1130` Inventory | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | Initial / Subsequent Customer Payment | `CompletePosSaleAsync` / `ApproveInvoiceDraftAsync` / `RecordPaymentAsync` | `BuildSalesPaymentRequest` (`PaymentPost`) | Dr Tender(s) (`1110`/`1111`/`1112`/`2120`) / Cr `1120` | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | Void Customer Payment | `SalesStore.VoidPaymentAsync` | `IAccountingPostingEngine.ReverseAsync` | Reversal on cancellation date (`ACC-OQ-04`); restores `2120`; fails closed (`UQ-04`) | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | Sales Return (Revenue & Settlement) | `SalesStore.CreateAndApproveReturnAsync` | `BuildSalesReturnRevenueRequest` (`SalesReturnRevenue`) | Dr `4110` / Cr `1120` (AR reduction + Exchange offset) + Cr `1110` + Cr `2120` | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | Sales Return (COGS Reversal) | `SalesStore.CreateAndApproveReturnAsync` | `BuildSalesReturnCogsReversalRequest` (`SalesReturnCogsReversal`) | Dr `1130` / Cr `5100` (saved `ReversedCogsAmount`) | Implemented |
| **Sales** (`IsSalesIntegrationActive`) | Customer Exchange | `SalesStore.CreateAndApproveReturnAsync` | Return JEs + Replacement `InvoiceRevenue`/`InvoiceCogs`/optional `PaymentPost` | Atomic single transaction (`C-01`, `EC-01`) | Implemented |
| **Inventory** (`IsInventoryIntegrationActive`) | Opening Balance Batch | `InventoryStore.ExecuteOpeningBalanceBatchAsync` | `DEC-09-01` guard (no GL call) | Pre-cutover: operational only; cutover/post-cutover: rejected | Implemented |
| **Inventory** (`IsInventoryIntegrationActive`) | Manual Stock Adjustment | `InventoryStore.ExecuteManualAdjustmentAsync` | `InventoryPostingBuilder.BuildManualAdjustmentRequest` (`ManualAdjustment`) | Inc: Dr `1130` / Cr `5220`; Dec Shortage: Dr `5210` / Cr `1130`; Dec WriteOff: Dr `5200` / Cr `1130` | Implemented |
| **Inventory** (`IsInventoryIntegrationActive`) | Stocktake Approval | `InventoryStore.ExecuteStocktakePostingAsync` | `BuildStocktakeRequests` (`StocktakeSurplus`, `StocktakeShortage`) | 0, 1, or 2 immutable JEs; zero-variance skipped | Implemented |

*Note on Drafts & Cancellations:* `PurchaseInvoice` Draft/Cancel, `PurchaseReturn` Draft/Cancel, `SalesInvoice` Draft/Cancel, and `StocktakeSession` Draft/Cancel produce **zero GL entries**.

### 3.2 Verified Deadlock-Free Lock Hierarchy

All three modules follow a consistent partial order when acquiring SQL Server transaction-scoped `sp_getapplock` locks:

1. **Party / Document Lock:**
   - Purchasing: `ClothingStoreERP:Purchasing:Supplier:{id:N}` → `ClothingStoreERP:Purchasing:Invoice:{id:N}`
   - Sales: `ClothingStoreERP:Sales:Customer:{id:N}` → `ClothingStoreERP:Sales:Invoice:{id:N}`
   - Inventory: `ClothingStoreERP:Inventory:Stocktake:{id:N}`
2. **Inventory Balance Locks:** `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}` (deduplicated, sorted ascending by `Guid`).
3. **Accounting Sequence Lock:** `ClothingStoreERP:Accounting:Sequence:{fiscalYear}` (acquired **last** inside `AccountingPostingEngine`).

No lock-order inversion exists across the three modules.

---

## 4. Identified Gaps, Risks & Decisions Required

| ID | Severity | Area | Verified Finding | Required Decision / Action |
|---|---|---|---|---|
| **G-01** | **High** | Integration Flags | `AccountingSettings.SetPurchasingIntegrationActive`, `SetSalesIntegrationActive`, and `SetInventoryIntegrationActive` have **zero callers** in `src/` or `tests/`. | **Resolved — Option B Approved:** Keep permanent activation strictly under authorized operator runbook ([activation-runbook.md](activation-runbook.md)); no Admin UI toggle added. |
| **G-02** | **High** | Purchasing Returns | `PurchasingStore.ApprovePurchaseReturnAsync` previously allowed posting JE A/B even when parent `PurchaseInvoice` lacked posted `InvoiceApproval`/`DiscountAllocation` JEs. | **Resolved & Verified:** Fails closed with `OriginalJournalEntryNotFound` when `IsPurchasingIntegrationActive == true` and required parent JEs are missing. |
| **G-03** | **High** | Purchasing 100%-Discount / Zero-Total Invoices | `PurchasingPostingBuilder.BuildInvoiceRecognitionRequest` previously emitted `0.00` lines causing `LineMustBeSingleSided`. | **Resolved & Verified:** Returns `null` for `Subtotal <= 0m` (and zero-gross returns); omits `ACCOUNTS_PAYABLE` when `FinalTotal == 0m`, keeping Stage 2 `DiscountAllocation` and `5110 == 0.00`. |
| **INT-BUG-01** | **High** | Purchasing Per-Invoice Balance After Void + Overpayment Credit | Caught during **INT-S07**: `PurchasingStore` passed total returned (including `ReturnOverpaymentCredit`) into `PurchaseInvoice.CalculateBalance(...)` and omitted `totalCreditSettled` in `GetInvoiceAsync`, reporting `0.00` remaining instead of `400.00` after voiding an earlier payment. | **Resolved & Verified (Option 1):** Added shared helpers (`GetCreditSettledForInvoiceAsync`, `GetReturnOverpaymentCreditsIssuedForInvoiceAsync`, `ComputeEffectiveReturnedPayableReduction`) across all 4 `CalculateBalance` sites in `PurchasingStore.cs`. Matches GL `2110`, Reconciliation, and Dashboard exactly. |
| **G-04** | **Medium** | Reconciliation `asOfDate` Semantics | `CustomerCreditEntries`/`SupplierCreditEntries` filter by `OccurredAtUtc`, live `StockBalances` lack `asOfDate` filtering, plus **M-02** and **M-03**. | **Deferred** outside `INT-001`. |
| **G-05** | **Medium** | Purchasing Credit / Refund Web UI | `SettleSupplierCreditAsync` and `RecordSupplierRefundAsync` previously lacked MVC actions/views. | **Resolved & Verified (`MVP-02`, updated `2027-01-01`):** Shipped `SupplierDetails`, `SupplierCreditLedger`, `SupplierRefunds`, `SupplierStatement`, `SettleSupplierCredit`, `RecordSupplierRefund`, and `VoidSupplierRefund` (with GL & credit reversal), gated by `IScreenPermissionService`. |
| **G-06** | **Low** | Dashboard `GrossProfit` Label Parity | `DashboardStore.LoadFinancialSnapshotAsync` maps `IncomeStatement.AdjustedGrossProfit` to `DashboardFinancialSnapshot.GrossProfit`. | **Resolved:** Kept calculation unchanged; updated English label to `"Adjusted Gross Profit"` (Arabic remains `"مجمل الربح المعدّل"`). |
| **G-07** | **Low** | Legacy Uncosted Stock Rows | Existing baseline (`ClothingStoreERP_ACC001_Test`, untouched) retains `12` pre-Phase-7 uncosted `StockBalance` rows. | Documented in [activation-runbook.md](activation-runbook.md) §1.7. |
| **G-08** | **Test Gap** | Simultaneous Three-Flag SQL Tests | Prior suites tested at most one module flag at a time. | **Resolved & Verified:** `CrossModuleAccountingIntegrationSqlTests` (**INT-S01**–**INT-S12**) passed on isolated `ClothingStoreERP_INT001_Test` with all 3 flags ON simultaneously (then restored to `false`). |

---

## 5. Reconciliation & Dashboard Verification Requirements

### 5.1 Control Account & Report Reconciliation (`0.00` Expected Variance)

After every cross-module test scenario on the isolated test database (with `asOfDate >= latest transaction/void date`), verify exact `0.00` incremental/total variance across:

1. `1120` Accounts Receivable vs. Sales subledger (including verified `ExchangeOffsetApplied` per `C-02`).
2. `2120` Customer Credit Liability vs. `CustomerCreditEntries` (`Credits - Debits`).
3. `2110` Accounts Payable vs. Purchasing subledger (`Invoices - Active Payments - Credit Settlements - Returns + Return Overpayment Credits`).
4. `1140` Supplier Credits / Advances vs. `SupplierCreditEntries` (`Credits - Debits`).
5. `1130` Merchandise Inventory vs. `SUM(StockBalances.RemainingValue)`.
6. `5110` Purchase Discounts Received ending balance = `0.00` (and `GetPurchaseDiscountReportAsync` = `Recognition - Reversal` strictly).
7. Cash & Bank accounts (`1110`, `1111`, `1112` + descendants): GL balance == `BalanceSheet` Cash == `CashFlowStatement.ClosingCash` == `Dashboard.FinancialSnapshot.CashAndBankBalance`.
8. Sales Revenue (`4100`), Sales Returns (`4110`), Sales Discounts (`4120`), and COGS (`5100`): `IncomeStatement.NetSales == Dashboard.SalesSummary.NetSales` (when all approved Sales documents in range are posted and no manual overrides exist).
9. `TrialBalance` (`TotalOpenDr == TotalOpenCr`, `TotalPerDr == TotalPerCr`, `TotalCloseDr == TotalCloseCr`), `BalanceSheet.IsBalanced == true`, `CashFlowStatement.IsReconciled == true`.
10. Every posted `JournalEntry` satisfies `TotalDebit == TotalCredit > 0`, unique contiguous `JE-YYYY-NNNNNN` numbers per year, and zero duplicate `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` rows.

### 5.2 Dashboard Verification

When all three flags are active and cross-module entries are posted:

- `DashboardFinancialSnapshot.AllModulesActive == true` and `HasPostedJournalEntries == true`.
- `DashboardFinancialSnapshot.CashAndBankBalance` matches cumulative GL cash/bank balance (`BalanceSheet` & `CashFlowStatement.ClosingCash`) for `toDate`.
- `DashboardFinancialSnapshot.GrossProfit` matches `IncomeStatement.AdjustedGrossProfit` (or `GrossProfit` if updated per **G-06**).
- `DashboardFinancialSnapshot.OperatingExpenses` matches `IncomeStatement.TotalOperatingExpenses`.
- `DashboardFinancialSnapshot.NetIncome` matches `IncomeStatement.NetIncome`.
- Operational KPIs (`NetSales`, `NetPurchases`, `AR`, `AP`, `CustomerCreditLiability`, `SupplierCreditAdvances`, `InventoryCarryingValue`) match both `GetSubledgerReconciliationAsync` and GL balances (modulo any explicitly documented historical `asOfDate` limitations).

---

## 6. Acceptance Criteria

1. All approved gap decisions (**G-01**–**G-06**) are resolved and any approved minimal code fixes are implemented with unit tests.
2. Zero unapproved changes to `ACC-001`, `PUR-001`, `SALES-001`, `INV-001`, or `DASH-001` business rules; zero schema migrations unless explicitly approved.
3. All cross-module SQL Server integration tests in `INT-001` pass on the isolated test database (`ClothingStoreERP_ACC001_Test`) with **all three integration flags enabled simultaneously** during each test, and deterministically cleaned up with all three flags restored to `false` afterward.
4. Every scenario verifies both **operational balances** and **GL balances** (`0.00` variance), balanced JEs, unique sequential `JE-YYYY-NNNNNN` numbers, and zero duplicate postings.
5. Dashboard `FinancialSnapshot` and operational cards reconcile exactly with `TrialBalance`, `IncomeStatement`, `BalanceSheet`, `CashFlowStatement`, `PurchaseDiscountReport`, and `GetSubledgerReconciliationAsync`.
6. Release build succeeds with `0` warnings / `0` errors; non-baseline unit tests pass with zero regressions.
7. Production/operational databases are never touched; no integration flags are permanently enabled without explicit final user approval.
