# Cross-Module Accounting Integration & Reconciliation — Implementation Plan

**Feature ID:** INT-001  
**Folder:** `docs/specs/INT-001/`  
**Status:** Draft — Pending Review & Approval (No Code or DB Actions Authorized Yet)  
**Source of Truth:** [spec.md](spec.md)

---

## 1. Guiding Principles

- **Complete and verify, do not rebuild:** `ACC-001`, `PUR-001`, `SALES-001`, `INV-001`, and `DASH-001` already implement the centralized `IAccountingPostingEngine`, all three posting builders, MWAC costing, GL-only financial reports, and Dashboard integration.
- **Zero schema migrations:** All verified gaps (**G-01**–**G-06**) can be addressed without modifying the EF Core model or database schema (unless the user explicitly requests a migration for flag audit history or `asOfDate` subledger tables).
- **Strict isolation & flag safety:** All integration testing runs solely against the guarded, isolated SQL Server test database (`ClothingStoreERP_ACC001_Test` via `Acc001SqlServerFactAttribute` with `DB_NAME()` fail-closed verification). All three flags remain `false` outside explicitly authorized test scopes until final operational sign-off.
- **No unapproved mutations:** No Seed execution, migrations, commits, pushes, or operational flag flips.

---

## 2. Architecture & Component Plan

### Phase 1 — Decisions & Minimal Gap Fixes *(Only Those Approved from `spec.md` §4)*

1. **G-02 — Purchase Return Missing Parent JE Guard** *(if approved)*
   - **File:** `src/ClothingStoreERP.Infrastructure/Purchasing/PurchasingStore.cs` (`ApprovePurchaseReturnAsync`)
   - **Change:** When `IsPurchasingIntegrationActive == true`, require `recognitionJeId.HasValue` (fail closed with `OriginalJournalEntryNotFound` and roll back atomically), matching `VoidSupplierPaymentAsync` and `VoidPaymentAsync`. If `proratedDiscountAmount > 0m`, also require `allocationJeId.HasValue` (unless original invoice had zero discount).
   - **Unit Test:** Extend `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingAccountingIntegrationTests.cs` (and SQL check in Phase 2).

2. **G-03 — 100%-Discounted / Zero-Total Purchase Invoice Handling** *(if approved)*
   - **File:** `src/ClothingStoreERP.Application/Purchasing/PurchasingPostingBuilder.cs` (`BuildInvoiceRecognitionRequest`) and `PurchasingStore.cs` (`ApprovePurchaseInvoiceAsync`)
   - **Change:**
     - Return `null` when `invoice.Subtotal <= 0m` (skip zero-total JE, e.g., all-rejected invoice).
     - Omit `ACCOUNTS_PAYABLE` line when `invoice.FinalTotal == 0m` (100%-discounted invoice posts `Dr 1130 Subtotal / Cr 5110 DiscountAmount` followed by Stage 2 `Dr 5110 / Cr 1130 DiscountAmount`, keeping `5110 = 0.00` and inventory net cost `0.00`).
     - Mirror `SalesPostingBuilder.BuildInvoiceRevenueRequest` conventions.
   - **Unit Test:** Extend `PurchasingAccountingIntegrationTests.cs` with 100%-discount and zero-subtotal payloads verifying exact Debit/Credit equality and line omission.

3. **G-01 — Integration Flag Activation Readiness & Control** *(if approved)*
   - **Option A (Recommended Minimal):** Add a read-only **Pre-Activation Readiness Check** + Admin-only flag toggle use case in `IAccountingStore` / `IAccountingUseCases` / `AccountingController` (on `OpeningBalances` or dedicated settings panel):
     - Checks: `CutoverDate` configured, all 19 required `AccountMappings` exist and point to active postable accounts, current fiscal year monthly & annual periods exist and are `Open`, and surfaces warning counts (uncosted positive-stock rows, existing unposted operational docs).
     - Reuses existing `AccountingSettings.SetPurchasingIntegrationActive`, `SetSalesIntegrationActive`, `SetInventoryIntegrationActive` domain methods (already implemented with cutover-date guard!).
     - Zero schema changes; localized `en-US` / `ar-EG` with 1:1 parity.
   - **Option B:** Keep flag toggles out of the Web UI and document an explicit operator SQL activation runbook (post-readiness-check).

