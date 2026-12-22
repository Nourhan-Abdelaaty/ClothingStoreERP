# Cross-Module Accounting Integration & Reconciliation — Tasks

**Feature ID:** INT-001  
**Folder:** `docs/specs/INT-001/`  
**Status:** **Completed & Verified on Isolated `ClothingStoreERP_INT001_Test`** *(Operational flags remain `false` pending separate explicit approval — see [activation-runbook.md](activation-runbook.md))*  
**Source of Truth:** [spec.md](spec.md) · [plan.md](plan.md) · [activation-runbook.md](activation-runbook.md)

---

## Phase 0 — Read-Only Analysis & SDD Documentation ✅ Completed

- [x] **0.1** Inspect actual source code and SDD documentation across Accounting, Purchasing, Sales, Inventory, Dashboard, posting builders, `AccountingPostingEngine`, `AccountingSeedProvisioner`, `ApplicationDbContext`, and existing tests.
- [x] **0.2** Verify posting ownership matrix, lock ordering across modules, idempotency defenses, integration flag callers, reconciliation queries, and edge cases.
- [x] **0.3** Author `docs/specs/INT-001/spec.md`, `plan.md`, and `tasks.md`.
- [x] **0.4** User review & approval received (**G-01 Option B**, **G-02**, **G-03**, **G-06**, **G-04/G-05 deferred**, **Pattern A** isolated DB `ClothingStoreERP_INT001_Test`, **`INT-BUG-01` Option 1**).

---

## Phase 1 — Approved Minimal Gap Fixes *(Zero Schema Migrations)* ✅ Completed

- [x] **1.1 (G-02)** Updated `PurchasingStore.ApprovePurchaseReturnAsync` to fail closed with `OriginalJournalEntryNotFound` when `IsPurchasingIntegrationActive == true` and parent `PurchaseInvoice` lacks its posted `InvoiceApproval` JE (or `DiscountAllocation` JE when `proratedDiscountAmount > 0m`).
- [x] **1.2 (G-03)** Updated `PurchasingPostingBuilder.BuildInvoiceRecognitionRequest` / `BuildReturnApprovalRequest` and `PurchasingStore` call sites to skip zero-subtotal JEs / zero-gross returns and omit `ACCOUNTS_PAYABLE` when `FinalTotal == 0m`, preserving Stage 2 `DiscountAllocation` (`5110 == 0.00`).
- [x] **1.3 (G-01 Option B)** Kept permanent flag activation under authorized operator runbook ([activation-runbook.md](activation-runbook.md)); zero Admin UI flag controls added.
- [x] **1.4 (G-06)** Updated English `Dashboard_Financial_GrossProfit` label to `"Adjusted Gross Profit"` (Arabic remains `"مجمل الربح المعدّل"`). Underlying calculation unchanged.
- [x] **1.5 (`INT-BUG-01` Option 1)** Added shared helpers (`GetCreditSettledForInvoiceAsync`, `GetReturnOverpaymentCreditsIssuedForInvoiceAsync`, `ComputeEffectiveReturnedPayableReduction`) across all 4 `CalculateBalance` call sites in `PurchasingStore.cs` (`GetInvoiceAsync`, `RecordSupplierPaymentAsync`, `ApprovePurchaseReturnAsync`, `SettleSupplierCreditAsync`).

---

## Phase 2 — Unit Tests & Build Verification *(Zero DB Access)* ✅ Completed

- [x] **2.1** Added G-03 and `INT-BUG-01` unit tests in `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingAccountingIntegrationTests.cs`.
- [x] **2.2** Verified `SharedResourceTests` 1:1 `en-US` / `ar-EG` parity.
- [x] **2.3** Release solution build succeeded with **`0` warnings / `0` errors**; non-baseline `ClothingStoreERP.UnitTests` suite passed **`562 / 562`**.

---

## Phase 3 — Isolated SQL Server Cross-Module Integration Suite ✅ Completed

