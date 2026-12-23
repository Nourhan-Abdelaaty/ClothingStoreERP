# Accounting Foundation Module — Technical Implementation Plan

**Feature ID:** ACC-001  
**Folder:** `docs/specs/ACC-001-accounting/`  
**Status:** Approved — Final Decisions Applied (Documentation Only; Pending Explicit Approval to Begin Implementation)  
**Source of Truth:** [spec.md](spec.md)

> **Reminder:** This plan describes the proposed future implementation. No source code, migrations, database commands, Seed execution, or tests are authorized until `spec.md`, `plan.md`, and `tasks.md` are reviewed and approved.

---

## 1. Proposed Architecture

`ACC-001` follows NourERP's existing simplified Clean Architecture / Modular Monolith conventions:

- **Single `ApplicationDbContext`** in `ClothingStoreERP.Infrastructure.Persistence` (no second DbContext).
- **No generic repository / no generic Unit of Work** — module-specific store port (`IAccountingStore` / `AccountingStore`) and application services (`IAccountingUseCases` / `AccountingUseCases`, `IAccountingPostingEngine` / `AccountingPostingEngine`).
- **Discriminated outcome wrappers:** `AccountingOutcome`, `AccountingError`, `AccountingResult`, `AccountingResult<T>` matching `Inventory`, `Purchasing`, and `Sales`.
- **`Domain` layer stays EF-independent** with private setters, factory methods, and encapsulated invariants.
- **Reuse existing shared utilities:**
  - `MoneyValidation` (`decimal(18,2)`, `MidpointRounding.AwayFromZero`) from `ClothingStoreERP.Domain.Purchasing`.
  - `PagedResult<T>` from `ClothingStoreERP.Application.Inventory`.
  - `TimeProvider.System` for authoritative single UTC timestamps per operation.
  - `ValueGeneratedNever()` GUID primary keys, `DeleteBehavior.Restrict` on all FKs, shadow `RowVersion` concurrency tokens, and `Latin1_General_100_BIN2` normalized key columns.

### Layer Responsibilities

| Layer | Namespace / Location | Responsibilities |
|---|---|---|
| **Domain** | `ClothingStoreERP.Domain.Accounting` | `Account`, `AccountingPeriod`, `AccountingPeriodAuditLog`, `JournalEntry`, `JournalEntryLine`, `JournalNumberSequence`, `AccountMapping`, `AccountingSettings`, `OpeningBalanceRecord`, enums, rounding/balance invariants, immutability rules. |
| **Application** | `ClothingStoreERP.Application.Accounting` | `AccountingContracts.cs` (DTOs, search criteria, commands, results, `IAccountingStore`, `IAccountingUseCases`), `PostingEngineContracts.cs` (`IAccountingPostingEngine`, `JournalPostingRequest`, `JournalPostingLineRequest`, `JournalReversalRequest`, `PostingResult`), `AccountingUseCases.cs` (validation, orchestration, authorization context). |
| **Infrastructure** | `ClothingStoreERP.Infrastructure.Accounting` + `Persistence/Configurations/Accounting/` | `AccountingStore.cs`, `AccountingPostingEngine.cs` (ambient transaction participation, `sp_getapplock` sequence locking, idempotency, period & balance validation), `AccountingSeedProvisioner.cs` (default COA, mappings, initial fiscal year periods, opt-in via `/seed`), EF Core entity configurations, `ApplicationDbContext` `DbSet`s + immutability guards + normalized keys, `DependencyInjection.cs`, future EF Core migration. |
| **Web** | `ClothingStoreERP.Web` | `AccountingController` (`[Authorize(Policy = "AdminOnly")]`), `AccountingViewModels.cs`, Razor views under `Views/Accounting/`, `wwwroot/js/accounting.js`, `SidebarNavigation.cs`, `SharedResource.resx` / `SharedResource.ar-EG.resx`. |

---

## 2. Proposed Domain Model & Schema Design

```mermaid
erDiagram
    Account ||--o{ Account : parent_of
    Account ||--o{ AccountMapping : mapped_to
    Account ||--o{ JournalEntryLine : posted_to
    AccountingPeriod ||--o{ AccountingPeriod : parent_annual_of
    AccountingPeriod ||--o{ AccountingPeriodAuditLog : audited_by
    AccountingPeriod ||--o{ JournalEntry : contains
    JournalEntry ||--|{ JournalEntryLine : has
    JournalEntry o|--o| JournalEntry : reverses
    JournalEntry ||--o{ OpeningBalanceRecord : anchors
```

### 2.1 Core Entities

1. **`Account`** (`Accounts`)
   - `Id` (`Guid`, PK), `Code` (`nvarchar(30)`, required, trimmed), shadow `NormalizedCode` (`Latin1_General_100_BIN2`, unique `UX_Accounts_NormalizedCode`).
   - `NameEn` (`nvarchar(200)`), `NameAr` (`nvarchar(200)`), `ParentAccountId` (`Guid?`, FK `Restrict`).
   - `AccountType` (`Asset = 1`, `Liability = 2`, `Equity = 3`, `Revenue = 4`, `Expense = 5`).
   - `NormalBalance` (`Debit = 1`, `Credit = 2`).
   - `IsPostable` (`bool`), `IsSystemAccount` (`bool`), `IsActive` (`bool`), `Description` (`nvarchar(500)?`).
   - Audit columns: `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc?`, `UpdatedByUserId?`. Shadow `RowVersion`.
   - **Invariants:** Root accounts have `ParentAccountId == null`; child accounts must match parent `AccountType` (contra accounts allowed under same type with opposite `NormalBalance`); cannot deactivate or change type/code on `IsSystemAccount`; cannot change `IsPostable` from `true` → `false` or change `AccountType`/`NormalBalance` if any posted `JournalEntryLine` references the account.

