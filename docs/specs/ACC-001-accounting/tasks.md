# Accounting Foundation Module — Implementation Tasks

**Feature ID:** ACC-001  
**Folder:** `docs/specs/ACC-001-accounting/`  
**Status:** **Phases 1–9 CLOSED** (all 3 integration flags `false`; Purchasing Supplier Credit/Refund Web UI deferred). **Informational items preserved:** global cross-module GL reconciliation with all 3 flags active remains pending; `12` legacy uncosted `StockBalance` rows remain untouched; `16` pre-existing `InitialSetupWebWorkflowTests` failures remain baseline exclusions. **Phase 10: Task `10.0` COMPLETE ([financial-reports-spec.md](financial-reports-spec.md) — `DEC-10-01`–`DEC-10-07`, `OPT-10-01`–`OPT-10-04` approved); implementation Tasks `10.1`–`10.5` NOT started.**  
**Source of Truth:** [spec.md](spec.md) · [plan.md](plan.md)  
**Follow-Up Amendments:** [ACC-002 Tasks (Go-Live Hardening & Year-End Closing)](../ACC-002-go-live-hardening-and-year-end-closing/tasks.md)

> **Execution Gate:** Do **not** begin any task below until `spec.md`, `plan.md`, and `tasks.md` are reviewed and explicitly approved. Work on one phase/task at a time once approved. No source code, migrations, Seed execution, or SQL commands are authorized during this documentation phase.

---

## Phase 1 — Accounting Domain Foundation ✅ Completed

**Goal:** Build the EF-independent Accounting domain model, enums, invariants, and immutability rules.

- **Pre-condition:** Explicit approval to start implementation (`ACC-OQ-05` approved: calendar year January 1 – December 31).
- **Tasks:**
  - [x] **1.1** Create `AccountingEnums.cs` (`AccountType`, `NormalBalance`, `AccountingPeriodStatus`, `PeriodAuditAction`, `JournalEntryType`, `JournalEntryStatus`, `OpeningBalanceSubledgerType`).
  - [x] **1.2** Create `Account.cs` with hierarchical `ParentAccountId`, `Code` normalization (`GetCodeComparisonKey()`), `IsPostable`, `IsSystemAccount`, `IsActive`, edit/deactivate guards protecting system accounts and preventing invalidating historical postings.
  - [x] **1.3** Create `AccountingPeriod.cs` and `AccountingPeriodAuditLog.cs` supporting annual + monthly periods, date range validation, close/reopen methods (enforcing monthly-before-annual close rule and mandatory reopen reason).
  - [x] **1.4** Create `JournalEntry.cs` and `JournalEntryLine.cs` with `Draft → Posted / Cancelled` manual lifecycle, direct `Posted` automatic factory, reversal factory, `TotalDebit == TotalCredit > 0` invariant, single-sided lines, `MoneyValidation` 2-decimal `MidpointRounding.AwayFromZero` checks, `JE-YYYY-NNNNNN` formatter, source traceability fields, `ReferenceJournalEntryId`, `DiscountPostingRole` (`None`, `Recognition`, `Allocation`, `Reversal`), VAT-ready nullable slots (`TaxAmount?`, `TaxCode?`), and optional subledger party references (`CustomerId?`, `SupplierId?`).
  - [x] **1.5** Create `JournalNumberSequence.cs`, `AccountMapping.cs`, `AccountingSettings.cs`, and `OpeningBalanceRecord.cs`.
  - [x] **1.6** Add unit tests in `tests/ClothingStoreERP.UnitTests/Accounting/AccountingDomainTests.cs`.
- **Expected Files:** `src/ClothingStoreERP.Domain/Accounting/*`, `tests/ClothingStoreERP.UnitTests/Accounting/AccountingDomainTests.cs`.
- **Acceptance Criteria:** Zero EF Core dependencies in `Domain`; all invariants and system-account protections covered by passing unit tests.

---

## Phase 2 — Accounting Application & Posting Contracts ✅ Completed

**Goal:** Define the centralized Posting Engine contract, store port, result types, DTOs, and input-validating use cases.

- **Depends on:** Phase 1.
- **Tasks:**
  - [x] **2.1** Create `PostingEngineContracts.cs` (`IAccountingPostingEngine`, `JournalPostingRequest`, `JournalPostingLineRequest`, `JournalReversalRequest`, `PostingOutcome`, `PostingResult`).
  - [x] **2.2** Create `AccountingContracts.cs` (`AccountingOutcome`, `AccountingError`, `AccountingResult`, `AccountingResult<T>`, search criteria, commands, read models for COA tree, Journal Entries, Account Ledger, Trial Balance, Periods, Opening Balances, and Reconciliation, plus `IAccountingStore` and `IAccountingUseCases`).
  - [x] **2.3** Create `AccountingUseCases.cs` implementing validation and orchestration for Chart of Accounts, Accounting Periods, Manual Journal Entries (`Draft → Posted / Cancelled`, `Reverse`), Opening Balances, Account Ledger, Trial Balance, and Reconciliation queries using `TimeProvider`.
  - [x] **2.4** Add unit tests in `tests/ClothingStoreERP.UnitTests/Accounting/AccountingUseCasesTests.cs` (using fake store/engine).
- **Expected Files:** `src/ClothingStoreERP.Application/Accounting/*`, `tests/ClothingStoreERP.UnitTests/Accounting/AccountingUseCasesTests.cs`.
- **Acceptance Criteria:** Invalid inputs return structured `AccountingOutcome.Validation` errors; zero hardcoded account codes; single `TimeProvider` timestamp per command.

---

## Phase 3 — Accounting Infrastructure, Persistence & Seed ✅ Completed

**Goal:** Persist the Accounting domain in `ApplicationDbContext`, implement `AccountingPostingEngine` and `AccountingStore`, add opt-in `/seed` provisioning, and create the EF Core migration.

