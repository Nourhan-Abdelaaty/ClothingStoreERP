# Accounting Go-Live Hardening & Automated Fiscal Year-End Closing — Technical Plan

**Feature ID:** ACC-002  
**Folder:** `docs/specs/ACC-002-go-live-hardening-and-year-end-closing/`  
**Status:** Implemented & Verified  
**Zero-Migration Guarantee:** All new enum values (`OpeningBalanceSubledgerType.CustomerCredit = 5`, `SupplierCredit = 6`; `CustomerCreditEntryType.OpeningBalance = 5`; `SupplierCreditEntryType.OpeningBalance = 4`; `JournalEntryType.Closing = 5`) map to existing `int` SQL columns with no enum-range CHECK constraints.

---

## 1. Architectural Decisions

1. **Single-Source Discount Proration (`Domain`)**
   - Placed `MoneyValidation.AllocateProportionalDiscount` in `ClothingStoreERP.Domain.Purchasing.MoneyValidation` so Domain (`SalesInvoice`), Application (`InventoryCosting`), and Infrastructure (`ReportsStore`) share one identical implementation without violating Clean Architecture dependency direction.
   - Integer-piaster Hamilton largest-remainder with `OrderByDescending(Remainder).ThenByDescending(LineId)`.
   - Overflow-safe multiplication path for amounts above `10^12`.

2. **Reversal Boundary Between Manual UI and System Workflows**
   - Added optional `bool AllowSystemEntryReversal = true` on `JournalReversalRequest` so existing internal callers (`SalesStore`, `PurchasingStore`, `ExpenseStore`) require zero changes while `AccountingUseCases.ReverseJournalEntryAsync` explicitly sets `AllowSystemEntryReversal: false`.
   - Added `JournalEntryDetailsViewModel.CanReverse` gate for `EntryType == JournalEntryType.Manual`.

3. **Zero-Migration Subledger Opening Balances & Reconciliation**
   - Credit opening balances (`CustomerCredit`, `SupplierCredit`) persist immutable `CustomerCreditEntry` / `SupplierCreditEntry` rows with `EntryType = OpeningBalance` and `OccurredAtUtc = cutoverDate 00:00Z`.
   - AR/AP opening balances are projected directly from posted, unreversed `JournalEntryType.OpeningBalance` lines in `AccountingStore.GetSubledgerReconciliationAsync`, `ReportsStore.GetPartyBalancesAsync`, and `DashboardStore.LoadBalancesAsync` (avoiding fake invoices).
   - Reconciliation resolves effective business/GL `EntryDate` per entry type and treats voided payments as active prior to their void reversal `EntryDate`.

4. **Year-End Closing Without Breaking Closed Periods**
   - Added internal-only `PostClosingEntryCoreAsync` (takes `IReadOnlyList<ClosingLineSpec>` so `JournalEntryLine.JournalEntryId` always matches the generated entry ID) and `ReverseClosingEntryCoreAsync` on `AccountingPostingEngine`.
   - External callers of `IAccountingPostingEngine.PostAsync` cannot spoof `JournalEntryType.Closing`.
   - Re-closing after reopening uses `SourceDocumentId = auditLog.Id` and checks for unreversed `Closing` JEs, guaranteeing clean multiple close/reopen cycles.
   - Filtering `e.SourceDocumentType != "FiscalYearClosing"` in `GetIncomeStatementAsync` and `GetCashFlowStatementAsync` excludes both the closing entry and its reversal in one SQL-translatable predicate.

---

## 2. File Change Map

| Layer | Files Modified |
|-------|---------------|
| **Domain** | `AccountingEnums.cs`, `JournalEntry.cs`, `QuantityValidation.cs`, `MoneyValidation.cs`, `PurchasingEnums.cs`, `SupplierCreditEntry.cs`, `SalesEnums.cs`, `CustomerCreditEntry.cs`, `SalesInvoice.cs` |
| **Application** | `PostingEngineContracts.cs`, `AccountingUseCases.cs`, `FinancialReportBuilder.cs`, `CatalogUseCases.cs`, `InventoryCosting.cs`, `InventoryUseCases.cs` |
| **Infrastructure** | `AccountingPostingEngine.cs`, `AccountingSeedProvisioner.cs`, `AccountingStore.cs`, `DashboardStore.cs`, `ExpenseStore.cs`, `InventoryStore.cs`, `PurchasingStore.cs`, `ReportsStore.cs`, `SalesStore.cs` |
| **Web** | `AccountingController.cs`, `InventoryController.cs`, `PurchasingController.cs`, `SalesController.cs`, `AccountingViewModels.cs`, `InventoryViewModels.cs`, `OpeningBalances.cshtml`, `Adjust.cshtml`, `accounting.js`, `inventory.js`, `SharedResource.cs`, `SharedResource.resx`, `SharedResource.ar-EG.resx` |
| **Tests** | `AccountingDomainTests.cs`, `AccountingUseCasesTests.cs`, `InventoryCostingTests.cs`, `InventoryCostingWebTests.cs`, `Phase4FixesTests.cs`, `SalesDomainTests.cs` |

---

## 3. Verification Strategy

1. Full solution build: `dotnet build ClothingStoreERP.sln --no-restore -p:UseSharedCompilation=false -m:1` — expect `0 Warning(s) / 0 Error(s)`.
2. Full unit test suite: `dotnet test tests\ClothingStoreERP.UnitTests\ClothingStoreERP.UnitTests.csproj --no-build --no-restore` — expect `786/786` passing.
3. Host-level SQL Server integration test run (not executable inside sandbox without SQL Server connectivity):
   `dotnet test tests\ClothingStoreERP.IntegrationTests\ClothingStoreERP.IntegrationTests.csproj --no-restore`