2. **`AccountingPeriod`** (`AccountingPeriods`)
   - `Id` (`Guid`, PK), `FiscalYear` (`int`), `Month` (`int?` — `null` for Annual, `1..12` for Monthly).
   - `ParentAnnualPeriodId` (`Guid?`, FK `Restrict` — required for Monthly periods).
   - `StartDate` (`DateOnly`), `EndDate` (`DateOnly`).
   - `Status` (`Open = 1`, `Closed = 2`).
   - `ClosedAtUtc?`, `ClosedByUserId?`, `ReopenedAtUtc?`, `ReopenedByUserId?`, `LastReopenReason?` (`nvarchar(500)?`). Shadow `RowVersion`.
   - **Unique Index:** `UX_AccountingPeriods_Year_Month` on `(FiscalYear, Month)` (filtered or treating `Month = 0` sentinel if needed for SQL Server uniqueness).
   - **Check Constraint:** `CK_AccountingPeriods_DateRange` (`[EndDate] >= [StartDate]`).

3. **`AccountingPeriodAuditLog`** (`AccountingPeriodAuditLogs`) — **Immutable**
   - `Id` (`Guid`, PK), `AccountingPeriodId` (`Guid`, FK `Restrict`).
   - `Action` (`Created = 1`, `Closed = 2`, `Reopened = 3`).
   - `Reason` (`nvarchar(500)?`, required for `Reopened`).
   - `PerformedAtUtc` (`DateTimeOffset`), `PerformedByUserId` (`nvarchar(450)`).

4. **`JournalEntry`** (`JournalEntries`)
   - `Id` (`Guid`, PK), `EntryNumber` (`nvarchar(30)?` — **nullable while Draft/Cancelled**, assigned `JE-YYYY-NNNNNN` **on posting**; filtered unique index `UX_JournalEntries_EntryNumber` where `[EntryNumber] IS NOT NULL`).
   - `EntryDate` (`DateOnly`), `FiscalYear` (`int`), `AccountingPeriodId` (`Guid`, FK `Restrict`).
   - `Currency` (`nvarchar(3)`, fixed `"EGP"`).
   - `EntryType` (`Manual = 1`, `Automatic = 2`, `OpeningBalance = 3`, `Reversal = 4`).
   - `Status` (`Draft = 1`, `Posted = 2`, `Cancelled = 3`).
   - `Description` (`nvarchar(500)`), `Notes` (`nvarchar(1000)?`).
   - `TotalDebit` (`decimal(18,2)`), `TotalCredit` (`decimal(18,2)`).
   - **Source Traceability & Idempotency:**
     - `SourceModule` (`nvarchar(50)?`, e.g., `"Purchasing"`, `"Sales"`, `"Inventory"`, `"Accounting"`).
     - `SourceDocumentType` (`nvarchar(50)?`, e.g., `"PurchaseInvoice"`, `"SupplierPayment"`, `"PurchaseReturn"`, `"SupplierRefund"`, `"SupplierCreditSettlement"`).
     - `SourceDocumentId` (`Guid?`), `SourceDocumentNumber` (`nvarchar(100)?`), `PostingKey` (`nvarchar(50)?`, e.g., `"InvoiceApproval"`, `"DiscountAllocation"`, `"PaymentPost"`, `"PaymentVoid"`, `"ReturnApproval"`, `"ReturnDiscountAllocationReversal"`, `"Revenue"`, `"COGS"`).
     - `ReferenceJournalEntryId` (`Guid?`, FK `Restrict` — links `DiscountAllocation` and `DiscountReversal` entries directly to their original `DiscountRecognition` JE without using `ReversalOfJournalEntryId`).
     - `DiscountPostingRole` (`None = 0`, `Recognition = 1`, `Allocation = 2`, `Reversal = 3` — ensures GL Purchase Discount Reports sum `Recognition` minus `Reversal` strictly from posted GL entries and **never** double-count `Allocation` lines or rely on the `5110` clearing balance).
     - Filtered unique index: `UX_JournalEntries_SourceIdempotency` on `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` where `[SourceDocumentId] IS NOT NULL AND [IsReversal] = 0 AND [Status] = 2`.
   - **Reversal Tracking:**
     - `IsReversal` (`bool`), `ReversalOfJournalEntryId` (`Guid?`, FK `Restrict`, filtered unique index `UX_JournalEntries_ReversalOf` where `[ReversalOfJournalEntryId] IS NOT NULL` so a posted JE can be reversed at most once).
     - `ReversalReason` (`nvarchar(500)?`).
   - Audit columns: `CreatedAtUtc`, `CreatedByUserId`, `PostedAtUtc?`, `PostedByUserId?`, `CancelledAtUtc?`, `CancelledByUserId?`. Shadow `RowVersion`.
   - **Immutability Guard:** `ApplicationDbContext.GuardJournalEntryImmutability()` blocks `Modified` or `Deleted` on any `JournalEntry` whose original `Status == Posted` (and any `JournalEntryLine` belonging to a `Posted` entry), plus `AccountingPeriodAuditLog`.