- **Depends on:** Phase 2.
- **Tasks:**
  - [x] **3.1** Add EF Core configurations under `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Accounting/` (`AccountingModelConstants.cs`, `AccountConfiguration.cs`, `AccountingPeriodConfiguration.cs`, `AccountingPeriodAuditLogConfiguration.cs`, `JournalEntryConfiguration.cs`, `JournalEntryLineConfiguration.cs`, `JournalNumberSequenceConfiguration.cs`, `AccountMappingConfiguration.cs`, `AccountingSettingsConfiguration.cs`, `OpeningBalanceRecordConfiguration.cs`) including unique indexes, filtered idempotency index (`UX_JournalEntries_SourceIdempotency`), filtered entry number index (`UX_JournalEntries_EntryNumber`), filtered reversal index (`UX_JournalEntries_ReversalOf`), CHECK constraints, `DeleteBehavior.Restrict`, and `RowVersion`.
  - [x] **3.2** Register `DbSet`s, `ApplyAccountingNormalizedKeys()`, `GuardJournalEntryImmutability()`, and `GuardAccountingPeriodAuditLogImmutability()` in `ApplicationDbContext.cs`.
  - [x] **3.3** Implement `AccountingPostingEngine.cs` (enlists in ambient EF Core transaction when present, validates cutover date + open monthly/annual period + idempotency + active postable mappings + balanced lines, acquires `sp_getapplock` on `ClothingStoreERP:Accounting:Sequence:{fiscalYear}`, increments `JournalNumberSequence`, assigns `JE-YYYY-NNNNNN`).
  - [x] **3.4** Implement `AccountingStore.cs` (queries for COA, JE list/details, Account Ledger with opening balance brought forward, Trial Balance, Periods + audit log, Opening Balances, Reconciliation diagnostics).
  - [x] **3.5** Implement `AccountingSeedProvisioner.cs` (`IAccountingSeedProvisioner`) for default hierarchical COA, `AccountMappings`, `AccountingSettings` (with `IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, and `IsInventoryIntegrationActive` initialized to `false` until each phase completes), and initial fiscal year periods. Expose as an explicit opt-in section on `/seed` (`InitialSetupController`, `POST /seed/accounting`) — never on startup or GET.
  - [x] **3.6** Register Accounting services in `ClothingStoreERP.Infrastructure/DependencyInjection.cs`.
  - [x] **3.7** Add persistence model unit tests in `tests/ClothingStoreERP.UnitTests/Accounting/AccountingPersistenceModelTests.cs`.
  - [x] **3.8** Generate EF Core migration `AccountingFoundation` (`20261221230313_AccountingFoundation.cs`, **not applied**).
- **Acceptance Criteria:** Model tests verify indexes/constraints/guards; ambient transaction enlistment works; seed is idempotent and explicit.

---

## Phase 4 — Purchasing Integration with Accounting ✅ Completed *(Web UI actions in 4.2 deferred)*

**Goal:** Wire Purchasing operations to the centralized `IAccountingPostingEngine` atomically inside `PurchasingStore`, and add `SupplierCreditEntry` and `SupplierRefund`.

- **Depends on:** Phase 3.
- **Approved Decisions Applied:**
  - `ACC-OQ-01` & `ACC-OQ-08`: **Two-Stage Gross Recognition + Immediate 100% Allocation at Approval** (`Dr 1130 Subtotal / Cr 2110 FinalTotal / Cr 5110 DiscountAmount` + `Dr 5110 / Cr 1130 DiscountAmount`). Deferred post-sale allocation and lot tracking are **out of scope for V1**.
  - `ACC-OQ-03`: **Separate JEs** for Purchase Invoice and Initial Payment within the **same atomic transaction**.
  - `ACC-OQ-04`: Payment void reversals dated on the **cancellation date** in an **open** accounting period, retaining `ReversalOfJournalEntryId`.
  - `ACC-OQ-06`: Add `SupplierCreditEntry` (immutable) and `SupplierRefund` (`SREF-...`) entities.
  - `ACC-OQ-07`: **Purchase Return Discount Proration** — prorate original invoice-level discount onto `PurchaseReturnLine.ReturnAmount` (net discounted), post **JE A** (`ReturnApproval`, `DiscountPostingRole = Reversal`) + **JE B** (`ReturnDiscountAllocationReversal`, `Allocation`), final return absorbs rounding residual.
  - `ACC-OQ-09`: **Original Net Invoice Cost on Purchase Returns** — value returns at original net discounted invoice cost via existing `PurchaseInvoiceLineId` (never current pooled MWAC, **zero PPV**, no full lot tracking); block cleanly if original cost cannot be determined, stock is insufficient, or returnable quantity is exceeded.
- **Ownership Boundary (`plan.md` §4.3):** Phase 4 owns Purchasing workflows, additive Purchasing entities, and centralized GL posting via `IAccountingPostingEngine`. Phase 4 must **NOT** add `StockBalance.RemainingValue`, `StockMovement` cost snapshots, MWAC calculations, or `RemainingValue < 0` checks — those belong exclusively to **Phase 7**.
- **Tasks:**
  - [x] **4.1** Add `SupplierCreditEntry` (immutable) and `SupplierRefund` (`SREF-...`) to `Domain.Purchasing`; extend `PurchaseReturnLine` with `GrossReturnAmount`, `ProratedDiscountAmount`, and net `ReturnAmount` (preserving mandatory `PurchaseInvoiceLineId` FK and final-return residual rule); update EF configurations, `ApplicationDbContext` immutability guard, and additive migration (`20261221233236_PurchasingAccountingIntegration`, NOT applied).
  - [x] **4.2** Add Supplier Credit Settlement and Supplier Refund use cases to `Application.Purchasing` / `Infrastructure.Purchasing` *(Purchasing Web controller/view actions deferred to UI follow-up to preserve strict Phase 4 scope without adding unrequested localization/view churn)*.
  - [x] **4.3** Integrate `IAccountingPostingEngine` into `PurchasingStore` (gated by `AccountingSettings.IsPurchasingIntegrationActive`, following lock order: Document → Inventory → Accounting Sequence):
    - `ApproveInvoiceAsync` (Stage 1 Recognition JE + Stage 2 Immediate 100% Allocation JE when `DiscountAmount > 0` + separate initial payment JE when `InitialPaidAmount > 0` — all in the same atomic transaction).
    - `RecordSupplierPaymentAsync` (payment JE).
    - `VoidSupplierPaymentAsync` (reversal JE on cancellation date in open period, retaining original JE reference).
    - `ApproveReturnAsync` (validate original cost via `PurchaseInvoiceLineId` + eligible unreturned qty + available stock; block with `OriginalCostUnavailable` / `InvalidDiscountBasis` rather than falling back to MWAC; prorate net AP/Supplier Credit reduction + **JE A** `ReturnApproval` + **JE B** `ReturnDiscountAllocationReversal` — no PPV, no assumed cash refund, no mutation of posted JEs).
    - `SettleSupplierCreditAsync` (credit settlement JE).
    - `RecordSupplierRefundAsync` (separate refund JE).
  - [x] **4.4** Add unit tests covering Purchasing-Accounting atomicity, two-stage discount recognition + immediate allocation, partial/multiple purchase returns with discount proration and penny residual absorption, invalid discount-basis blocking (no silent MWAC fallback), duplicate-posting/allocation prevention (`PostingKey` lengths & distinct keys per document), separate Initial Payment JE, `SupplierCreditEntry` / `SupplierRefund` distinction & immutability guard, mixed-cost original-net-cost return valuation, and `5110 = 0.00` clearing balance *(DB-backed runtime tests for SQL rollback, closed period query, missing mapping query, and flag toggle remain scheduled for Phase 6)*.
- **Acceptance Criteria:** When integration is active, any posting failure (closed period, missing mapping, DB error) rolls back the Purchasing operation completely; duplicate posting is impossible; return approval never assumes cash refund; zero MWAC calculation logic lives in Phase 4.

---

## Phase 5 — Accounting Web UI (8 Foundation Screens) ✅ Completed

**Goal:** Build the Admin-only localized MVC screens using existing `erp-panel` / `erp-table` / Bootstrap 5 RTL/LTR conventions.

- **Depends on:** Phase 3 *(may proceed in parallel with or after Phase 4)*.
- **Tasks:**
  - [x] **5.1** Add `AccountingController` (`[Authorize(Policy = "AdminOnly")]`) and `AccountingViewModels.cs`.
  - [x] **5.2** Implement Razor views under `src/ClothingStoreERP.Web/Views/Accounting/`:
    - Chart of Accounts (`Accounts.cshtml` + `CreateAccount.cshtml` / `EditAccount.cshtml`)
    - Journal Entries List (`JournalEntries.cshtml`)
    - Manual Journal Entry Creation/Edit (`CreateJournalEntry.cshtml` / `EditJournalEntry.cshtml` + `wwwroot/js/accounting.js` live debit/credit balance check)
    - Journal Entry Details (`JournalEntryDetails.cshtml` with source deep link + Reverse action)
    - Account Ledger (`AccountLedger.cshtml`)
    - Trial Balance (`TrialBalance.cshtml`)
    - Accounting Periods (`Periods.cshtml` with Close/Reopen + Audit Log)
    - Opening Balances (`OpeningBalances.cshtml` + subledger reconciliation summary)
  - [x] **5.3** Add Admin-only `"Accounting_Title"` group to `SidebarNavigation.cs` and sidebar SVG icons in `_AppSidebar.cshtml`.
  - [x] **5.4** Add all `Accounting_*` localization keys to **both** `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG` default, RTL).
  - [x] **5.5** Add `tests/ClothingStoreERP.UnitTests/Accounting/AccountingWebTests.cs` and verify `SharedResourceTests` and `SidebarNavigationTests`.
- **Acceptance Criteria:** All 8 screens render cleanly in both `ar-EG` (RTL) and `en-US` (LTR), enforce `AdminOnly`, and pass 1:1 resource parity tests.

---

## Phase 6 — Integration Verification & Reconciliation ✅ Completed

**Goal:** Verify end-to-end persistence, concurrency, atomicity, immutability, security, and GL-to-subledger reconciliation on an isolated SQL Server test database.

- **Depends on:** Phases 4 & 5.
- **Tasks:**
  - [x] **6.1** Add guarded SQL Server integration tests in `tests/ClothingStoreERP.IntegrationTests/Accounting/`:
    - Concurrent JE numbering (`sp_getapplock` produces contiguous unique `JE-YYYY-NNNNNN` numbers).
    - Idempotency unique index rejects duplicate postings.
    - Closed monthly/annual period blocks posting; annual close blocked by open month.
    - Posted JE immutability guard rejects update/delete.
    - Purchasing approval rolls back atomically when GL posting fails (closed period / missing mapping).
    - Full Purchasing cycle (Invoice → Discount → Partial Payment → Void → Return → Supplier Credit → Refund → Settlement) reconciles GL AP (`2110`) and Supplier Credit (`1140`) to `0.00` variance.
    - Opening balance duplicate prevention and subledger reconciliation.
  - [x] **6.2** Add UI integration tests verifying `AdminOnly` enforcement, RTL/LTR rendering, manual JE lifecycle, and reversal workflow.
  - [x] **6.3** Run full solution build and relevant unit/integration test suites; verify no regressions in `Catalog`, `Inventory`, `Purchasing`, `Sales`, `Authentication`, `Layout`, and `Localization`.

---

## Phase 7 — Inventory Costing (MWAC) Prerequisite *(`ACC-OQ-02`, `ACC-OQ-08`, `ACC-OQ-09` & `ACC-OQ-10` Approved)* ✅ CLOSED

- [x] **7.1** Implement additive MWAC persistence & domain invariants (`StockBalance.RemainingValue` `decimal(18,2)` with CHECK `>= 0` and CHECK `QuantityOnHand > 0 OR RemainingValue = 0`; immutable `StockMovement.UnitCostSnapshot` / `TotalCost` / `ValueBalanceAfter`; `SalesInvoiceLine.CogsAmount` / `SalesReturnLine.ReversedCogsAmount`; primary **`TotalValue` (`decimal(18,2)`)** input on Opening Balance / Manual Increase / zero-stock Stocktake Surplus; optional **`AdjustmentCategory`** (`Shortage` default → `5210`, `WriteOff` → `5200`) on `ManualAdjustment` Decrease — **no separate Write-Off workflow**). Deferred post-sale allocation, lot tracking, warehouse transfers, and independent GRN remain **out of scope for V1**.
- [x] **7.2** Implement cohesive MWAC costing collaborator and wire `PurchasingStore` approvals/returns to consume it inside the same atomic transaction (consuming Phase 4's authoritative net amounts with zero duplicated costing logic) across all 6 V1 `StockMovementType`s (`spec.md` §8.10):
  - `OpeningBalance`: require `TotalValue` (`decimal(18,2)`); compute implied unit cost internally; initialize `RemainingValue` & `MWAC`.
  - `ManualAdjustment` Increase: require `TotalValue` (`CostBasisRequired` if missing); compute implied unit cost internally; blend into MWAC.
  - `ManualAdjustment` Decrease & `Stocktake` Shortage: use current pooled MWAC; clear `RemainingValue` to `0.00` when `QuantityOnHand == 0`.
  - `Stocktake` Surplus: use current pooled MWAC when `SystemQty > 0`; require `TotalValue` when `SystemQty == 0`.
  - `PurchaseReceipt`: blend net discounted acquisition cost (`FinalTotal`, last line absorbing `0.01` residual) with existing stock.
  - `PurchaseReturn`: subtract **original net discounted invoice cost** (via `PurchaseInvoiceLineId` — **never** current pooled MWAC, **zero PPV**), recalculate `MWAC = RemainingValue / RemainingQty`, and block (`InventoryValueWouldBecomeNegative`) if `RemainingValue < 0` or `RemainingQty == 0 && RemainingValue != 0`.
  - `SalesIssue`: issue at current pooled MWAC (capturing `CogsAmount`; zero-qty residual rule).
  - `SalesReturn`: restore at original sale's captured `CogsAmount` (final-return residual rule; block with `OriginalCostUnavailable` if missing).
- [x] **7.3** Add unit & integration tests covering:
  - Mixed-cost Purchase Return example (`10 × 80.00` + `10 × 90.00` net → `20 @ 85.00`; return `2 @ 90.00` = `180.00` → `18` units, `1,520.00` value, MWAC ≈ `84.44`, PPV = `0.00`).
  - Opening balance (`TotalValue` input), manual increase (`TotalValue` with/without existing stock), manual decrease (`AdjustmentCategory` `Shortage` vs. `WriteOff` + clear-to-zero residual), stocktake surplus (existing stock vs. zero-stock `TotalValue`), stocktake shortage, sales issue & sales return (including missing-cost blocking).
  - Partial/multiple returns with discount proration and final-return rounding residual (`0.00` residual).
  - Insufficient stock, exceeding eligible unreturned quantity, missing cost basis, and negative-value blocking (no silent fallback to MWAC or `0.00`).
  - GL `1130` Merchandise Inventory reconciliation query wired to `SUM(StockBalance.RemainingValue)` *(full `0.00` variance across Sales & Inventory movements completes after Phases 8 & 9 GL posting are enabled)*.
- [x] **7.4 (Closure Follow-up — Minimal Inventory Costing Web UI & Test-Data Cleanup)** Exposed `TotalValue` on Opening Balance (`CreateOpeningBalance.cshtml`), `TotalValue` (Increase) and `AdjustmentCategory` (`Shortage` default / `WriteOff`, Decrease) on Manual Adjustment (`Adjust.cshtml`), and conditional `TotalValue` on zero-stock surplus lines only on Stocktake (`StocktakeDetails.cshtml`), with `en-US`/`ar-EG` localization (1,085/1,085 parity) and focused unit tests (`InventoryCostingWebTests.cs`). Synthetic SQL test row `IC-LG-d45e2e` (`B6210109-8DD3-4A9B-8308-9094502527BB`) deleted safely from `ClothingStoreERP_ACC001_Test` after verifying zero FK/dependent records; 12 pre-Phase-7 legacy rows left untouched. **Phase 7 CLOSED.**

---

## Phase 8 — Sales Accounting Integration *(Depends on Phase 7 MWAC — CLOSED)* ✅ CLOSED

- **Approved Decisions Applied:** `C-01` (Exchange offset credits `1120` for `BalanceReductionAmount + ExchangeValueApplied`), `C-02` (AR reconciliation subtracts verified `ExchangeOffsetApplied`), `UQ-01` (`CashRefundAmount` always credits `1110` `CASH_ON_HAND` in V1), `UQ-02` (combined `DiscountAmount` posts to `4120` `SALES_DISCOUNTS`), `UQ-03` (keep full-history reconciliation; defer cutover-based redesign across AR/AP/Inventory), `UQ-04` (strict `OriginalJournalEntryNotFound` blocking on pre-integration payment voids).
- **Schema & Flag Constraints:** **Zero migrations required.** All three integration flags (`IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, `IsInventoryIntegrationActive`) remain **`false`** throughout Phase 8 implementation.
- **Known Limitations *(Must Review Before Operational Activation)*:**
  - **M-02:** Temporary historical `asOfDate` drift for voided payments between `PaymentDate` and `VoidDate` (reversal dated on cancellation date per `ACC-OQ-04`, while subledger filters by current `Status == Active`).
  - **M-03:** Full-history reconciliation does not scope out pre-cutover rows; `CustomerCreditEntry` filters by `OccurredAtUtc`; voiding a pre-integration payment without a posted JE strictly fails closed (`OriginalJournalEntryNotFound`).