- [x] **3.1** Provisioned fresh isolated `localhost / ClothingStoreERP_INT001_Test` (dropped & recreated cleanly before final rerun), applied all 11 existing migrations, provisioned strictly via explicit `/seed` HTTP POST workflow (`POST /seed`, `POST /seed/warehouse`, `POST /seed/accounting`), and verified idempotent `NoOp`. `ClothingStoreERP_ACC001_Test` was **never** touched.
- [x] **3.2** Created fail-closed `Int001TestSupport.cs` and `CrossModuleAccountingIntegrationSqlTests.cs` enabling all three flags simultaneously inside `try ... finally` and restoring all three to `false`.
- [x] **3.3 & 3.4** Executed **INT-S01** through **INT-S12** — **Passed (`1 / 1` end-to-end suite, `0` failures, `0.00` unexplained variance)**:
  - `INT-S01`: Opening balances & `DEC-09-01` cutover guard.
  - `INT-S02`: Purchase → Inventory → GL (discount, initial payment, MWAC, G-03a 100%-discount, G-03b rejected-only).
  - `INT-S03`: Sale → Inventory → GL (Credit, Walk-in, split payments, 100%-discount COGS).
  - `INT-S04`: Purchase Return → Inventory → GL (`ACC-OQ-09`, overpaid credit, refund, credit settlement + `GetInvoiceAsync` remaining `0.00`, G-02 fail-closed `OriginalJournalEntryNotFound`).
  - `INT-S05`: Sales Return → Inventory → GL (saved `ReversedCogsAmount` vs shifted MWAC, Walk-in cash-only).
  - `INT-S06`: Exchanges (cheaper Walk-in & upgrade Registered with `CustomerCredit`, `C-01`/`C-02`).
  - `INT-S07`: Customer & Supplier payment voids (`ACC-OQ-04`) + **`INT-BUG-01` verified** (`GetInvoiceAsync` remaining `400.00`, valid repayment succeeds, remaining `0.00`).
  - `INT-S08`: Inventory adjustments (`5220`/`5210`/`5200`, `DEC-09-02`) & Stocktake (2 JEs + Draft cancel zero-GL).
  - `INT-S09`: Duplicate posting (`DuplicatePosting`, sequence unchanged), double reversal (`AlreadyReversed`), immutability guard.
  - `INT-S10`: Rollback & failure handling (legacy uncosted stock + closed monthly period across Purchasing, Sales, Inventory).
  - `INT-S11`: Concurrent cross-module operations (Stocktake post-vs-cancel + concurrent Sale + concurrent Purchase; zero deadlocks).
  - `INT-S12`: Global GL integrity, `TrialBalance`, `IncomeStatement`, `BalanceSheet`, `CashFlowStatement`, `PurchaseDiscountReport` (`230.00`, `5110 == 0.00`), and Dashboard parity (`AllIntegrationsActive`, Cash & Bank, Adjusted Gross Profit, Operating Expenses, Net Income, Net Sales, AR/AP/Credits/Inventory).
- [x] **3.5** Verified final DB state on `ClothingStoreERP_INT001_Test`: `PurFlag=0`, `SalesFlag=0`, `InvFlag=0`, `PostedJEs=49`, `UnbalancedJEs=0`, `LastNumber=49`, `DuplicatePostings=0`, `NegativeStockOrValue=0`, `Accounts=29`, `Mappings=19`, `Periods2026=13`.

---

## Phase 4 — Final Reconciliation Report & Activation Readiness Gate ✅ Ready for Sign-Off

- [x] **4.1** Author [activation-runbook.md](activation-runbook.md) and update INT-001 SDD docs with verified evidence and deferred items (**G-04**, **G-05**).
- [ ] **4.2** Separate explicit user approval required before executing [activation-runbook.md](activation-runbook.md) on any operational/production database. *(Do NOT activate flags operationally without explicit approval.)*