5. **`JournalEntryLine`** (`JournalEntryLines`)
   - `Id` (`Guid`, PK), `JournalEntryId` (`Guid`, FK `Restrict`), `LineNumber` (`int`).
   - `AccountId` (`Guid`, FK `Restrict`), `AccountCodeSnapshot` (`nvarchar(30)`), `AccountNameSnapshot` (`nvarchar(200)`).
   - `Debit` (`decimal(18,2)`), `Credit` (`decimal(18,2)`).
   - `Description` (`nvarchar(500)?`).
   - Optional subledger party references (nullable FKs for subledger reconciliation & Account Ledger filtering): `CustomerId` (`Guid?`), `SupplierId` (`Guid?`).
   - **VAT-ready extensible slots (unused in V1):** `TaxAmount` (`decimal(18,2)?` — default `null`), `TaxCode` (`nvarchar(30)?` — default `null`).
   - **Check Constraints:**
     - `CK_JournalEntryLines_Amounts_NonNegative` (`[Debit] >= 0 AND [Credit] >= 0`)
     - `CK_JournalEntryLines_SingleSide` (`([Debit] > 0 AND [Credit] = 0) OR ([Credit] > 0 AND [Debit] = 0)`)

6. **`JournalNumberSequence`** (`JournalNumberSequences`)
   - `FiscalYear` (`int`, PK, `ValueGeneratedNever()`).
   - `LastNumber` (`int`, required, `>= 0`).
   - `UpdatedAtUtc` (`DateTimeOffset`).
   - Incremented **inside** the posting transaction under `sp_getapplock` resource `ClothingStoreERP:Accounting:Sequence:{fiscalYear}`.

7. **`AccountMapping`** (`AccountMappings`)
   - `Id` (`Guid`, PK), `MappingKey` (`nvarchar(100)`, unique), `AccountId` (`Guid`, FK `Restrict`), `Description` (`nvarchar(300)`), `IsRequired` (`bool`), `UpdatedAtUtc`, `UpdatedByUserId`.

8. **`AccountingSettings`** (`AccountingSettings`)
   - Singleton config row (`Id = 1` or fixed GUID, enforced by CHECK/unique index).
   - `CutoverDate` (`DateOnly?` — explicit start date for accounting postings; null until configured).
   - `FiscalYearStartMonth` (`int`, default `1`).
   - `Currency` (`nvarchar(3)`, fixed `"EGP"`).
   - `IsPurchasingIntegrationActive` (`bool`, default `false`).
   - `IsSalesIntegrationActive` (`bool`, default `false`).
   - `IsInventoryIntegrationActive` (`bool`, default `false`).
   - `UpdatedAtUtc`, `UpdatedByUserId`.

9. **`OpeningBalanceRecord`** (`OpeningBalanceRecords`)
   - Tracks posted opening balance submissions for duplicate prevention & subledger reconciliation (`Id`, `SubledgerType` (`GeneralLedger = 1`, `Customer = 2`, `Supplier = 3`, `Inventory = 4`), `ReferenceEntityId` (`Guid?` — e.g., CustomerId / SupplierId / OpeningBalanceBatchId), `CutoverDate`, `JournalEntryId`, `Amount`, `CreatedAtUtc`, `CreatedByUserId`).
   - Filtered unique index preventing duplicate opening balances per `(SubledgerType, ReferenceEntityId, CutoverDate)`.

---

## 3. Centralized Posting Engine Design (`IAccountingPostingEngine`)

```csharp
public interface IAccountingPostingEngine
{
    Task<PostingResult> PostAsync(
        JournalPostingRequest request,
        CancellationToken cancellationToken);

    Task<PostingResult> ReverseAsync(
        JournalReversalRequest request,
        CancellationToken cancellationToken);

    Task<AccountingResult<Guid>> ResolveAccountIdAsync(
        string mappingKey,
        CancellationToken cancellationToken);
}
```

### Ambient Transaction Behavior
- `AccountingPostingEngine` shares the **scoped `ApplicationDbContext`**.
- When called from inside an operational store's explicit `IDbContextTransaction` (e.g., `PurchasingStore.ApproveInvoiceAsync`), it checks `_dbContext.Database.CurrentTransaction != null` and **enlists in that existing transaction** without starting or committing a nested transaction.
- When called standalone (e.g., posting a Manual JE or Reversal from `AccountingUseCases`), `AccountingStore` opens and commits its own transaction.

### Posting Pipeline (Strict Order)
1. Validate `EntryDate` is non-default and `>= AccountingSettings.CutoverDate`.
2. Resolve `AccountingPeriod` matching `EntryDate` and verify both **Monthly** and parent **Annual** periods are `Open`.
3. Validate idempotency key `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` does not already have a `Posted` non-reversal entry.
4. Resolve all mapping keys (if supplied via mapping key rather than explicit `AccountId`) and verify every target `Account` is `IsActive && IsPostable`.
5. Validate lines: `>= 2` lines, each line single-sided `> 0`, scale `<= 2`, `TotalDebit == TotalCredit`.
6. Acquire transaction-scoped `sp_getapplock` on `ClothingStoreERP:Accounting:Sequence:{fiscalYear}` (`Exclusive`, `Transaction`, timeout `30000ms`).
7. Increment `JournalNumberSequence.LastNumber` and format `JE-{fiscalYear}-{lastNumber:D6}`.
8. Persist `JournalEntry` (`Status = Posted`) and `JournalEntryLine` snapshots with authoritative `TimeProvider` timestamp and actor `UserId`.
9. Return `PostingResult.Success(journalEntryId, entryNumber)` (caller commits transaction).