- **Implementation Order & Tasks:**
  - [x] **8.1a** Create `SalesPostingBuilder.cs` (and `SalesPostingKeys`) in `ClothingStoreERP.Application.Sales` mirroring `PurchasingPostingBuilder.cs`:
    - Keys (`<= 41` chars): `InvoiceRevenue`, `InvoiceCogs`, `PaymentPost`, `SalesReturnRevenue`, `SalesReturnCogsReversal`.
    - Logical `AccountingMappingKeys` only (`1110`, `1111`, `1112`, `1120`, `1130`, `2120`, `4100`, `4110`, `4120`, `5100`); zero hardcoded GL account codes.
    - Omit zero-amount journal lines and skip zero-total JEs; **100%-discounted invoice (`FinalTotal == 0.00`) still generates `InvoiceCogs` when `COGS > 0.00`**.
    - Combined `DiscountAmount` → `4120` (**UQ-02**); `CashRefundAmount` → `1110` (**UQ-01**); Exchange `SalesReturnRevenue` credits `1120` for `BalanceReductionAmount + ExchangeValueApplied` (**C-01**); `SalesReturnCogsReversal` uses saved `ReversedCogsAmount` (no MWAC substitution).
  - [x] **8.1b** Wire `IAccountingPostingEngine` into `SalesStore.cs` (gated by `AccountingSettings.IsSalesIntegrationActive`, global lock order `Customer → Invoice → sorted Inventory:Balance → Accounting:Sequence:{fiscalYear}`, single ambient transaction with rollback + `ChangeTracker.Clear()` + `MapPostingFailure` on any failure):
    - `CompletePosSaleAsync` & `ApproveInvoiceDraftAsync` (`Draft` has zero GL impact; separate `InvoiceRevenue`, `InvoiceCogs`, and `PaymentPost` JEs atomically).
    - `RecordPaymentAsync` (split `Cash` / `BankTransfer` / `VodafoneCash` / `CustomerCredit`).
    - `VoidPaymentAsync` (linked reversal via `ReverseAsync` dated on cancellation date in open period per `ACC-OQ-04`; restores `2120` when `CustomerCredit` used; strict `OriginalJournalEntryNotFound` blocking per **UQ-04**).
    - `CreateAndApproveReturnAsync` (`RefundOnly` and atomic `Exchange` flows posting `SalesReturnRevenue` + `SalesReturnCogsReversal` + replacement `InvoiceRevenue` + replacement `InvoiceCogs` + optional `PaymentPost`; Walk-in `EC-01` cash-only with zero `CustomerCreditEntry`; missing `CogsAmount` blocks with `OriginalCostUnavailable`).
  - [x] **8.1c** Fix `AccountingStore.GetSubledgerReconciliationAsync` for `ACCOUNTS_RECEIVABLE` (`1120`) to subtract bidirectionally verified `ExchangeOffsetApplied` (**C-02**), matching `SalesStore.ComputeExchangeOffsetsByInvoiceAsync` and keeping full-history reconciliation behavior (**UQ-03**).
  - [x] **8.2a** Add database-independent unit tests (`tests/ClothingStoreERP.UnitTests/Sales/SalesAccountingIntegrationTests.cs`) covering all `SalesPostingBuilder` payloads, balance equality, `PostingKey` lengths, distinct intra-document keys, `CustomerId` vs. Walk-in `null`, zero-amount line omission & zero-total JE skipping, 100%-discounted invoice COGS posting, split payments, `UQ-01` (`1110`) & `UQ-02` (`4120`) rules, `C-01` Exchange offset math (cheaper/even/more-expensive), and `SalesReturn` using saved `ReversedCogsAmount` (no MWAC substitution).
  - [x] **8.2b** ***(Authorized & verified on isolated `ClothingStoreERP_ACC001_Test`)*** Added and ran guarded SQL Server integration tests (`tests/ClothingStoreERP.IntegrationTests/Accounting/SalesAccountingSqlTests.cs` — **4/4 passed**) covering: registered/Walk-in sales, combined `4120` discounts, 100%-discount `InvoiceCogs`, split payments, void reversal on cancellation date (`ACC-OQ-04`), strict `OriginalJournalEntryNotFound` (`UQ-04`), partial/multiple `SalesReturn`s with `UD-04` & saved `ReversedCogsAmount` (proven against shifted MWAC), missing `CogsAmount` (`OriginalCostUnavailable`), zero-value/uncosted `InvalidInventoryCostState`, atomic registered & Walk-in Exchanges (`C-01`, `EC-01`), duplicate-posting prevention, closed period & inactive mapping rollback atomicity, Draft zero-GL isolation, flag-off bypass safety, and `0.00` incremental variance reconciliation for AR (`1120`, incl. Exchanges per `C-02`) and Customer Credit Liability (`2120`). Orphaned test audit row `CC8757E9-A4F4-44A5-A9E9-B3F2F063F898` deleted cleanly (`13` Created / `10` Closed / `10` Reopened = `33`); `JournalEntries = 174`, `LastNumber = 170`, `12` legacy uncosted rows untouched, all 3 flags `false` (`0`). **Phase 8 CLOSED.**