4. **G-06 — Dashboard Gross Profit Clarity** *(if approved)*
   - **File:** `src/ClothingStoreERP.Web/Views/Home/Index.cshtml` and `SharedResource.{resx,ar-EG.resx}` (or `DashboardStore.cs` line 616).
   - **Change:** Either clarify the label/tooltip as *Adjusted Gross Profit* (matching `IncomeStatementResult.AdjustedGrossProfit` including Inventory Adjustments) or switch the field to `GrossProfit` (depending on Product Owner preference). Zero financial calculation changes.

5. **G-04 & G-05 — Explicitly Scoped Out of INT-001 (Unless Promoted)**
   - **G-04** (historical `asOfDate` redesign for `CustomerCreditEntry`, `SupplierCreditEntry`, `StockBalance`, voided payments **M-02** / pre-cutover scoping **M-03**): document clearly; defer full redesign to a dedicated future reconciliation-history work item.
   - **G-05** (`Purchasing` Web UI for Supplier Credit Settlement & Supplier Refund): keep deferred unless requested separately.

### Phase 2 — Database-Independent Unit Verification

- Add focused unit tests for any approved fixes (**G-01**, **G-02**, **G-03**, **G-06**).
- Verify `SharedResourceTests` (1:1 `en-US` / `ar-EG` key parity) if any localization keys are added.
- Run Release build (`dotnet build -c Release`) expecting `0` warnings / `0` errors.
- Run non-baseline `ClothingStoreERP.UnitTests` suite (noting the `16` pre-existing `InitialSetupWebWorkflowTests` baseline failures if still present).

### Phase 3 — Comprehensive Isolated SQL Server Integration Test Suite (`INT-001`)

Create a new, strictly guarded integration test class:
`tests/ClothingStoreERP.IntegrationTests/Accounting/CrossModuleAccountingIntegrationSqlTests.cs`

**Safety Guards:**
- Uses `[Acc001SqlServerFact]` enforcing local server, Windows Integrated Security, and `InitialCatalog == "ClothingStoreERP_ACC001_Test"`.
- Calls `Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db)` before any write.
- Captures baseline snapshot counts (JEs, `JournalNumberSequences.LastNumber`, `OpeningBalanceRecords`, `AccountingPeriodAuditLogs`, `StockBalances` legacy uncosted count, and all 3 integration flags == `false`).
- Enables all three integration flags (`IsPurchasingIntegrationActive = 1`, `IsSalesIntegrationActive = 1`, `IsInventoryIntegrationActive = 1`) strictly inside `try { ... } finally { ... }` blocks scoped to the isolated test DB.
- Uses unique per-test SKU/party tags (`int001-{tag}`) and performs deterministic cleanup (or isolated dedicated test run snapshot/cleanup respecting immutable table triggers/guards) — **always restoring all three flags to `false` in `finally`** and verifying zero residual unexpected records.