---

## 4. Purchasing Integration Plan (Phase 4)

### 4.1 Required Additive Changes to `PUR-001` (**Approved — `ACC-OQ-01`, `03`, `04`, `06`, `07`, `08`, `09`**)
- **`SupplierCreditEntry`** (immutable ledger mirroring `Sales.CustomerCreditEntry`): tracks supplier credit issued from over-returned approved invoices, settled against open invoices, or refunded.
- **`SupplierRefund`** (`SREF-{yyyyMMdd}-{id[..8]}`): separate document for cash/bank/VodafoneCash refunds received from a supplier (linked to `SupplierId`, optionally `PurchaseReturnId`).
- **`PurchaseReturnLine` additive cost/discount fields** (preserving existing mandatory `PurchaseInvoiceLineId` FK — **no lot tracking**): `GrossReturnAmount` (`decimal(18,2)`), `ProratedDiscountAmount` (`decimal(18,2)`), and `ReturnAmount` (`decimal(18,2)` = `GrossReturnAmount - ProratedDiscountAmount`, **original net discounted return cost**).
- **`PurchasingStore` integration:** When `AccountingSettings.IsPurchasingIntegrationActive == true`, inject `IAccountingPostingEngine` and invoke inside the **existing** approval/payment/void/return transaction:
  - `ApproveInvoiceAsync` → post **Stage 1 Recognition JE** (`Dr 1130 Subtotal / Cr 2110 FinalTotal / Cr 5110 DiscountAmount`, `PostingKey = "InvoiceApproval"`, `DiscountPostingRole = Recognition`) + when `DiscountAmount > 0`, post **Stage 2 Immediate 100% Allocation JE** (`Dr 5110 DiscountAmount / Cr 1130 DiscountAmount`, `PostingKey = "DiscountAllocation"`, `DiscountPostingRole = Allocation`, `ReferenceJournalEntryId = RecognitionJE.Id`) + if `InitialPaidAmount > 0`, post a **separate** Supplier Payment JE (`PostingKey = "PaymentPost"`) — all within the **same atomic transaction** (**ACC-OQ-01**, **ACC-OQ-03**, **ACC-OQ-08**). Deferred post-sale allocation and lot tracking are **excluded from V1**.
  - `RecordSupplierPaymentAsync` → post payment JE (`PostingKey = "PaymentPost"`).
  - `VoidSupplierPaymentAsync` → post reversing JE dated on the **cancellation (void) date** in an **open** period, retaining `ReversalOfJournalEntryId` referencing the original payment JE (**ACC-OQ-04**).
  - `ApproveReturnAsync` → resolve original net invoice cost via `PurchaseInvoiceLineId` (blocking cleanly with `OriginalCostUnavailable` / `InvalidDiscountBasis` / `InsufficientStock` / `ReturnExceedsReturnableQuantity` — **never** falling back to current MWAC and **zero PPV** per **ACC-OQ-09**), prorate original invoice-level discount onto `PurchaseReturnLine` (final return absorbs penny residual per **ACC-OQ-07**), then post **JE A** (`PostingKey = "ReturnApproval"`, `DiscountPostingRole = Reversal`, `ReferenceJournalEntryId = RecognitionJE.Id`: Dr `2110`/`1140` net + Dr `5110` prorated discount / Cr `1130` gross) and, when prorated discount `> 0`, **JE B** (`PostingKey = "ReturnDiscountAllocationReversal"`, `DiscountPostingRole = Allocation`, `ReferenceJournalEntryId = AllocationJE.Id`: Dr `1130` prorated discount / Cr `5110` prorated discount) — **never** assuming cash refund and **never** mutating posted entries.
  - `SettleSupplierCreditAsync` → post settlement JE (`PostingKey = "CreditSettlement"`).
  - `RecordSupplierRefundAsync` → post refund JE (`PostingKey = "SupplierRefund"`).

### 4.2 Deadlock-Safe Lock Ordering Across Purchasing + Accounting
1. `Supplier` / `PurchaseInvoice` / `PurchaseReturn` / `SupplierPayment` locks.
2. `Inventory:Balance:{warehouseId:N}:{variantId:N}` locks (ascending `Guid` order).
3. `Accounting:Sequence:{fiscalYear}` lock.

### 4.3 Ownership Boundary: Phase 4 (Purchasing Integration) vs. Phase 7 (MWAC Costing)