- **Acceptance Criteria:**
  - Zero schema migrations added; all three integration flags remain `false`.
  - When `IsSalesIntegrationActive == true`, any posting failure (closed period, missing mapping, duplicate key, `OriginalJournalEntryNotFound`, DB error) rolls back the entire Sales/Inventory/Credit/GL transaction atomically.
  - Zero-amount lines omitted; zero-total JEs skipped; 100%-discounted invoices still post `InvoiceCogs` when `COGS > 0.00`.
  - `SalesReturnCogsReversal` strictly uses saved `ReversedCogsAmount` with zero current MWAC substitution.
  - AR (`1120`) and Customer Credit Liability (`2120`) reconcile to `0.00` variance across `RefundOnly` returns, registered combined settlements, Walk-in cash-only returns, and Exchanges (`C-02`).
  - No `SALES-001` business rules (`UD-01`–`UD-08`, `EC-01`) altered.

---

## Phase 9 — Inventory Accounting Integration *(Depends on Phases 7 & 8 — CLOSED)* ✅ CLOSED

- **Formal Closure Notes:** All tasks `9.0`–`9.2b` accepted (`6/6` SQL tests passed on isolated `ClothingStoreERP_ACC001_Test`; `208/208` Accounting+Inventory UnitTests; `528/528` non-baseline UnitTests; Release build `0W/0E`; exact DB baseline restored with all 3 integration flags `false`). Preserved informational items: (1) global cross-module GL reconciliation with all three integration flags enabled remains pending; (2) `12` legacy uncosted `StockBalance` rows remain untouched; (3) `16` pre-existing `InitialSetupWebWorkflowTests` failures remain baseline exclusions.