**Important Test-Isolation Note on Immutable Tables:**
Existing `ACC-001` SQL tests (`AccountingSeedAndPostingSqlTests`, `SalesAccountingSqlTests`, `InventoryAccountingSqlTests`, `FinancialReportsSqlTests`) test against `ClothingStoreERP_ACC001_Test`. Note that `ApplicationDbContext` blocks EF updates/deletes on posted `JournalEntry`, `StockMovement`, `CustomerCreditEntry`, `SupplierCreditEntry`, and `AccountingPeriodAuditLog` rows. The test strategy must choose one of two explicitly authorized cleanup patterns on `ClothingStoreERP_ACC001_Test`:
- **Pattern A (Preferred — True Clean Isolation):** Provision/use a fresh dedicated `INT-001` local SQL Server test database (e.g., `ClothingStoreERP_INT001_Test`, separate from `ClothingStoreERP_ACC001_Test` baseline) created via explicit authorized migrations + `/seed` workflow, leaving `ClothingStoreERP_ACC001_Test` completely untouched — allows testing exact **zero-history cutover**, **all-three-flags-on end-to-end totals**, and **global Dashboard + Financial Reports equality** with `0.00` noise from prior phases!
- **Pattern B (Fallback — Reuse `ClothingStoreERP_ACC001_Test`):** Run incremental-delta assertions and clean up synthetic rows via scoped SQL teardown (matching `FinancialReportsSqlTests`), preserving the `174` baseline JEs and `12` legacy uncosted rows.

*(Recommendation: Ask user to authorize **Pattern A** with a dedicated `ClothingStoreERP_INT001_Test` DB OR **Pattern B** reusing `ClothingStoreERP_ACC001_Test`.)*

**Test Scenarios (All with `IsSalesIntegrationActive = IsPurchasingIntegrationActive = IsInventoryIntegrationActive = true`):**