| Concern | Owned by **Phase 4** (Purchasing Integration) | Owned by **Phase 7** (MWAC Inventory Costing) |
|---|---|---|
| **Primary responsibility** | Purchasing workflows, `SupplierCreditEntry`, `SupplierRefund`, `PurchaseReturnLine` net/discount fields, and posting Purchasing JEs through `IAccountingPostingEngine`. | Inventory cost persistence model (`StockBalance.RemainingValue`, `StockMovement` cost snapshots, `SalesInvoiceLine.CogsAmount`, `SalesReturnLine.ReversedCogsAmount`), MWAC calculation collaborator, and Inventory cost inputs (`TotalValue` + optional `AdjustmentCategory` per `ACC-OQ-10`). |
| **Purchasing JEs** | Stage 1 Recognition + Stage 2 Immediate 100% Allocation + separate Initial Payment JE + void-date reversals + Return JE A & JE B + Credit Settlement + Supplier Refund. | Does **not** alter Purchasing JE rules; consumes Purchasing's authoritative net amounts (`FinalTotal`, `PurchaseReturnLine.ReturnAmount`). |
| **MWAC / `RemainingValue`** | **Must NOT** add `RemainingValue`, compute/store/recalculate MWAC, duplicate costing math, or run `RemainingValue < 0` checks. | Single owner of MWAC blending, Return original-net-cost subtraction, `RemainingValue / RemainingQty` recalculation, zero-qty residual clearing, and `InventoryValueWouldBecomeNegative` guard. |
| **Integration contract** | Exposes exact `PurchaseInvoice` (`Subtotal`, `DiscountAmount`, `FinalTotal`), `PurchaseInvoiceLine` (`AcceptedQuantity`, `UnitPurchasePrice`, `LineTotal`), and `PurchaseReturnLine` (`PurchaseInvoiceLineId`, `GrossReturnAmount`, `ProratedDiscountAmount`, net `ReturnAmount`). | Hooks into `PurchasingStore` approval/return transactions in Phase 7 via a single cohesive costing collaborator (keeping `RemainingValue` and GL `1130` atomically aligned with zero duplicated logic). |
| **Subledger verification** | Phases 4–6 verify Purchasing GL (`1130`, `2110`, `5110`, `1140`) against Purchasing subledgers and Trial Balance while `IsInventoryIntegrationActive == false`. | Phase 7/9 activates full `GL 1130 == SUM(StockBalance.RemainingValue)` reconciliation (`0.00` variance). |

---

## 5. Future Integration Phases (MWAC Costing Prerequisite)

- **Inventory Costing / MWAC Prerequisite (`ACC-OQ-02`, `ACC-OQ-08`, `ACC-OQ-09`, `ACC-OQ-10` — All Approved):** Implement **Moving Weighted Average Cost (MWAC)** blended with **existing on-hand stock quantities & values** using **net discounted acquisition cost** (`FinalTotal` after immediate 100% discount allocation) before activating Sales COGS or Inventory valuation postings.
  - **Persistence additions (Phase 7 migration, additive only):**
    - `StockBalance`: add `RemainingValue` (`decimal(18,2)`, default `0m`), CHECK `[RemainingValue] >= 0`, CHECK `([QuantityOnHand] > 0 OR [RemainingValue] = 0)`. Derived `AverageUnitCost = QuantityOnHand > 0 ? RemainingValue / QuantityOnHand : 0m` (high-precision runtime calculation; never prematurely rounded before multiplying).
    - `StockMovement`: add immutable cost snapshots (`UnitCostSnapshot` `decimal(18,6)?`, `TotalCost` `decimal(18,2)?`, `ValueBalanceAfter` `decimal(18,2)?`). Guarded by existing `GuardStockMovementImmutability()`.
    - `SalesInvoiceLine` / `SalesReturnLine`: add `CogsAmount` (`decimal(18,2)?`) / `ReversedCogsAmount` (`decimal(18,2)?`) for exact Sales Return cost reversal without silent MWAC fallback.
    - `OpeningBalanceBatch` / `ManualAdjustment` / `StocktakeLine`: primary **`TotalValue` (`decimal(18,2)`)** input for Opening Balances, Manual Increases, and zero-stock Stocktake Surpluses (implied unit cost calculated internally per **`ACC-OQ-10`**). Optional **`AdjustmentCategory`** (`Shortage` default → `5210`, `WriteOff` → `5200`) on `ManualAdjustment` Decrease — **no separate Write-Off workflow**.
  - **Complete movement cost-valuation policy:** See `spec.md` §8.10 (covers all 6 `StockMovementType`s and 7 `StockMovementSource`s, zero-qty residual clearing, no silent fallback, `OriginalCostUnavailable` / `CostBasisRequired` / `InventoryValueWouldBecomeNegative` blocking).
  - **Purchase Return:** Subtract original net discounted invoice cost (via `PurchaseInvoiceLineId` — **never** current pooled MWAC, **zero PPV**) and recalculate `MWAC = RemainingValue / RemainingQty`.
  - **Excluded from V1:** Deferred post-sale discount allocation, multi-receipt pool-ratio allocation, lot tracking, warehouse transfers, and independent GRN workflow.