- **Approved Decisions Applied:**
  - `DEC-09-01` (**Option A — Zero-Migration Opening Balance Guard**): Standardize `OpeningBalanceRecord.ReferenceEntityId` for `Inventory` subledger records to `WarehouseId`. `AccountingStore.PostOpeningBalancesAsync` exclusively owns GL posting for cutover opening balances; `InventoryStore.ExecuteOpeningBalanceBatchAsync` owns operational inventory balance creation. Symmetric cross-workflow checks fail closed on overlap, ambiguous ownership, or legacy records whose meaning cannot be safely established. Never silently skip. Post-cutover additions must use `ManualAdjustment` Increase or `PurchaseInvoice`. **No schema migration authorized.**
  - `DEC-09-02`: Option B — reject `TotalValue <= 0` when `IsInventoryIntegrationActive == true` for positive-quantity Opening Balance, Manual Adjustment Increase, and zero-stock Stocktake Surplus (`SystemQuantitySnapshot == 0`); always reject negative `TotalValue`; never emit zero-value JEs; preserve flag-off and zero-variance Stocktake behavior.
  - `DEC-09-03`: Acquire transaction-scoped **`Stocktake Session Lock`** (`sp_getapplock`, `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}`) **before** loading `Status`, sorted `Inventory:Balance` locks, and `Accounting:Sequence:{fiscalYear}` across Stocktake posting, cancellation (explicit tx), count saving, and snapshot refresh.
