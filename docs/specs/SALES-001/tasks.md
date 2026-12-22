# Sales & POS Module — Implementation Tasks

**Feature ID:** SALES-001  
**Folder:** `docs/specs/SALES-001/`  
**Status:** Phases 1–7 Approved & Completed (`SALES-001` Verified on Isolated `ClothingStoreERP_Sales001_Test`)  
**Source of Truth:** [spec.md](spec.md) · [plan.md](plan.md)

> **Execution Gate:** All approved decisions (**UD-01**–**UD-08** and **EC-01**) are incorporated. Do **not** begin any task below until explicit approval is given to start implementation. Work on one phase/task at a time once approved.

---

## Phase 1 — Sales Domain Foundation & Inventory Ledger Extension ✅ (Approved & Completed)

**Goal:** Build the EF-independent Sales domain model and add the minimal additive Sales movement hooks to `Domain.Inventory`.

- **Scope:**
  - Add `SalesEnums.cs` (`SaleType`, `SalesInvoiceStatus`, `SalesPaymentMethod` including `CustomerCredit = 4`, `SalesPaymentStatus`, `SalesReturnType`, `SalesReturnStatus`, `CustomerCreditEntryType`, `CustomerCreditDirection`).
  - Add `Customer.cs` (`CreditLimit` default `0m`, activation toggle, update details, credit-limit update, normalized name comparison key).
  - Add `SalesInvoice.cs` & `SalesInvoiceLine.cs` (`SINV-{yyyyMMdd}-{id[..8]}`, Draft/Approve/Cancel lifecycle, **both `FixedAmount` and `Percentage` line discounts [UD-03]**, invoice-level discounts, Walk-in full-payment invariant **[UD-01]**, no duplicate `ProductVariantId` invariant **[UD-08]**, optional `ExchangeForReturnId` **[UD-05]**, balance calculation helper).
  - Add `SalesPayment.cs` & `SalesPaymentMethodLine.cs` (`SPAY-{yyyyMMdd}-{id[..8]}`, split methods including `CustomerCredit`, Cash/`CustomerCredit` reference clearing, `Void(reason, ...)` **[UD-07]**).
  - Add `SalesReturn.cs` & `SalesReturnLine.cs` (`SRET-{yyyyMMdd}-{id[..8]}`, **net discounted valuation after line + invoice discounts [UD-04]**, returnable qty invariant, refund/credit/balance-reduction fields, optional `ExchangeSalesInvoiceId` **[UD-05]**).
  - Add `CustomerCreditEntry.cs` (immutable per-customer credit ledger entry **[UD-06]**).
  - Extend `Domain/Inventory/InventoryEnums.cs` (`SalesIssue = 5`, `SalesReturn = 6`; source `SalesInvoice = 6`, `SalesReturn = 7`).
  - Extend `Domain/Inventory/StockMovement.cs` with nullable `SalesInvoiceId`, `SalesReturnId`, and factory methods `CreateSalesIssue(...)`, `CreateSalesReturn(...)`.
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Domain/Sales/*`
  - `src/ClothingStoreERP.Domain/Inventory/InventoryEnums.cs`
  - `src/ClothingStoreERP.Domain/Inventory/StockMovement.cs`
- **Dependencies:** Explicit approval to start implementation.
- **Acceptance Criteria:**
  - Zero EF Core references in `Domain`.
  - Purchasing's `PaymentMethod` enum remains unchanged.
  - All invariants (non-negative totals, discount ≤ line/subtotal, Walk-in Cash full payment, no duplicate SKUs, positive quantities/amounts, document number formatting, immutable approved/ledger states) enforced by domain methods.
- **Tests:** `tests/ClothingStoreERP.UnitTests/Sales/SalesDomainTests.cs` + updated `InventoryDomainTests` if needed.

---

## Phase 2 — Sales Application Use Cases & Validation ✅ (Approved & Completed)

**Goal:** Define Sales contracts, store port, result types, and input-validating use cases.

- **Scope:**
  - Add `SalesContracts.cs`: `SalesOutcome`, `SalesError`, `SalesResult`, `SalesResult<T>`, search criteria, input records, read models (including `CustomerCreditSummary` with `CustomerCreditBalance`, `VariantLookupResult`, `CustomerStatementResult`), `ISalesStore`, `ISalesUseCases`.
  - Add `SalesUseCases.cs`: validation and orchestration for Customers, Variant SKU/Barcode lookup, POS completion, Draft Invoice CRUD/Approve/Cancel, Customer Payments & Void Payment, Sales Returns & Exchanges, and Customer Statement.
  - Enforce **UD-08** validation error `"This item has already been added to the invoice."` (no auto-merging) on all invoice/POS line-entry and save paths.
  - Enforce **UD-01** (Walk-in must pay full amount, Cash only) and **UD-02** (any unpaid balance on a registered customer sale becomes debt subject to `CreditLimit`; fully paid Cash sales unaffected by `CreditLimit`).
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Application/Sales/SalesContracts.cs`
  - `src/ClothingStoreERP.Application/Sales/SalesUseCases.cs`
- **Dependencies:** Phase 1.
- **Acceptance Criteria:**
  - All invalid inputs return structured `SalesOutcome.Validation` errors without hitting the store.
  - `TimeProvider` supplies authoritative UTC timestamps.
  - Void reason requirement, net discounted return calculation (**UD-04**), and duplicate SKU rejection (**UD-08**) enforced consistently.
- **Tests:** `tests/ClothingStoreERP.UnitTests/Sales/SalesUseCasesTests.cs`.

---

## Phase 3 — Sales Infrastructure, Persistence & Migration ✅ (Approved & Completed; Migration Not Applied)

**Goal:** Implement EF Core entity configurations, `ApplicationDbContext` integration, `SalesStore` with `sp_getapplock` concurrency/atomicity, DI registration, and the additive `SalesFoundation` migration.

- **Scope:**
  - Add `Persistence/Configurations/Sales/*` (`SalesModelConstants`, `CustomerConfiguration`, `SalesInvoiceConfiguration`, `SalesInvoiceLineConfiguration` with unique `(SalesInvoiceId, ProductVariantId)` **[UD-08]**, `SalesPaymentConfiguration`, `SalesPaymentMethodLineConfiguration`, `SalesReturnConfiguration`, `SalesReturnLineConfiguration`, `CustomerCreditEntryConfiguration` **[UD-06]**).
  - Update `StockMovementConfiguration.cs` for `SalesInvoiceId` / `SalesReturnId` FKs (`Restrict`) and filtered unique indexes.
  - Update `ApplicationDbContext.cs` (`DbSet`s, `ApplySalesNormalizedKeys()`, and `GuardCustomerCreditEntryImmutability()`).
  - Implement `SalesStore.cs` with strict lock order (`Customer` → `Invoice` → sorted `Inventory:Balance`), atomic POS completion, Draft approval, payment recording (including `CustomerCredit` usage), voiding (including `PaymentVoidReversal`), return/exchange approval (with linked replacement invoice **[UD-05]** and net discounted valuation **[UD-04]**), credit calculations, and operational statement query (voided payments shown clearly without balance effect **[UD-07]**).
  - Register `ISalesStore` / `ISalesUseCases` in `DependencyInjection.cs`.
  - Generate EF Core migration `SalesFoundation` (apply only to isolated test DB during verification; never to `ClothingStoreERP_Dev` without explicit confirmation).
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Sales/*`
  - `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Inventory/StockMovementConfiguration.cs`
  - `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs`
  - `src/ClothingStoreERP.Infrastructure/Sales/SalesStore.cs`
  - `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`
  - `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/*`
- **Dependencies:** Phase 2.
- **Acceptance Criteria:**
  - Single `ApplicationDbContext`; no generic repository or Unit of Work.
  - Exact same `sp_getapplock` key format for inventory balances as `InventoryStore` and `PurchasingStore`.
  - Check constraints, `RowVersion`, unique document number indexes, unique `(SalesInvoiceId, ProductVariantId)`, and `DeleteBehavior.Restrict` FKs present.
- **Tests:** `tests/ClothingStoreERP.UnitTests/Sales/SalesPersistenceModelTests.cs`.

---

## Phase 4 — Customers, POS & Sales Invoices Web Implementation ✅ (Approved & Completed)

**Goal:** Deliver the Admin-only MVC UI for Customers, fast POS checkout, Sales Invoices management, A4 printing, sidebar navigation, and full `ar-EG` / `en-US` localization.

- **Scope:**
  - Add `SalesController.cs` (`[Authorize(Policy = "AdminOnly")]`) and `SalesViewModels.cs`.
  - Add POS screen (`Pos.cshtml` + `wwwroot/js/sales-pos.js`) with SKU/Barcode lookup endpoint (`LookupVariant`), **duplicate SKU rejection message `"This item has already been added to the invoice."` (no auto-merge — UD-08)**, line discount controls (`FixedAmount` / `Percentage` — **UD-03**), Walk-in/Customer selector with `CreditLimit`, `CurrentOutstanding`, `AvailableCredit`, and `CustomerCreditBalance`, Walk-in full-payment enforcement (**UD-01**), split payments including `CustomerCredit` (**UD-06**), and atomic `CompletePos`.
  - Add Sales Invoices views (`Invoices.cshtml`, `CreateInvoice.cshtml`, `EditInvoice.cshtml`, `InvoiceDetails.cshtml`) with search (invoice number, customer name, date range), Draft edit/approve/cancel, linked exchange invoices, and A4 print stylesheet (`wwwroot/css/sales-print.css`).
  - Add Customer views (`Customers.cshtml`, `CreateCustomer.cshtml`, `EditCustomer.cshtml`, `CustomerDetails.cshtml`) showing `CreditLimit`, `CurrentOutstanding`, `AvailableCredit`, and `CustomerCreditBalance`.
  - Update `SidebarNavigation.cs` with `Sales_Title` group and icons.
  - Add `Sales_*` keys (including localized `"This item has already been added to the invoice."`) to `SharedResource.resx` and `SharedResource.ar-EG.resx`.
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Web/Controllers/SalesController.cs`
  - `src/ClothingStoreERP.Web/Models/SalesViewModels.cs`
  - `src/ClothingStoreERP.Web/Views/Sales/*`
  - `src/ClothingStoreERP.Web/wwwroot/js/sales-pos.js`
  - `src/ClothingStoreERP.Web/wwwroot/css/sales-print.css`
  - `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs`
  - `src/ClothingStoreERP.Web/Resources/SharedResource.resx`
  - `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx`
- **Dependencies:** Phase 3.
- **Acceptance Criteria:**
  - All POST actions protected by global antiforgery and `AdminOnly`.
  - Clean RTL (`ar-EG`) and LTR (`en-US`) rendering, including A4 browser print layout.
  - Server re-validates all prices, duplicate SKUs, stock, discounts, Walk-in payment, credit limit, and `CustomerCreditBalance` on submit.
- **Tests:** `tests/ClothingStoreERP.UnitTests/Sales/SalesViewModelTests.cs` + updated `SidebarNavigationTests`.

---

## Phase 5 — Customer Payments, Customer Credit Ledger & Statement ✅ (Approved & Completed)

**Goal:** Deliver dedicated Customer Payments management, `Void Payment` with audit reason & credit reversal, and the operational Customer Statement.

- **Scope:**
  - Add Customer Payments views (`Payments.cshtml`, `CreatePayment.cshtml`) supporting invoice selection, split payment methods including `CustomerCredit` (**UD-06**), optional reference for non-Cash / non-CustomerCredit, and `Void Payment` modal/form with mandatory reason (**UD-07**).
  - Link Record Payment & payment history from `InvoiceDetails.cshtml` and `CustomerDetails.cshtml`.
  - Add `CustomerStatement.cshtml` with date range filter, opening balance brought forward, Debit/Credit, Document Number, Transaction Type, Status badge (**showing `Voided` payments clearly without affecting the running balance — UD-07**), current outstanding summary, and `CustomerCreditBalance` ledger view.
  - Add corresponding localization keys.
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Web/Controllers/SalesController.cs`
  - `src/ClothingStoreERP.Web/Views/Sales/Payments.cshtml`, `CreatePayment.cshtml`, `CustomerStatement.cshtml`
  - `src/ClothingStoreERP.Web/Resources/*`
- **Dependencies:** Phase 3 & Phase 4.
- **Acceptance Criteria:**
  - Overpayment and exceeding `CustomerCreditBalance` blocked atomically.
  - Voiding never deletes rows; excludes voided payments from customer debt; restores any `CustomerCredit` allocation via ledger reversal.
  - Statement matches approved operational transactions accurately across date filters and clearly displays voided payments without balance impact.
- **Tests:** Unit & integration tests covering split payments, `CustomerCredit` payment usage, overpayment rejection, voiding + reversal, and statement running balances.

---

## Phase 6 — Sales Returns & Exchanges ✅ (Approved & Completed)

**Goal:** Deliver full/partial Sales Returns and product Exchange workflows with atomic inventory restoration, net discounted valuation, and refund/credit/difference settlement.

- **Scope:**
  - Add Returns views (`Returns.cshtml`, `CreateReturn.cshtml`, `ReturnDetails.cshtml`) initiated from `InvoiceDetails.cshtml` or the Returns list.
  - Support multiple partial returns up to remaining returnable qty per line, always valued at net discounted selling price after line + proportional invoice discounts (**UD-04**).
  - Immediate stock restoration via `SalesReturn` immutable stock movements.
  - Enforce cash refund cap against cumulative net paid minus prior refunds.
  - Support exchange flow (**UD-05 & EC-01**):
    - **Registered customers:** cheaper replacement → Customer Credit (**UD-06**) or cash refund (capped at amount actually paid).
    - **Walk-in customers (`CustomerId == null`):** cheaper replacement → **cash refund only** (capped at amount actually paid); reject any attempt to retain as Customer Credit and never create a `CustomerCreditEntry` or Customer Credit account.
    - **More expensive replacement:** customer pays the difference (Walk-in full payment per **UD-01**).
    - Bidirectional links between `SalesReturn` and replacement `SalesInvoice`, with return, replacement sale, inventory movements, and cash refund committed in one atomic transaction.
  - Add corresponding localization keys.
- **Expected Files / Areas:**
  - `src/ClothingStoreERP.Web/Controllers/SalesController.cs`
  - `src/ClothingStoreERP.Web/Views/Sales/Returns.cshtml`, `CreateReturn.cshtml`, `ReturnDetails.cshtml`
  - `src/ClothingStoreERP.Web/Resources/*`
- **Dependencies:** Phase 3, Phase 4 & Phase 5.
- **Acceptance Criteria:**
  - Returning more than remaining returnable quantity or refunding more than net paid is rejected.
  - Returned items never refund undiscounted prices when discounts were applied.
  - Returned items immediately appear in `StockBalance` and `StockMovements` linked to `SalesReturnId`.
  - Walk-in exchange with cheaper replacement refunds cash only (capped at paid amount) and creates zero `CustomerCreditEntry` rows.
  - Registered customer exchange retains Customer Credit or cash refund option.
  - Replacement sale invoice links bidirectionally to the return and updates stock/payments/refund atomically.
- **Tests:** Unit & integration tests covering partial/repeat discounted returns, refund cap, Walk-in cheaper exchange (cash refund only, no `CustomerCreditEntry`, refund cap), registered customer cheaper exchange (Customer Credit option retained), and more-expensive exchanges.

---

## Phase 7 — Integration, Concurrency & Final Verification ✅ (Verified on Isolated `ClothingStoreERP_Sales001_Test`)

**Goal:** Verify end-to-end atomicity, concurrency safety, UI flows, localization, and full solution build before sign-off.

- **Scope:**
  - Add `tests/ClothingStoreERP.IntegrationTests/Sales/SalesTestSupport.cs`.
  - Add `SalesPersistenceSqlTests.cs`:
    - Atomic POS completion + rollback on mid-operation failure.
    - Concurrent POS sales competing for the last unit (no negative stock).
    - Concurrent sales competing for limited `CreditLimit` or `CustomerCreditBalance`.
    - Duplicate SKU rejection (`UD-08`) at DB/Application level.
    - Concurrent Draft approval & concurrent payment overpayment protection.
    - Multi-return with net discounted valuation (`UD-04`), refund cap, Walk-in cheaper exchange cash-refund-only with zero `CustomerCreditEntry` (`EC-01`), registered customer cheaper exchange with Customer Credit (`UD-05`/`UD-06`), payment voiding + credit reversal (`UD-06`/`UD-07`), and statement accuracy.
    - Verify `exchangeOffsetApplied` handling in `SalesStore.CreateAndApproveReturnAsync` (line 1931) when returning items from a replacement exchange invoice (exchange-of-an-exchange).
  - Add `SalesUiIntegrationTests.cs`:
    - `AdminOnly` enforcement, antiforgery, POS lookup, duplicate SKU feedback, Walk-in full payment, A4 invoice details rendering in `ar-EG` and `en-US`.
  - Run full unit test suite, isolated SQL integration tests, and solution build.
- **Expected Files / Areas:**
  - `tests/ClothingStoreERP.IntegrationTests/Sales/*`
- **Dependencies:** Phases 1–6.
- **Acceptance Criteria:**
  - Solution builds cleanly with zero errors.
  - All Sales unit, SQL integration, and UI integration tests pass on an isolated test DB (never `ClothingStoreERP_Dev`).
  - Existing Catalog, Inventory, and Purchasing tests remain green.

---

## ACC-001 Phase 8 — Sales Accounting Integration Cross-Reference ✅ CLOSED

- **Status:** Formally **CLOSED** on `2026-12-22` (tracked in [`docs/specs/ACC-001-accounting/tasks.md`](../ACC-001-accounting/tasks.md)).
- **Completed Tasks:** `8.1a` (`SalesPostingBuilder.cs`), `8.1b` (`SalesStore.cs` centralized `IAccountingPostingEngine` integration), `8.1c` (`AccountingStore.cs` AR reconciliation `ExchangeOffsetApplied` fix), `8.2a` (`SalesAccountingIntegrationTests.cs` — unit tests passing), `8.2b` (`SalesAccountingSqlTests.cs` — **4/4 passed** on isolated `ClothingStoreERP_ACC001_Test`).
- **Verification Baseline:** `174` JournalEntries, `LastNumber = 170`, `12` legacy uncosted `StockBalances` rows unchanged, `33` `AccountingPeriodAuditLogs` (`13` Created / `10` Closed / `10` Reopened), zero unbalanced/duplicate entries, Release build `0W/0E`, non-baseline UnitTests `478/478` passed (16 known `InitialSetupWebWorkflowTests` failures unchanged).
- **Operational Activation:** `IsSalesIntegrationActive` remains **`false`** (`0`), alongside Purchasing and Inventory flags. Review `ACC-001` known limitations `M-02` and `M-03` before enabling Sales Accounting Integration operationally.