- **Sales Integration (Phase 8 — Approved Design; Not Yet Implemented; Zero Migrations Required):** Requires Phase 7 MWAC (CLOSED). All postings route exclusively through `IAccountingPostingEngine` gated by `AccountingSettings.IsSalesIntegrationActive` (kept `false` during implementation) using existing `AccountMappings` (`1110`, `1111`, `1112`, `1120`, `1130`, `2120`, `4100`, `4110`, `4120`, `5100`) and global lock order (`Customer → Invoice → sorted Inventory:Balance → Accounting:Sequence:{fiscalYear}`):
  - **Task 8.1a (`SalesPostingBuilder.cs`):** Pure static payload builder under `ClothingStoreERP.Application.Sales` mirroring `PurchasingPostingBuilder.cs`. Keys (`<= 41` chars): `InvoiceRevenue`, `InvoiceCogs`, `PaymentPost`, `SalesReturnRevenue`, `SalesReturnCogsReversal`. Omits zero-amount lines, skips zero-total JEs, ensures 100%-discounted invoices still emit `InvoiceCogs` when `COGS > 0.00`, posts combined `DiscountAmount` to `4120` (**UQ-02**), credits `1110` for `CashRefundAmount` (**UQ-01**), and credits `1120` for `BalanceReductionAmount + ExchangeValueApplied` on Exchanges (**C-01**).
  - **Task 8.1b (`SalesStore.cs`):** Inject `IAccountingPostingEngine` into `CompletePosSaleAsync`, `ApproveInvoiceDraftAsync`, `RecordPaymentAsync`, `VoidPaymentAsync` (reversal dated on cancellation date per `ACC-OQ-04`; strict `OriginalJournalEntryNotFound` blocking per **UQ-04**), and `CreateAndApproveReturnAsync` (atomic multi-JE Exchanges with saved `ReversedCogsAmount` and zero MWAC substitution). Roll back and `ChangeTracker.Clear()` on any posting failure.
  - **Task 8.1c (`AccountingStore.cs`):** Fix `GetSubledgerReconciliationAsync` for `1120` (`ACCOUNTS_RECEIVABLE`) to subtract bidirectionally verified `ExchangeOffsetApplied` (**C-02**), preserving full-history reconciliation scope (**UQ-03**).
  - **Known Limitations (Review Before Operational Activation):** **M-02** (temporary historical `asOfDate` drift for voided payments between `PaymentDate` and `VoidDate`) and **M-03** (pre-integration historical data safety, un-scoped cutover filtering, UTC timestamp filter on `CustomerCreditEntry`, and strict `OriginalJournalEntryNotFound` blocking on voiding pre-integration payments).
  - **Verification:** **Task 8.2a** (database-independent unit tests) followed by **Task 8.2b** (SQL Server integration tests on isolated `ClothingStoreERP_ACC001_Test` — **separate authorization required**).