- **Global Constraints:** All three integration flags (`IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, `IsInventoryIntegrationActive`) remain **`false`** until separately authorized. Zero migrations authorized. No modifications to Purchasing, Sales, VAT, transfers, GRN, financial reports, or Phase 10. No automatic startup Seed or migration execution.

- [x] **9.0 — Finalize Opening-Balance Ownership & Cross-Workflow Guard Design** *(Approved — Option A: Zero-Migration Opening Balance Guard)*
  - **Scope:** Standardized `OpeningBalanceRecord.ReferenceEntityId` for `OpeningBalanceSubledgerType.Inventory` to `WarehouseId`; selected zero-migration symmetric cross-workflow checks rejecting overlap, ambiguous ownership, or legacy records whose meaning cannot be safely established; post-cutover stock additions directed to `ManualAdjustment` Increase or `PurchaseInvoice`.
  - **Depends on:** Approval of Phase 9 Step 1 documentation.
  - **Expected Files / Components:** `docs/specs/ACC-001-accounting/{spec,plan,tasks}.md` and `docs/specs/INV-001-Inventory-Management/{spec,tasks}.md`.
  - **Acceptance Criteria:** Explicit pre-cutover, at-cutover, and post-cutover ownership rules finalized; zero silent skipping; no schema migration; caller/contract verification required before coding `9.1b`.
  - **Tests Required:** None (design gate).
  - **Exclusions:** No code changes, migrations, or DB access.
  - **Database Access:** **Prohibited.**

- [x] **9.1a — Implement `InventoryPostingBuilder` & `InventoryPostingKeys`**
  - **Scope:** Create pure static payload builder in `ClothingStoreERP.Application.Inventory` mirroring `PurchasingPostingBuilder` and `SalesPostingBuilder`. Keys (`<= 18` chars): `OpeningBalancePost`, `ManualAdjustment`, `StocktakeSurplus`, `StocktakeShortage`. Use logical `AccountingMappingKeys` only (`INVENTORY`, `OPENING_BALANCE_EQUITY`, `INVENTORY_ADJUSTMENT`, `INVENTORY_SHORTAGE`, `INVENTORY_SURPLUS`); derive `EntryDate` from `DateOnly.FromDateTime(postedAtUtc.UtcDateTime)`. Omit zero-value lines, skip zero-total posting groups, and validate balanced payloads.
  - **Depends on:** `9.0`.
  - **Expected Files:** `src/ClothingStoreERP.Application/Inventory/InventoryPostingBuilder.cs`, `tests/ClothingStoreERP.UnitTests/Inventory/InventoryPostingBuilderTests.cs`.
  - **Acceptance Criteria:** Zero hardcoded GL account codes; balanced `Debit == Credit` payloads; `Shortage` → `5210` and `WriteOff` → `5200`; `Stocktake` builds 0, 1, or 2 separate JE requests (`StocktakeSurplus` / `StocktakeShortage`); zero-total groups return `null` / empty list.
  - **Tests Required:** Focused builder unit tests (`InventoryPostingBuilderTests.cs`).
  - **Exclusions:** No EF Core, DB, `AccountingSettings`, or MWAC calculations inside the builder; no `9.1b`–`9.2b` work.
  - **Database Access:** **Prohibited.**

- [x] **9.1b — Integrate Centralized Posting & Cross-Workflow Guard into `InventoryStore` (and `AccountingStore` Symmetric Check)**
  - **Scope:** Inject `IAccountingPostingEngine` into `InventoryStore.cs`; read `AccountingSettings.IsInventoryIntegrationActive` inside the active `IDbContextTransaction`; invoke `PostCoreAsync` (or `PostAsync` enlisting in ambient tx) for `ExecuteOpeningBalanceBatchAsync` (enforcing finalized `DEC-09-01` guard), `ExecuteManualAdjustmentAsync`, and `ExecuteStocktakePostingAsync` (0, 1, or 2 JEs). Add symmetric `DEC-09-01` check in `AccountingStore.PostOpeningBalancesAsync`. Add `MapPostingFailure`, rollback, and `_dbContext.ChangeTracker.Clear()` on every failure path. Keep `CancelStocktakeAsync` zero-GL.
  - **Depends on:** `9.0`, `9.1a`.
  - **Expected Files:** `src/ClothingStoreERP.Infrastructure/Inventory/InventoryStore.cs`, `src/ClothingStoreERP.Infrastructure/Accounting/AccountingStore.cs` (guard only), plus `SharedResource` / `InventoryController.LocalizeError` only if new error codes are added (`OpeningBalanceOwnedByAccounting`, `InventoryOpeningBalanceAlreadyPostedInGl`, `TotalValueMustBePositive`).
  - **Acceptance Criteria:** Flag-off (`false`) leaves existing behavior untouched; flag-on (`true`) posts atomically with stock/movement writes for `ManualAdjustment` and `Stocktake` (0, 1, or 2 JEs); for `OpeningBalanceBatch`, pre-cutover (`entryDate < CutoverDate`) creates operational inventory only with zero GL posting (skipping builder & posting engine), cutover (`entryDate == CutoverDate`) rejects with `OpeningBalanceOwnedByAccounting`, and post-cutover (`entryDate > CutoverDate`) unconditionally rejects with `OpeningBalanceNotAllowedAfterCutover` before any operational write (Option 1); `AccountingStore` enforces the symmetric `DEC-09-01` Option A guard (valid `WarehouseId`, fail closed on ambiguous/legacy records and duplicates); closed period, missing/inactive mapping, duplicate key, or `InvalidInventoryCostState` rolls back completely with `ChangeTracker.Clear()`; no parallel posting path or hardcoded account codes; `INV-001` immutability preserved (no reversal workflow).
  - **Tests Required:** `9.2a` (unit) + `9.2b` (guarded SQL, once authorized).
  - **Exclusions:** No Purchasing/Sales workflow edits; no integration flag activation; no startup Seed/migrations.
  - **Database Access:** **Prohibited** during implementation (SQL verification deferred to `9.2b`).

- [x] **9.1c — Implement Stocktake Session-Level Application Lock (`DEC-09-03`)**
  - **Scope:** Add `AcquireStocktakeSessionLockAsync(transaction, sessionId, cancellationToken)` acquiring `sp_getapplock` on `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` (`Exclusive`, `Transaction`, `30000ms`), reusing `MapAppLockResult`. Acquire **before** loading `session.Status` and **before** `AcquireVariantLocksAsync` (ascending `Guid`) and `AccountingPostingEngine` sequence lock. Apply to `ExecuteStocktakePostingAsync`, `CancelStocktakeAsync` (wrap in explicit `IDbContextTransaction`), `SaveStocktakeCountsAsync`, and `RefreshStocktakeSnapshotsAsync`.
  - **Depends on:** `9.1b` (can be coded together with `9.1b` in `InventoryStore.cs`).
  - **Expected Files:** `src/ClothingStoreERP.Infrastructure/Inventory/InventoryStore.cs`.
  - **Acceptance Criteria:** Verified lock hierarchy (`Stocktake → sorted Inventory:Balance → Accounting:Sequence`); stale `Draft` checks eliminated (status loaded inside lock); `-1`/`-2`/`-3`/null lock codes roll back cleanly with `ChangeTracker.Clear()`.
  - **Tests Required:** `9.2a` (`MapAppLockResult` / lock-order helper checks) + `9.2b` (concurrent approve-vs-approve and approve-vs-cancel SQL tests).
  - **Exclusions:** No `RowVersion` migration on `StocktakeSession` unless separately approved.
  - **Database Access:** **Prohibited** during implementation (SQL concurrency tests in `9.2b`).

- [x] **9.1d — Enforce Approved Zero-Cost Validation (`DEC-09-02`, Option B)**
  - **Scope:** Inside `InventoryStore`'s active transaction when `IsInventoryIntegrationActive == true`, reject `TotalValue <= 0m` (`TotalValueMustBePositive`) for: (a) `OpeningBalanceBatch` lines (`Quantity > 0`), (b) `ManualAdjustment` Increase, and (c) `StocktakeLine` surplus where `SystemQuantitySnapshot == 0` / `balance.QuantityOnHand == 0`. Keep Domain `EnsureNonNegative` unchanged for flag-off callers; always reject negative `TotalValue`; allow zero-variance `StocktakeLine` entries; map error code cleanly in `InventoryController.LocalizeError` with 1:1 `en-US` / `ar-EG` resource parity (no duplicated Web business rule).
  - **Depends on:** `9.1b`.
  - **Expected Files:** `src/ClothingStoreERP.Infrastructure/Inventory/InventoryStore.cs`, `src/ClothingStoreERP.Web/Controllers/InventoryController.cs` (error mapping only), `src/ClothingStoreERP.Web/Resources/SharedResource.cs` + `.resx` + `.ar-EG.resx`.
  - **Acceptance Criteria:** Positive-quantity increases fail closed when `TotalValue == 0.00` and flag is `true`; zero-value JEs are never created; flag-off behavior unchanged; zero-variance Stocktake lines accepted; `SharedResourceTests` maintains 1:1 parity.
  - **Tests Required:** `9.2a` (unit + localization parity) + `9.2b` (SQL verification).
  - **Exclusions:** No Web-side duplication of flag-dependent rules; no modification to Domain base `EnsureNonNegative`.
  - **Database Access:** **Prohibited** during implementation.

- [x] **9.2a — Database-Independent Unit Tests**
  - **Scope:** Add `tests/ClothingStoreERP.UnitTests/Inventory/InventoryAccountingIntegrationTests.cs` covering `InventoryPostingBuilder` (all keys, lengths `<= 18`, mapping keys, Debit/Credit balance, `Shortage` vs. `WriteOff`, 0/1/2 Stocktake JEs, zero-total skip), `DEC-09-01` guard logic contracts, `DEC-09-02` error mapping & localization parity (`SharedResourceTests`), and `DEC-09-03` lock-order/error mapping. Run Release build (`0W/0E`) and non-baseline UnitTests suite (excluding 16 pre-existing `InitialSetupWebWorkflowTests` failures).
  - **Depends on:** `9.1a`, `9.1b`, `9.1c`, and `9.1d` *(all four tasks must be completed before running `9.2a`)*.
  - **Expected Files:** `tests/ClothingStoreERP.UnitTests/Inventory/InventoryAccountingIntegrationTests.cs`.
  - **Acceptance Criteria:** All new tests and non-baseline UnitTests pass; Release build **0W/0E**; zero DB access.
  - **Tests Required:** Release build + UnitTests.
  - **Exclusions:** No SQL Server connections, migrations, Seed, or flag changes.
  - **Database Access:** **Prohibited.**

- [x] **9.2b — SQL Server Integration Tests *(Authorized & Verified on Isolated `ClothingStoreERP_ACC001_Test`)***
  - **Scope:** Add and run guarded SQL tests in `tests/ClothingStoreERP.IntegrationTests/Accounting/InventoryAccountingSqlTests.cs` against isolated `localhost / ClothingStoreERP_ACC001_Test` (fail-closed `DB_NAME()` guard). Verify: Opening Balance batch (`Dr 1130 / Cr 3900` + `DEC-09-01` cross-workflow conflict rejection in both directions), Manual Adjustment Increase (`5220`) & Decrease (`Shortage` → `5210`, `WriteOff` → `5200`), Stocktake posting (0, 1, and 2 JEs + Draft cancellation zero-GL), `DEC-09-02` zero-cost rejection (flag-on) vs. preserved flag-off behavior & zero-variance lines, `DEC-09-03` concurrent Stocktake approve-vs-approve and approve-vs-cancel serialization, legacy uncosted stock blocking (`InvalidInventoryCostState`), closed-period/missing-mapping rollback (`ChangeTracker.Clear()`), duplicate-posting prevention, and **`0.00` incremental GL `1130` variance delta** per workflow. Deterministic cleanup; restore all three integration flags to `false`; leave 12 pre-Phase-7 legacy rows untouched.
  - **Depends on:** `9.2a` **+ separate explicit user authorization for `ClothingStoreERP_ACC001_Test`**. *(Prior Phase 6–8 authorization does NOT carry over.)*
  - **Expected Files:** `tests/ClothingStoreERP.IntegrationTests/Accounting/InventoryAccountingSqlTests.cs`.
  - **Acceptance Criteria:** All tests pass; zero unexpected residual data; all three flags verified `false` (`0`); `12` legacy uncosted rows unchanged; zero unbalanced/duplicate JEs.
  - **Tests Required:** Guarded SQL Server integration suite.
  - **Exclusions:** No production/operational/other DB access; no Seed or unapproved migrations; no operational flag activation.
  - **Database Access:** **Requires separate explicit user authorization.**

---

## Phase 10 — Financial Reports *(`DEC-10-01`–`DEC-10-07`, `OPT-10-01`–`OPT-10-04` Approved; **FORMALLY CLOSED — Tasks `10.0`–`10.5` Complete**)*

> **Specification & Plan:** [financial-reports-spec.md](financial-reports-spec.md) · **Zero schema migrations.** All three integration flags remain **`false`**. No PDF/Excel/CSV export (`OPT-10-02`: `@media print` only). Comparative periods deferred (`OPT-10-01`).

- [x] **10.0 — Specification, Decisions, Plan & Tasks**
  - **Scope:** Authored [financial-reports-spec.md](financial-reports-spec.md) documenting `DEC-10-01`–`DEC-10-07`, `OPT-10-01`–`OPT-10-04`, exact formulas, Cash Flow classification matrix, non-cash/opening-balance/transfer/unclassified safeguards, documented limitation on custom non-current accounts without `CashFlowCategory`, acceptance criteria, and task breakdown.
  - **Database Access:** **Prohibited.**

- [x] **10.1 — Application Contracts & Pure Report Calculations**
  - **Scope:** Add criteria/result/node/period-warning DTOs and `GetIncomeStatementAsync`, `GetBalanceSheetAsync`, `GetCashFlowStatementAsync` to `AccountingContracts.cs` & `AccountingUseCases.cs` (`FromDate <= ToDate` validation). Implement pure static `FinancialReportBuilder.cs` (zero EF Core, zero hardcoded account codes): multi-step IS (`DEC-10-03`), BS hierarchy + dynamic `PriorYearsUnclosedEarnings` & `CurrentYearEarnings` (`DEC-10-01`, `DEC-10-04`, `DEC-10-05`, `OPT-10-04`), Indirect Cash Flow matrix + per-JE non-cash/transfer/`OpeningBalance`/`Unclassified` safeguards (`DEC-10-02`, `DEC-10-06`), zero-balance pruning (`DEC-10-07`), and `MidpointRounding.AwayFromZero`.
  - **Depends on:** Approval of Task `10.0`.
  - **Database Access:** **Prohibited.**

- [x] **10.2 — Infrastructure Read-Only Report Queries**
  - **Scope:** Implement SQL-aggregated `AsNoTracking()` queries for Income Statement, Balance Sheet, and Cash Flow Statement in `AccountingStore.cs`, plus shared `BuildPeriodWarningAsync` helper for open/reopened period banners. Preserve existing `GetPurchaseDiscountReportAsync` unchanged. Reuses existing indexes; zero schema migrations; zero write operations.
  - **Depends on:** `10.1`.
  - **Database Access:** **Prohibited** during implementation (verified in `10.5`).

- [x] **10.3 — Web UI, Purchase Discount Report UI, Localization & Print CSS**
  - **Scope:** Add `AdminOnly` actions (`IncomeStatement`, `BalanceSheet`, `CashFlowStatement`, `PurchaseDiscountReport`) to `AccountingController.cs`, ViewModels, 4 RTL/LTR Razor views with `AccountLedger` drill-down, `IncludeZeroBalances` toggle, open/reopened period warning banner, `3900` non-zero hint (`OPT-10-04`), `Unclassified` Cash Flow warning banner, `@media print` CSS (`OPT-10-02`), `SidebarNavigation` + `_AppSidebar` icons, and 1:1 `en-US`/`ar-EG` `SharedResource` keys.
  - **Depends on:** `10.2`.
  - **Database Access:** **Prohibited.**

- [x] **10.4 — Database-Independent Tests & Release Build**
  - **Scope:** Add `FinancialReportBuilderTests.cs` covering multi-step IS, contra accounts, reversals, BS unclosed earnings & manual transfer into `3200` (zero double counting), custom non-`1100`/`2100` accounts, `3900` hint, Cash Flow matrix (sales, credit, returns, exchange, purchasing, inventory adj., cutover opening balance, internal transfer, non-cash equity, cash capital injection, unclassified custom account, exact `0.00` reconciliation), hierarchy rollup, zero-balance toggle, period warning, and rounding; add Web/nav/resource parity tests. Run Release build (`0W/0E`) and full non-baseline UnitTests suite (`543/543` passed).
  - **Depends on:** `10.1`, `10.2`, `10.3`.
  - **Database Access:** **Prohibited.**

- [x] **10.5 — SQL Server Verification & Final Closure Review *(Authorized & Verified on Isolated `ClothingStoreERP_ACC001_Test` — CLOSED)***
  - **Scope:** Added and ran guarded SQL integration tests in `tests/ClothingStoreERP.IntegrationTests/Accounting/FinancialReportsSqlTests.cs` (`3/3` passed) against isolated `DESKTOP-3G06H9B / ClothingStoreERP_ACC001_Test` (fail-closed `DB_NAME()` guard). Verified exact SQL-aggregated parity against independent raw SQL, `TrialBalance`, and `AccountLedger` drill-down; verified multi-year `PriorYearsUnclosedEarnings`, manual closing transfer to `3200` (zero double counting), custom non-`1100`/`2100` accounts (`Other / Non-Current` + Cash Flow `UnclassifiedItems`), Cash-Scope sub-account descendants, internal cash transfer exclusion, `OpeningBalance` isolation & `OpeningCashEstablished`, cash-paired vs. non-cash equity, reversal netting, `PurchaseDiscount` (`Recognition − Reversal` strictly, `Allocation` excluded), period warning banner, zero-balance toggle, and unauthenticated HTTP `302` redirect to `/Account/Login` for all 4 report routes. Exact baseline restored (`174` JEs, `LastNumber = 170`, `0` synthetic residue, `12` legacy uncosted `StockBalance` rows untouched, all `3` integration flags `false`).
  - **Depends on:** `10.4` **+ explicit user authorization for `ClothingStoreERP_ACC001_Test`** *(received & completed)*.
  - **Database Access:** **Isolated test database only (`ClothingStoreERP_ACC001_Test`); verified and cleaned up.**

---

## Phase 11 — Accounting Integration Setup in `/seed` & Safety Hardening

> **Migration:** `20261223003633_AddAccountingIntegrationAuditLogs` (additive only; creates `AccountingIntegrationAuditLogs`). Not applied to any operational database. All three flags remain unchanged.

- [x] **11.1 — Domain Audit Entity, Settings Invariant & Additive Migration**
  - Added `AccountingIntegrationAuditLog`, `AccountingSettings.SetIntegrationFlags(...)`, EF config (`CK_AccountingIntegrationAuditLogs_TargetInvariant`, `IX_AccountingIntegrationAuditLogs_PerformedAtUtc`, `FK -> AspNetUsers` `Restrict`), `ApplicationDbContext.GuardAccountingIntegrationAuditLogImmutability()`, and additive migration `20261223003633_AddAccountingIntegrationAuditLogs`.
- [x] **11.2 — Readiness, Activation/Deactivation Workflow, `CutoverDate` Lock & Sales Return Guard**
  - Added `AccountingIntegrationContracts.cs` & `AccountingIntegrationSetupWorkflow.cs` (`sp_getapplock` resource `ClothingStoreERP:ACC-001:AccountingSettings`, `RowVersion` check, active-Admin DB check, all-OFF/all-ON invariant, period & mapping checks incl. `OPENING_BALANCE_EQUITY`, operational document blocker with counts & date ranges, deactivation JE/post-cutover blocker, atomic audit write).
  - Hardened `AccountingStore.SetCutoverDateAsync` under the same `sp_getapplock` to reject changes once any flag is active or integration JEs exist. **Follow-up (2026-12-23):** Extended the same locked check to also reject changes when any `OpeningBalanceRecords` exist or any posted non-integration `OpeningBalance` JE exists (incl. `SourceModule == null`, without treating unrelated `Manual`/`Reversal`/non-OB `Automatic` JEs as opening balances); updated `Accounting_Error_CutoverDateLocked` in both EN-US and `ar-EG`.
  - Hardened `SalesStore.CreateAndApproveReturnAsync` to fail closed (`OriginalJournalEntryNotFound` / `OriginalCostUnavailable`) when the original invoice lacks its posted `InvoiceRevenue`/`InvoiceCogs` JE or captured `CogsAmount`.
- [x] **11.3 — Seed Authorization Split, UI & EN/AR Localization**
  - Removed class-level `[AllowAnonymous]` from `InitialSetupController`; applied `[AllowAnonymous]` only to bootstrap actions and `[Authorize(Policy = "AdminOnly")]` to `POST /seed/accounting-integration`.
  - Added **Accounting Integration Setup** section to `Views/InitialSetup/Index.cshtml` (visible only to authenticated `AdminOnly` users in a valid Seed session) with 1:1 EN-US/ar-EG `SharedResource` keys.
- [x] **11.4 — Unit & Web Security Verification**
  - Added `tests/ClothingStoreERP.UnitTests/Accounting/AccountingIntegrationSetupTests.cs` and made `InitialSetupWebWorkflowTests` hermetic with `EphemeralDataProtectionProvider`. Verified Release build (`0W/0E`), full unit tests, and EN/AR parity.
- [ ] **11.5 — Isolated SQL Server Verification *(Pending `ACC001_APPROVED_TEST_CONNECTION`)***
  - Added `tests/ClothingStoreERP.IntegrationTests/Accounting/AccountingIntegrationSetupSqlTests.cs` gated behind `Acc001SqlServerFact` (`ClothingStoreERP_ACC001_Test`). Not executed in this session because `ACC001_APPROVED_TEST_CONNECTION` is not configured.
