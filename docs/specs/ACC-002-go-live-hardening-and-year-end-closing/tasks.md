# Accounting Go-Live Hardening & Automated Fiscal Year-End Closing — Tasks

**Feature ID:** ACC-002  
**Folder:** `docs/specs/ACC-002-go-live-hardening-and-year-end-closing/`  
**Status:** Completed — Build & Unit Tests Verified (`786/786` passing, `0 Warning(s) / 0 Error(s)`); SQL Server integration test verification pending on host with SQL Server.  
**Source of Truth:** [spec.md](spec.md) · [plan.md](plan.md)

---

## Ordered Implementation Tasks

### [x] ACC-002-T01 — Shared Deterministic Discount Proration
- **Files:** `MoneyValidation.cs`, `InventoryCosting.cs`, `SalesInvoice.cs`
- **Done:** Implemented Hamilton largest-remainder allocation in integer piasters with descending `LineId` tie-breaking; wired into Purchase costing and Sales return effective net line totals.

### [x] ACC-002-T02 — Block Manual Reversal of System & Opening Balance JEs
- **Files:** `PostingEngineContracts.cs`, `AccountingUseCases.cs`, `AccountingPostingEngine.cs`, `AccountingViewModels.cs`
- **Done:** Enforced `AllowSystemEntryReversal: false` on manual reversal use case while keeping module void workflows working; hid reverse form on non-manual entries; blocked `ReversalDate < original.EntryDate`.

### [x] ACC-002-T03 — Opening Balance Cutover, Idempotency & Dual-Party Credit Support
- **Files:** `AccountingEnums.cs`, `SalesEnums.cs`, `CustomerCreditEntry.cs`, `PurchasingEnums.cs`, `SupplierCreditEntry.cs`, `AccountingUseCases.cs`, `AccountingStore.cs`, `OpeningBalances.cshtml`, `accounting.js`
- **Done:** Split `CustomerCredit`/`SupplierCredit` subledger types; added `OpeningBalance` credit entry types and factories; enforced `CutoverDate` equality, `sp_getapplock`, and SHA-256 deterministic `SourceDocumentId`; persisted opening credit entries on cutover date.

### [x] ACC-002-T04 — Subledger Reconciliation Date-Basis Alignment & AR/AP Opening Balances
- **Files:** `AccountingStore.cs`, `ReportsStore.cs`, `DashboardStore.cs`
- **Done:** Included AR/AP opening balance lines across Reconciliation, Party Balances, and Dashboard; aligned credit entries, historical voided payments, and historical stock movements to GL/business `EntryDate` while preserving `ACC-OQ-04`.

### [x] ACC-002-T05 — Sales Report `TopProducts` & Cross-Month Expense Void Alignment
- **Files:** `ReportsStore.cs`, `DashboardStore.cs`, `ExpenseStore.cs`
- **Done:** Applied prorated invoice discounts, approved sales returns, and reversed COGS to `TopProducts`; aligned unfiltered period expense totals with GL Income Statement reversal dates; aligned `AverageOrderValue` (pre-returns) and `TotalCollections` (excluding `CustomerCredit`).

### [x] ACC-002-T06 — Medium & Go-Live Hardening Across Modules
- **Files:** `InventoryStore.cs`, `InventoryUseCases.cs`, `QuantityValidation.cs`, `InventoryController.cs`, `InventoryViewModels.cs`, `Adjust.cshtml`, `inventory.js`, `PurchasingStore.cs`, `PurchasingController.cs`, `SalesStore.cs`, `SalesController.cs`, `AccountingSeedProvisioner.cs`, `AccountingStore.cs`, `AccountingController.cs`, `CatalogUseCases.cs`, `SharedResource.cs`, `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Done:** Required `CutoverDate` on adjustments/stocktakes; synced hidden `ProductId`; cancelled draft transfers on `PostImmediately` failure; blocked zero-rounded converted base quantities; enforced `AllowFractions` on returns; blocked customer credit issuance while unpaid AR remains; validated `NormalBalance` on account remapping; fixed controller `ModelState` checks, pagination, supplier ownership check, unused exchange payment rows, default variant-unit save ordering, and EN/AR localization.

### [x] ACC-002-T07 — Automated Fiscal Year-End Closing (`JournalEntryType.Closing`)
- **Files:** `AccountingEnums.cs`, `JournalEntry.cs`, `AccountingPostingEngine.cs`, `AccountingStore.cs`, `FinancialReportBuilder.cs`, `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Done:** Added `JournalEntryType.Closing = 5`; auto-posts balanced Dec 31 closing entry to `3200 Retained Earnings` on annual period close (handling profit, loss, break-even, empty year); auto-reverses on annual period reopen; excludes closing entries & reversals from Income Statement and Cash Flow Statement; preserves Balance Sheet zero-double-count invariant and Trial Balance `0.00` P&L rollover.

### [x] ACC-002-T08 — Unit Tests & Full Solution Build Verification
- **Files:** `AccountingDomainTests.cs`, `AccountingUseCasesTests.cs`, `InventoryCostingTests.cs`, `InventoryCostingWebTests.cs`, `Phase4FixesTests.cs`, `SalesDomainTests.cs`
- **Done:**
  - `dotnet build ClothingStoreERP.sln --no-restore -p:UseSharedCompilation=false -m:1` → **`0 Warning(s), 0 Error(s)`**
  - `dotnet test tests\ClothingStoreERP.UnitTests\ClothingStoreERP.UnitTests.csproj --no-build --no-restore` → **`Passed: 786, Failed: 0, Skipped: 0`** (22 s)

### [ ] ACC-002-T09 — Host SQL Server Integration Test Verification (Pending Environment Access)
- **Command:** `dotnet test tests\ClothingStoreERP.IntegrationTests\ClothingStoreERP.IntegrationTests.csproj --no-restore`
- **Reason pending:** Sandbox environment has no reachable SQL Server instance; must be executed locally/on staging before final client handover.