- **Inventory Integration (Phase 9 — Approved Decisions `DEC-09-01`, `DEC-09-02`, `DEC-09-03`; Documentation Only — Not Yet Implemented):**
  - Requires Phase 7 MWAC costing (CLOSED). Reuses all 5 seeded `AccountMappings` (`INVENTORY` `1130`, `OPENING_BALANCE_EQUITY` `3900`, `INVENTORY_ADJUSTMENT` `5200`, `INVENTORY_SHORTAGE` `5210`, `INVENTORY_SURPLUS` `5220`) and `UX_JournalEntries_SourceIdempotency`. **No schema migrations planned** unless Task `9.0` approves an explicit `OpeningBalanceBatch` mode/FK column. All three integration flags remain **`false`** until separately authorized.
  - **1. Posting Builder (`InventoryPostingBuilder.cs` & `InventoryPostingKeys` in `ClothingStoreERP.Application.Inventory`):**
    - `SourceModule = "Inventory"`; keys (`<= 18` chars, safe for `:Reversal` within max 50): `OpeningBalancePost`, `ManualAdjustment`, `StocktakeSurplus`, `StocktakeShortage`.
    - Builds balanced requests using logical mapping keys only (zero hardcoded account codes). `EntryDate` derives from `DateOnly.FromDateTime(operationTimestampUtc.UtcDateTime)`.
    - **Zero-total skip & multi-JE Stocktake:** Returns `null` / skips any posting group whose total equals `0.00` (never emits zero-value JEs). A single `StocktakeSession` groups non-zero surplus lines into `StocktakeSurplus` (`Dr 1130 / Cr 5220`) and non-zero shortage lines into `StocktakeShortage` (`Dr 5210 / Cr 1130`), cleanly producing **0, 1, or 2 immutable JEs** inside one transaction via distinct `PostingKey`s.
  - **2. Centralized Engine Integration (`InventoryStore.cs`):**
    - Inject `IAccountingPostingEngine`, read `AccountingSettings.IsInventoryIntegrationActive` inside the active `IDbContextTransaction`, and skip GL posting while `false`.
    - When `true`, post atomically inside the ambient transaction, map failures via `MapPostingFailure`, and roll back + call `_dbContext.ChangeTracker.Clear()` on any failure (closed period, cutover violation, missing/inactive mapping, duplicate key, lock failure, DB error).
    - **No reversal workflow:** `INV-001` §R1 keeps `OpeningBalanceBatch`, `StockMovement`, and posted `StocktakeSession` immutable; corrections use compensating `ManualAdjustment` movements.
    - **Legacy uncosted stock safety:** `StockBalance` already throws `InvalidInventoryCostStateException` (`QuantityOnHand > 0 && RemainingValue <= 0`); `InventoryStore` rolls back with `Conflict("InvalidInventoryCostState")` and zero GL entry.
  - **3. Opening Balance Ownership & Cross-Workflow Guard (`DEC-09-01` — Option A + Option 1 Approved; Task `9.0` Complete):**
    - **No schema migration authorized.** Standardize `OpeningBalanceRecord.ReferenceEntityId` (`OpeningBalanceSubledgerType.Inventory`) to mean **`WarehouseId`**.
    - **Three date scenarios in `InventoryStore.ExecuteOpeningBalanceBatchAsync` (when `IsInventoryIntegrationActive == true`):**
      - **Pre-cutover (`entryDate < CutoverDate`):** Operational inventory only (`OpeningBalanceBatch`, `StockBalance`, `StockMovement`). Skips `InventoryPostingBuilder.BuildOpeningBalanceBatchRequest` and `IAccountingPostingEngine.PostAsync` completely (zero GL entry; intentional and complete).
      - **At cutover (`entryDate == CutoverDate`):** Rejected before any operational write with `Conflict("OpeningBalanceOwnedByAccounting")`. `AccountingStore.PostOpeningBalancesAsync` exclusively owns cutover GL posting.
      - **Post-cutover (`entryDate > CutoverDate`, Option 1):** **Always** rejected before any operational write with `Conflict("OpeningBalanceNotAllowedAfterCutover")`, even if no Accounting `Inventory` `OpeningBalanceRecord` or `JournalEntry` exists. Post-cutover stock additions must use `ManualAdjustment` Increase or `PurchaseInvoice`.
      - `InventoryPostingBuilder.BuildOpeningBalanceBatchRequest` remains as an Application contract only — it is not invoked on the pre-cutover path and cannot authorize post-cutover opening-balance posting.
    - **Symmetric guard in `AccountingStore.PostOpeningBalancesAsync`:** Validates `ReferenceEntityId` references an existing `Warehouse.Id` for `Inventory` lines; fails closed (`OpeningBalanceOwnershipAmbiguous`) on ambiguous/legacy records; blocks cross-cutover duplicates for the same warehouse; fails closed (`InventoryOpeningBalanceAlreadyPostedInGl`) on any posted `Inventory / OpeningBalanceBatch` JE; and blocks duplicate Accounting `OpeningBalance` JEs touching `INVENTORY`. Pre-cutover GL-less operational batches do **not** block cutover posting.
  - **4. Zero-Cost Validation Layering (`DEC-09-02`, Option B):**
    - **Domain (`StockBalance`, `StocktakeLine`):** Keep base `EnsureNonNegative` invariants unchanged so flag-off behavior is never silently altered; negative `TotalValue` (`< 0`) is always rejected.
    - **Application (`InventoryUseCases`):** Continue validating presence (`CostBasisRequired`), non-negativity, max value (`MoneyValidation.MaxValue`), and scale `<= 2`. Do **not** query `AccountingSettings` from Application.
    - **Infrastructure (`InventoryStore`):** Authoritative flag-aware check inside the active transaction when `IsInventoryIntegrationActive == true`: reject `TotalValue <= 0m` (`TotalValueMustBePositive`) for `OpeningBalanceBatch` (`Qty > 0`), `ManualAdjustment` Increase, and zero-stock `StocktakeLine` surplus (`SystemQuantitySnapshot == 0` / `balance.QuantityOnHand == 0`). Zero-variance Stocktake lines remain allowed regardless of `TotalValue`. Zero-value JEs are never created.
    - **Web (`InventoryController`, `InventoryViewModels`):** Zero duplicated business logic; keep `[NonNegativeDecimal]` for immediate negative input feedback and map server-returned `TotalValueMustBePositive` to localized `en-US` / `ar-EG` messages in `LocalizeError`.
  - **5. Stocktake Session-Level Application Lock (`DEC-09-03`):**
    - `StocktakeSession` has **no `RowVersion` column** (`StocktakeSessionConfiguration.cs`), and `CancelStocktakeAsync` currently lacks an explicit transaction.
    - Add `AcquireStocktakeSessionLockAsync(transaction, sessionId, cancellationToken)` acquiring `sp_getapplock` on `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` (`Exclusive`, `Transaction`, timeout `30000ms`), validating result via existing `MapAppLockResult`.
    - **Global Verified Deadlock-Free Lock Hierarchy:**
      1. Workflow-specific lock: Purchasing/Sales module locks, or **`Stocktake Session Lock`** (`ClothingStoreERP:Inventory:Stocktake:{sessionId:N}`) for Inventory Stocktake operations.
      2. `Inventory:Balance:{warehouseId:N}:{variantId:N}` (deduplicated, ascending `Guid`).
      3. `Accounting:Sequence:{fiscalYear}` (inside `AccountingPostingEngine`).
    - Apply to `ExecuteStocktakePostingAsync`, `CancelStocktakeAsync` (wrap in explicit `IDbContextTransaction`), `SaveStocktakeCountsAsync`, and `RefreshStocktakeSnapshotsAsync`. Load/re-verify `session.Status == Draft` **after** acquiring the session lock; on failure (`LockTimeout`, `Cancelled`, `ConcurrencyConflict`, `LockFailed`), roll back and `ChangeTracker.Clear()`.
  - **6. Reconciliation & Authorization Boundaries:**
    - `AccountingStore.GetSubledgerReconciliationAsync` already compares GL `1130` to `SUM(StockBalance.RemainingValue)`. Total `0.00` variance across all history requires all three flags active together; Phase 9 SQL verification checks **`0.00` incremental variance delta** per Inventory workflow.
    - **Database Authorization:** Prior Phase 6–8 access to `localhost / ClothingStoreERP_ACC001_Test` does **not** carry over to Phase 9. Task `9.2b` requires separate explicit user authorization, fail-closed `DB_NAME()` verification, deterministic cleanup, and restoring all three integration flags to `false`.