| Scenario | Workflow Covered | Assertions (Operational + GL + Reports) |
|---|---|---|
| **INT-S01** | **Opening Balances & Cutover Guard** | Accounting posts cutover opening balances (Cash `1110`, Bank `1111`, AR `1120`, Inventory `1130`, AP `2110`, `3900` Equity). Duplicate cutover blocked. `InventoryStore.ExecuteOpeningBalanceBatchAsync` rejected at cutover (`OpeningBalanceOwnedByAccounting`) and post-cutover (`OpeningBalanceNotAllowedAfterCutover`). Zero duplicate `1130`/`3900` posting. |
| **INT-S02** | **Purchase → Inventory → Accounting (with Discount & Initial Payment)** | Purchase Invoice with discount + initial BankTransfer payment → Stage 1 Recognition JE + Stage 2 Allocation JE + separate Initial Payment JE (all in one transaction). MWAC blends with existing stock using net discounted cost. `5110 == 0.00`; `PurchaseDiscountReport == DiscountAmount`; AP `2110` & Inventory `1130` variance `0.00`. Test 100%-discount invoice if **G-03** fixed. |
| **INT-S03** | **Sale → Inventory → Accounting (Cash, Credit, Discounts, Split Payments)** | Registered Credit sale with line + invoice discount (`4120`), Walk-in Cash sale (full payment via AR round-trip), 100%-discounted sale (`InvoiceCogs` still posted!), and split payment (`Cash` + `BankTransfer` + `VodafoneCash`). MWAC decrements & clears to `0.00` on zero quantity. AR `1120`, Cash/Bank, Revenue `4100`, Discounts `4120`, COGS `5100`, Inventory `1130` all match. |
| **INT-S04** | **Purchase Return → Inventory → Accounting (Partial, Multiple, Overpaid Credit, Refund & Settlement)** | Mixed-cost pool purchase return using original net invoice cost (`ACC-OQ-09`, zero PPV), partial + final return absorbing `0.01` residual, linked **JE A** + **JE B** (`5110 == 0.00`, `PurchaseDiscountReport == Recognition - Reversal`). Over-return creates `SupplierCreditEntry` (`1140`), NO assumed cash refund. Separate `SupplierRefund` and `SupplierCreditSettlement` reconcile `2110` & `1140` to `0.00`. Missing parent JE blocks if **G-02** fixed. |
| **INT-S05** | **Sales Return → Inventory → Accounting (Partial, Multiple, Walk-in Cash Only, Customer Credit)** | Registered partial + final return with saved `ReversedCogsAmount` (verified against shifted MWAC — no MWAC substitution!), combined settlement (`AR reduction` + `CashRefund` `1110` + `CustomerCredit` `2120`). Walk-in return cash-only (zero `CustomerCreditEntry`). `1120`, `2120`, `1130`, `4110`, `5100` variance `0.00`. |
| **INT-S06** | **Exchanges & Credit Settlements** | Cheaper exchange (Walk-in cash refund + Registered customer credit), even exchange, and more-expensive exchange (difference paid partly via `CustomerCredit` + Cash). Atomic Return JEs + Replacement Invoice JEs + optional Difference Payment JE. `ExchangeOffsetApplied` keeps AR `1120` & `2120` variance `0.00` (no fake payment). |
| **INT-S07** | **Payment Reversals (Customer & Supplier)** | Void `SupplierPayment` and void `SalesPayment` (including split payment with `CustomerCredit`). Reversal posts on cancellation date (`ACC-OQ-04`) in open period, restores `2120` liability, leaves original JE immutable. Missing original JE fails closed (`OriginalJournalEntryNotFound`). |
| **INT-S08** | **Inventory Adjustments & Stocktake Approval** | `ManualAdjustment` Increase (`TotalValue`, `5220`), Decrease `Shortage` (`5210`), Decrease `WriteOff` (`5200`), zero-cost rejection (`DEC-09-02`). `StocktakeSession` with zero-variance line (no JE), surplus-only, shortage-only, mixed (2 JEs), and Draft cancellation (zero GL). Inventory `1130` variance `0.00`. |
| **INT-S09** | **Duplicate Posting Prevention & Immutability** | Direct retry of `IAccountingPostingEngine.PostAsync` with duplicate `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` returns `DuplicatePosting` without consuming a sequence number. Attempting second reversal returns `AlreadyReversed`. Updating/deleting posted `JournalEntry` throws immutability guard exception. |
| **INT-S10** | **Transaction Rollback & Failure Handling** | Closed monthly period, closed annual period, inactive/missing `AccountMapping`, and `OriginalCostUnavailable` across Purchasing, Sales, and Inventory roll back **both** operational entities/stock movements/credit entries AND GL entries completely (zero orphan rows, `ChangeTracker` clean). |
| **INT-S11** | **Concurrent Operations (Cross-Module)** | Concurrent sales + purchases + stocktake approve-vs-approve + stocktake approve-vs-cancel + parallel manual JE posting on overlapping variants. Verify zero deadlocks, contiguous unique `JE-YYYY-NNNNNN` numbers, non-negative `QuantityOnHand` & `RemainingValue`, and `0.00` Inventory `1130` variance. |
| **INT-S12** | **Dashboard & Financial Reports Parity (All 3 Flags Active)** | Call `IDashboardUseCases.GetSummaryAsync`, `GetSubledgerReconciliationAsync`, `GetTrialBalanceAsync`, `GetIncomeStatementAsync`, `GetBalanceSheetAsync`, `GetCashFlowStatementAsync`, and `GetPurchaseDiscountReportAsync`. Assert: `AllModulesActive == true`, `TrialBalance.IsBalanced`, `BalanceSheet.IsBalanced`, `CashFlowStatement.IsReconciled`, `Dashboard.CashAndBankBalance == BalanceSheet Cash == CashFlow ClosingCash`, `Dashboard.GrossProfit / OperatingExpenses / NetIncome == IncomeStatement`, `Dashboard.SalesSummary.NetSales == IncomeStatement.NetSales`, and every control account variance == `0.00`. |

### Phase 4 — Final Verification & Readiness Sign-Off

1. Verify all `INT-001` tests, Release build (`0W/0E`), and non-baseline UnitTests pass.
2. Verify all test DB integration flags are restored to `false` (and test DB state is clean / matches baseline).
3. Produce the **Final Activation Readiness Checklist** for explicit user approval before enabling any flag on an operational database.