- **Financial Reporting (Phase 10 — CLOSED):** Income Statement, Balance Sheet, Cash Flow Statement (Indirect Method), Purchase Discount Report UI (`OPT-10-03`), and print CSS (`OPT-10-02`) — **fully specified in [financial-reports-spec.md](financial-reports-spec.md)** (Tasks `10.0`–`10.5` complete & formally closed; zero migrations; verified `3/3` SQL tests on isolated `ClothingStoreERP_ACC001_Test`, `543/543` non-baseline UnitTests, Release build `0W/0E`).

---

## 6. Seed Integration Strategy

Follow the existing centralized `/seed` pattern (`InitialSetupController`) — **no** silent seeding at web startup or on GET requests:
- Add an idempotent **Accounting Foundation Seed** action (`POST /seed/accounting`) backed by `IAccountingSeedProvisioner` that seeds:
  1. Default hierarchical Chart of Accounts (Table §6 of `spec.md`).
  2. Default `AccountMappings`.
  3. Default `AccountingSettings` (with integrations `false` until explicitly cut over and activated).
  4. Initial Annual + 12 Monthly `AccountingPeriods` for the configured fiscal year.

---

## 7. Security, Localization & Testing Strategy

- **Security:** `[Authorize(Policy = "AdminOnly")]` on `AccountingController`, global anti-forgery tokens, `ActiveUserCookieEvents`.
- **Localization:** Add `Accounting_*` keys to **both** `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG` default, RTL). Verified by existing `SharedResourceTests`.
- **Testing:**
  - **Unit Tests** (`tests/ClothingStoreERP.UnitTests/Accounting/`): Domain invariants (balance, single-sided lines, rounding, system account protection, period rules, immutability, sequential numbering format), Posting Engine validation, Account Mapping resolution, Use Cases, ViewModels.
  - **Integration Tests** (`tests/ClothingStoreERP.IntegrationTests/Accounting/`): Guarded SQL Server persistence tests (idempotency unique index, `sp_getapplock` concurrent numbering, rollback atomicity on Purchasing failure, immutability guard, reconciliation queries), Web UI integration tests (`AdminOnly`, RTL/LTR rendering, forms).
  - **Regression:** Existing `Catalog`, `Inventory`, `Purchasing`, `Sales`, `Authentication`, `Layout`, and `Localization` unit & integration suites must remain green.

---

## 8. Implementation Roadmap & Dependencies

| Phase | Name | Depends On | Key Gate / Blocker |
|---|---|---|---|
| **1** | Accounting Domain Foundation | Explicit approval to start coding | Resolved (`ACC-OQ-05`: Jan 1 – Dec 31) |
| **2** | Accounting Application & Posting Contracts | Phase 1 | None |
| **3** | Accounting Infrastructure, Persistence & Seed | Phase 2 | Migration creation & review *(keep `IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, `IsInventoryIntegrationActive = false` until respective phases complete)* |
| **4** | Purchasing Integration with Accounting | Phase 3 | Resolved (`ACC-OQ-01`, `03`, `04`, `06`, `07`, `08`, `09`) |
| **5** | Accounting Web UI (8 Foundation Screens) | Phase 3 (can run parallel with or after Phase 4) | Complete `SharedResource` AR/EN parity |
| **6** | Integration Verification & Reconciliation | Phases 4 & 5 | Isolated SQL Server test DB verification |
| **7** | Inventory Costing (MWAC) Prerequisite | Phase 6 | Resolved (`ACC-OQ-02`, `08`, `09`, `10` — `TotalValue` input, optional `AdjustmentCategory`, zero PPV) |
| **8** | Sales Accounting Integration (incl. COGS, Exchanges & AR Offset Fix) | Phase 7 (CLOSED) | Approved (`C-01`, `C-02`, `UQ-01`–`UQ-04`); zero migrations; review **M-02**/**M-03** before operational activation; SQL tests (`8.2b`) need separate authorization |
| **9** | Inventory Accounting Integration (`DEC-09-01` Option A, `02`, `03`) | Phase 7 (CLOSED) & Phase 8 (CLOSED) | Task `9.0` approved (zero migrations); keep all 3 flags `false`; SQL tests (`9.2b`) need separate explicit authorization |
| **10** | Financial Reports (IS, BS, Cash Flow, Purchase Discount UI, Print CSS) | Phases 1–9 (CLOSED) | **CLOSED** — Tasks `10.0`–`10.5` complete ([financial-reports-spec.md](financial-reports-spec.md)); `DEC-10-01`–`DEC-10-07` & `OPT-10-01`–`OPT-10-04` verified (`3/3` SQL, `543/543` UnitTests, `0W/0E`); zero migrations; all 3 flags `false` |
| **11** | Accounting Integration Setup in `/seed` & Financial Safety Hardening | Phase 10 | Code, additive migration (`20261223003633_AddAccountingIntegrationAuditLogs`), Seed `AdminOnly` split, all-OFF/all-ON invariant, readiness/deactivation guards, `CutoverDate` lock, Sales Return original-JE guard, and UnitTests implemented; isolated SQL test verification pending `ACC001_APPROVED_TEST_CONNECTION` |

> **Sequencing note:** Phase 5 (Accounting Web UI for COA, Periods, Manual JEs, Account Ledger, Trial Balance, Opening Balances) depends only on Phase 3 and can be built and verified independently in parallel with Phase 4. **Moving Weighted Average Cost (MWAC)** is explicitly sequenced **before** Sales COGS and Inventory valuation integration (**ACC-OQ-02**).
