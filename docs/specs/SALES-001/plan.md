# Sales & POS Module — Technical Implementation Plan

**Feature ID:** SALES-001  
**Folder:** `docs/specs/SALES-001/`  
**Status:** All Approved Decisions Applied (UD-01–UD-08, EC-01; Documentation Only; Implementation Not Started)  
**Source of Truth:** [spec.md](spec.md)

> **Reminder:** This plan describes the proposed future implementation. No source code, migrations, tests, or database changes are authorized until `spec.md`, `plan.md`, and `tasks.md` are explicitly approved.

---

## 1. Proposed Architecture

`SALES-001` follows NourERP's existing simplified Clean Architecture / Modular Monolith conventions:

- Single `ApplicationDbContext` in `ClothingStoreERP.Infrastructure.Persistence` (no second DbContext).
- No generic repository and no generic Unit of Work.
- Module-specific store port (`ISalesStore` / `SalesStore`) and application service (`ISalesUseCases` / `SalesUseCases`).
- Discriminated outcome wrappers (`SalesOutcome`, `SalesError`, `SalesResult`, `SalesResult<T>`), matching `Inventory` and `Purchasing`.
- `Domain` remains completely independent of EF Core and Infrastructure.
- `TimeProvider.System` supplies authoritative UTC timestamps.
- Reuse `PagedResult<T>` from `ClothingStoreERP.Application.Inventory`.
- Reuse `QuantityValidation` (`decimal(18,3)`) from `ClothingStoreERP.Domain.Inventory`.
- Reuse `DiscountType` and `MoneyValidation` (`decimal(18,2)`) from `ClothingStoreERP.Domain.Purchasing` directly (avoiding unrelated refactors in `PUR-001`).
- Define a **Sales-specific** `SalesPaymentMethod` enum (`Cash = 1`, `BankTransfer = 2`, `VodafoneCash = 3`, `CustomerCredit = 4`) so Purchasing's `PaymentMethod` enum is **not** modified to accept `CustomerCredit` (UD-06).

### Layer Responsibilities

| Layer | Namespace / Area | Responsibilities |
|---|---|---|
| **Domain** | `ClothingStoreERP.Domain.Sales` | Aggregates, entities, enums, value calculations, invariants, document numbering (`SINV-*`, `SRET-*`, `SPAY-*`). Also extend `InventoryEnums.cs` and `StockMovement.cs` in `ClothingStoreERP.Domain.Inventory` with `SalesIssue` and `SalesReturn`. |
| **Application** | `ClothingStoreERP.Application.Sales` | `SalesContracts.cs` (DTOs, search criteria, commands, results, `ISalesStore`, `ISalesUseCases`), `SalesUseCases.cs` (input validation, normalization, timestamp acquisition, error mapping). |
| **Infrastructure** | `ClothingStoreERP.Infrastructure.Sales` + `Persistence/Configurations/Sales/` | `SalesStore.cs` (EF Core queries, explicit SQL transactions, `sp_getapplock` locking, atomic inventory updates, credit validation), entity configurations, `ApplicationDbContext` `DbSet`s + normalized keys, `DependencyInjection.cs` registration, and a **future** EF Core migration. |
| **Web** | `ClothingStoreERP.Web` | `SalesController` (or split `SalesController` + `CustomersController` under `[Authorize(Policy = "AdminOnly")]`), `SalesViewModels.cs`, Razor views under `Views/Sales/`, `wwwroot/js/sales-pos.js` + `wwwroot/css/sales-print.css`, `SidebarNavigation.cs`, `SharedResource.resx` / `SharedResource.ar-EG.resx`. |

---

## 2. Existing Module Integration Points

### 2.1 Catalog (`CAT-001`)
- **Product/Variant validation:** Query `ProductVariants` (joined to `Products`) to confirm existence and `Product.IsActive && ProductVariant.IsActive` at lookup time, draft save, and **again** at final approval/POS completion.
- **POS SKU & Barcode lookup:**
  - **SKU:** Trim, uppercase, match shadow column `NormalizedSku` (`Latin1_General_100_BIN2`) for index seek.
  - **Barcode:** Exact match against `Barcode` where `Barcode IS NOT NULL`. *(Note: `ProductVariant.NormalizeOptionalBarcode` does not trim or uppercase, so trim the scanned input only if exact match fails, or enforce exact barcode match.)*
- **Snapshots:** Store `ProductId`, `ProductVariantId`, `SkuSnapshot`, and unit `UnitPrice` (copied from `ProductVariant.SellingPrice` at sale time) on `SalesInvoiceLine` so future price/SKU changes never alter historical invoices.

### 2.2 Inventory (`INV-001`)
- **Warehouse resolution:** Resolve the single active default warehouse (`IsDefault = true && IsActive = true`), matching `InventoryStore` and `PurchasingStore`. Fail with `DefaultWarehouseMissing` if absent.
- **Extending `InventoryEnums.cs` (minimal additive change):**
  - Add to `StockMovementType`:
    - `SalesIssue = 5`
    - `SalesReturn = 6`
  - Add to `StockMovementSource`:
    - `SalesInvoice = 6`
    - `SalesReturn = 7`
- **Extending `StockMovement.cs` & `StockMovementConfiguration.cs` (minimal additive change):**
  - Add nullable `Guid? SalesInvoiceId` and `Guid? SalesReturnId` properties with `DeleteBehavior.Restrict` FKs to `SalesInvoices` and `SalesReturns`.
  - Add static factory methods `CreateSalesIssue(...)` and `CreateSalesReturn(...)`.
  - Add filtered unique indexes (mirroring Purchasing):
    - `UX_StockMovements_Warehouse_SalesInvoice_Variant` where `[SalesInvoiceId] IS NOT NULL AND [MovementType] = 5`
    - `UX_StockMovements_Warehouse_SalesReturn_Variant` where `[SalesReturnId] IS NOT NULL AND [MovementType] = 6`
- **No duplicate stock mechanism:** `SalesStore` updates `StockBalance` via `balance.ApplyMovement(...)` and appends `StockMovement` rows directly inside the same SQL transaction — the exact pattern established by `PurchasingStore`.
- **Note on missing `StockBalance` rows:** On a sale (`Decrease`), if no `StockBalance` row exists for a variant, available stock is `0m` and the sale fails with `InsufficientStock`. On a return (`Increase`), if the balance row exists, update it; if somehow missing, create it.

### 2.3 Purchasing (`PUR-001`)
- Reuse `DiscountType` and `MoneyValidation` from `ClothingStoreERP.Domain.Purchasing`.
- Do **not** alter `Purchasing`'s `PaymentMethod` enum; `Sales` defines `SalesPaymentMethod` with `CustomerCredit = 4` (UD-06).
- Mirror `PurchasingStore`'s `sp_getapplock`, `TryBeginTransactionAsync`, `RollbackSafelyAsync`, and `DbUpdateConcurrencyException` patterns.

### 2.4 Customers (New in `SALES-001`)
- Because **no Customer module exists** in the repository, `SALES-001` introduces the `Customer` aggregate inside `ClothingStoreERP.Domain.Sales` (matching how `Supplier` lives in `ClothingStoreERP.Domain.Purchasing`).
- **Walk-in Customer:** Represented by nullable `Guid? CustomerId` on `SalesInvoice` (and `SalesPayment` / `SalesReturn`). No synthetic database row required.

---

## 3. Data Model & Relationships

```mermaid
erDiagram
    Customer ||--o{ SalesInvoice : "places (optional for Walk-in)"
    Customer ||--o{ SalesPayment : "makes (optional for Walk-in)"
    Customer ||--o{ SalesReturn : "associated (optional)"
    SalesInvoice ||--|{ SalesInvoiceLine : "contains"
    SalesInvoice ||--o{ SalesPayment : "paid by"
    SalesInvoice ||--o{ SalesReturn : "returned via"
    SalesPayment ||--|{ SalesPaymentAllocation : "split across methods"
    SalesReturn ||--|{ SalesReturnLine : "returns"
    SalesInvoiceLine ||--o{ SalesReturnLine : "referenced by"
    ProductVariant ||--o{ SalesInvoiceLine : "sold as"
    SalesInvoice ||--o{ StockMovement : "SalesIssue (nullable FK)"
    SalesReturn ||--o{ StockMovement : "SalesReturn (nullable FK)"
    SalesReturn ||--o| SalesInvoice : "ExchangeSalesInvoice (nullable FK)"
    Customer ||--o{ CustomerCreditEntry : "immutable credit ledger (UD-06)"
```

### Proposed Entities

1. **`Customer`** (`Customers` table)
   - `Guid Id` (`ValueGeneratedNever`)
   - `string Name` (max 200) + shadow `NormalizedName` (`Latin1_General_100_BIN2`, unique index — or non-unique if duplicate customer names are allowed; note: recommend unique or indexed lookup)
   - `string? Phone` (max 50), `string? Email` (max 254), `string? Address` (max 500), `string? Notes` (max 1000)
   - `decimal CreditLimit` (`decimal(18,2)`, default `0m`, check `>= 0`)
   - `bool IsActive` (default `true`)
   - Audit: `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc?`, `UpdatedByUserId?`
   - Shadow `RowVersion` (`IsRowVersion`)

2. **`SalesInvoice`** (`SalesInvoices` table)
   - `Guid Id` (`ValueGeneratedNever`)
   - `string InvoiceNumber` (max 50, unique index, `SINV-{yyyyMMdd}-{id[..8]}`)
   - `Guid? CustomerId` (nullable for Walk-in Cash Sales, FK Restrict)
   - `SaleType SaleType` (`Cash = 1`, `Credit = 2`)
   - `DateOnly InvoiceDate`
   - `SalesInvoiceStatus Status` (`Draft = 1`, `Approved = 2`, `Cancelled = 3`)
   - `DiscountType DiscountType` (`None = 0`, `FixedAmount = 1`, `Percentage = 2`)
   - `decimal DiscountValue` (`decimal(18,2)`)
   - `decimal Subtotal` (`decimal(18,2)`, gross sum of lines before discounts or after line discounts — clearly defined by `Subtotal = sum(Qty * UnitPrice)`, `LineDiscountTotal`, `InvoiceDiscountAmount`, `DiscountAmount = LineDiscountTotal + InvoiceDiscountAmount`, `FinalTotal = Subtotal - DiscountAmount`)
   - `decimal LineDiscountTotal` (`decimal(18,2)`)
   - `decimal InvoiceDiscountAmount` (`decimal(18,2)`)
   - `decimal DiscountAmount` (`decimal(18,2)`)
   - `decimal FinalTotal` (`decimal(18,2)`)
   - `string Currency` (max 3, `"EGP"`)
   - `string? Notes` (max 1000)
   - Draft initial payment plan (optional, for Draft invoices edited before approval — JSON or child table, or kept simple via `DraftInitialPayment` only if needed; for POS, actual `SalesPayment` is created directly on completion)
   - `Guid? ExchangeForReturnId` (nullable, links replacement sale invoice back to its originating `SalesReturn` per **UD-05**)
   - Audit: `CreatedAtUtc/By`, `UpdatedAtUtc/By`, `ApprovedAtUtc/By`, `CancelledAtUtc/By`
   - Shadow `RowVersion`
   - SQL Check constraints: `Subtotal >= 0`, `DiscountAmount >= 0`, `DiscountAmount <= Subtotal`, `FinalTotal >= 0`, `SaleType != 2 OR CustomerId IS NOT NULL` (Credit requires registered customer!).

3. **`SalesInvoiceLine`** (`SalesInvoiceLines` table)
   - `Guid Id` (`ValueGeneratedNever`)
   - `Guid SalesInvoiceId` (FK Cascade/Restrict consistent with Purchasing — note: `PurchaseInvoiceLine` uses Restrict or Cascade; verify during implementation)
   - `Guid ProductId`, `Guid ProductVariantId` (FK Restrict)
   - `string SkuSnapshot` (max 200)
   - `string ProductNameSnapshot` (max 200 — useful for printing & historical readability)
   - `decimal Quantity` (`decimal(18,3)`, check `> 0`)
   - `decimal UnitPrice` (`decimal(18,2)`, check `>= 0`)
   - `decimal GrossLineTotal` (`decimal(18,2)`)
   - `DiscountType LineDiscountType` (per **UD-03**)
   - `decimal LineDiscountValue` (`decimal(18,2)`)
   - `decimal LineDiscountAmount` (`decimal(18,2)`, check `>= 0` and `<= GrossLineTotal`)
   - `decimal NetLineTotal` (`decimal(18,2)`, check `>= 0`)
   - `DiscountType LineDiscountType` supports both `FixedAmount` and `Percentage` (UD-03).
   - **Unique index `(SalesInvoiceId, ProductVariantId)`** enforcing **UD-08** (no duplicate SKU per invoice; rejected in Domain/Application with `"This item has already been added to the invoice."` and never auto-merged).

4. **`SalesPayment`** (`SalesPayments` table — header for a single payment event, which may be split across multiple methods)
   - `Guid Id` (`ValueGeneratedNever`)
   - `string PaymentNumber` (max 50, unique index, `SPAY-{yyyyMMdd}-{id[..8]}`)
   - `Guid SalesInvoiceId` (FK Restrict)
   - `Guid? CustomerId` (FK Restrict, nullable for Walk-in)
   - `decimal TotalAmount` (`decimal(18,2)`, check `> 0`, equals sum of child method lines)
   - `string Currency` (max 3, `"EGP"`)
   - `DateOnly PaymentDate`
   - `SalesPaymentStatus Status` (`Active = 1`, `Voided = 2`)
   - `string? Notes` (max 1000)
   - Audit: `CreatedAtUtc/By`, `VoidedAtUtc?`, `VoidedByUserId?`, `VoidReason?` (max 500)
   - Shadow `RowVersion`

5. **`SalesPaymentMethodLine`** (`SalesPaymentMethodLines` table — preserves each split payment method)
   - `Guid Id` (`ValueGeneratedNever`)
   - `Guid SalesPaymentId` (FK Restrict/Cascade)
   - `SalesPaymentMethod PaymentMethod` (`Cash = 1`, `BankTransfer = 2`, `VodafoneCash = 3`, `CustomerCredit = 4`)
   - `decimal Amount` (`decimal(18,2)`, check `> 0`)
   - `string? ReferenceNumber` (max 100; always `null` for `Cash` and `CustomerCredit`)

   *Why header + method lines?* A single `SPAY-...` payment event can cleanly split e.g. `500 EGP Cash + 500 EGP BankTransfer` or `200 EGP CustomerCredit + 300 EGP Cash`, each preserving its own method, amount, and optional reference number, and voiding the payment atomically voids the whole `SPAY-...` event with one reason and audit trail (plus reverses any `CustomerCredit` usage via a ledger entry).

6. **`SalesReturn`** (`SalesReturns` table)
   - `Guid Id` (`ValueGeneratedNever`)
   - `string ReturnNumber` (max 50, unique index, `SRET-{yyyyMMdd}-{id[..8]}`)
   - `Guid SalesInvoiceId` (FK Restrict — original approved invoice)
   - `Guid? CustomerId` (FK Restrict — optional; copied from invoice or null)
   - `Guid? ExchangeSalesInvoiceId` (FK Restrict, nullable — links to replacement sale invoice for exchanges per **UD-05**)
   - `DateOnly ReturnDate`
   - `SalesReturnType ReturnType` (`RefundOnly = 1`, `Exchange = 2`)
   - `SalesReturnStatus Status` (`Draft = 1`, `Approved = 2`, `Cancelled = 3` — or direct approval from UI)
   - `string Reason` (max 500)
   - `string? Notes` (max 1000)
   - `decimal TotalReturnAmount` (`decimal(18,2)`, check `>= 0` — always calculated at net discounted selling price per **UD-04**)
   - `decimal CashRefundAmount` (`decimal(18,2)`, default `0m`, check `>= 0`)
   - `decimal CustomerCreditAmount` (`decimal(18,2)`, default `0m`, check `>= 0`)
   - `decimal BalanceReductionAmount` (`decimal(18,2)`, default `0m`, check `>= 0`)
   - Audit: `CreatedAtUtc/By`, `UpdatedAtUtc/By`, `ApprovedAtUtc/By`, `CancelledAtUtc/By`
   - Shadow `RowVersion`

7. **`SalesReturnLine`** (`SalesReturnLines` table)
   - `Guid Id` (`ValueGeneratedNever`)
   - `Guid SalesReturnId`
   - `Guid SalesInvoiceLineId` (FK Restrict)
   - `Guid ProductId`, `Guid ProductVariantId` (FK Restrict)
   - `string SkuSnapshot` (max 200)
   - `decimal Quantity` (`decimal(18,3)`, check `> 0`)
   - `decimal UnitRefundAmount` (`decimal(18,2)`, check `>= 0` — net discounted unit value after line + proportional invoice discount per **UD-04**)
   - `decimal ReturnAmount` (`decimal(18,2)`, check `>= 0`)
   - Unique index `(SalesReturnId, SalesInvoiceLineId)`

8. **`CustomerCreditEntry`** (`CustomerCreditEntries` table — immutable ledger per **UD-06**; **registered customers only per EC-01**)
   - `Guid Id` (`ValueGeneratedNever`)
   - `Guid CustomerId` (FK Restrict, **non-nullable** — enforces at schema level that no `CustomerCreditEntry` can ever be created for a Walk-in customer)
   - `CustomerCreditEntryType EntryType` (`ReturnCredit = 1`, `ExchangeCredit = 2`, `PaymentUsage = 3`, `PaymentVoidReversal = 4`)
   - `CustomerCreditDirection Direction` (`Credit = 1` [addition], `Debit = 2` [usage])
   - `decimal Amount` (`decimal(18,2)`, check `> 0`)
   - `Guid? SalesReturnId` (FK Restrict, nullable)
   - `Guid? SalesPaymentId` (FK Restrict, nullable)
   - `Guid? SalesInvoiceId` (FK Restrict, nullable)
   - `string? Notes` (max 500)
   - `DateTimeOffset OccurredAtUtc`, `string PerformedByUserId`
   - Guarded as immutable in `ApplicationDbContext.SaveChanges` (mirroring `StockMovement`).

### Derived Operational Balances (Source of Truth)
Never store an independently editable balance on `Customer` or `SalesInvoice`:
- **Invoice Paid Total:** `SUM(SalesPayments.TotalAmount)` where `Status == Active` (voided payments excluded per **UD-07**)
- **Invoice Returned Reduction:** `SUM(SalesReturns.BalanceReductionAmount)` where `Status == Approved` (at net discounted value per **UD-04**)
- **Invoice Remaining Balance:** `MAX(0, FinalTotal - TotalReturned - TotalPaid)`
- **Invoice Refundable Cash Cap:** `MAX(0, TotalActivePaid - SUM(PreviousCashRefunds))`
- **Customer Current Outstanding:** Sum of remaining balances across all `Approved` invoices for that customer (UD-02)
- **Customer Available Credit:** `Customer.CreditLimit - CurrentOutstanding`
- **Customer Credit Balance:** `SUM(CustomerCreditEntries.Amount where Credit) - SUM(CustomerCreditEntries.Amount where Debit)` (always `>= 0`, per **UD-06**)

---

## 4. Transaction & Concurrency Strategy

Match `InventoryStore` and `PurchasingStore` exactly using SQL Server `sp_getapplock` (`@LockMode = 'Exclusive'`, `@LockOwner = 'Transaction'`, `@LockTimeout = 30000`):

### Strict Lock Acquisition Order (Prevents Deadlocks)
1. **Customer lock** (when `CustomerId.HasValue` and operation affects credit/outstanding/payments):
   `ClothingStoreERP:Sales:Customer:{customerId:N}`
2. **Sales Invoice lock** (when operating on an existing invoice, payment, void, or return):
   `ClothingStoreERP:Sales:Invoice:{invoiceId:N}`
3. **Inventory Balance locks** (for all affected variants, **distinct and ordered ascending by `Guid`**):
   `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`
   *(Identical resource key format to `InventoryStore` and `PurchasingStore`!)*

Because `PurchasingStore` and `InventoryStore` acquire `Inventory:Balance` locks in ascending `Guid` order and never acquire `Sales:*` locks, deadlocks between modules are eliminated.

### Atomic Operations
- **POS Completion:** Single transaction: validate active variants, no duplicate `ProductVariantId` (UD-08), Walk-in full payment (UD-01) → acquire Customer lock (if registered) → acquire sorted Inventory locks → validate `StockBalance >= Qty` → validate `CreditLimit` if `UnpaidAmount > 0` (UD-02) and `CustomerCreditBalance >= CreditPaymentAmount` (UD-06) → insert `Approved` `SalesInvoice` → deduct `StockBalance` + insert `StockMovement` (`SalesIssue`) → insert `SalesPayment` + `SalesPaymentMethodLine`s (if paid > 0) → insert `CustomerCreditEntry` (`PaymentUsage`) if `CustomerCredit` used → `SaveChangesAsync` → `Commit`.
- **Approve Draft Invoice:** Same lock order and validations as POS completion on the existing `Draft` invoice.
- **Record Customer Payment:** Transaction: acquire Customer lock (if registered) → acquire Invoice lock → recompute remaining balance → reject if `amount > remaining` → validate `CustomerCreditBalance` if `CustomerCredit` used → insert `SalesPayment` + method lines (+ `CustomerCreditEntry` `PaymentUsage` if applicable) → `Commit`.
- **Void Payment:** Transaction: acquire Customer lock (if registered) → acquire Invoice lock → verify `Status == Active` → call `payment.Void(reason, now, userId)` → if any method line was `CustomerCredit`, insert `CustomerCreditEntry` (`PaymentVoidReversal`) to restore credit → `Commit`.
- **Approve Sales Return / Exchange:** Transaction: acquire Customer lock (if registered) → acquire Invoice lock → acquire sorted Inventory locks (returned variants + any exchange replacement variants) → validate returnable qty per line → calculate net discounted return value (**UD-04**) → validate cash refund cap → insert/approve `SalesReturn` → restore stock (`SalesReturn` movement) → for Exchange (**UD-05 & EC-01**), create linked approved replacement `SalesInvoice` (`ExchangeForReturnId` ↔ `ExchangeSalesInvoiceId`), deduct replacement stock (`SalesIssue` movement), collect difference if replacement > returned; if cheaper: for **registered customers**, record `CustomerCreditEntry` (`ExchangeCredit`) or cash refund (capped at amount paid); for **Walk-in customers (`CustomerId == null`)**, issue **cash refund only** (capped at amount actually paid) and **never** create a `CustomerCreditEntry` or customer credit account → `Commit`.

### Optimistic Concurrency Fallback
Shadow `RowVersion` on `Customer`, `SalesInvoice`, `SalesPayment`, `SalesReturn`, and `StockBalance`. Any `DbUpdateConcurrencyException` rolls back and returns `SalesOutcome.Conflict("ConcurrencyConflict")`.

---

## 5. UI Implementation Approach

Follow NourERP's existing Bootstrap + RTL/LTR layout (`_Layout.cshtml`, `_AppSidebar.cshtml`, `SharedResource`):

- **Sidebar Navigation (`SidebarNavigation.cs`):** Add a `"Sales_Title"` group visible to `Admin` with links:
  - POS (`/Sales/Pos`)
  - Sales Invoices (`/Sales/Invoices`)
  - Customers (`/Sales/Customers`)
  - Customer Payments (`/Sales/Payments`)
  - Sales Returns (`/Sales/Returns`)
- **POS Screen (`Views/Sales/Pos.cshtml` + `wwwroot/js/sales-pos.js`):**
  - Fast keyboard/scanner-friendly SKU & Barcode search box calling JSON lookup endpoint (`GET /Sales/LookupVariant?query=...`) that returns variant metadata + current on-hand quantity + selling price.
  - Duplicate SKU/barcode guard (UD-08): if the item already exists in the cart, reject addition immediately and display `"This item has already been added to the invoice."` (never auto-merge).
  - Dynamic cart table: Qty edit, line discount (`FixedAmount` / `Percentage` — UD-03), line net total, remove button.
  - Customer picker (default: Walk-in Customer) showing `CreditLimit`, `CurrentOutstanding`, `AvailableCredit`, and `CustomerCreditBalance` when a registered customer is selected.
  - Sale type toggle (`Cash` / `Credit`, disabled/Cash-only for Walk-in per UD-01).
  - Invoice-level discount (`None` / `FixedAmount` / `Percentage`).
  - Multi-row split payment section (`Cash`, `BankTransfer`, `VodafoneCash`, and `CustomerCredit` for registered customers per UD-06).
  - Real-time totals panel (Subtotal, Discounts, Final Total, Paid, Remaining).
  - Server re-validates **all** prices, duplicate SKUs, discounts, stock, Walk-in full payment, credit limit, and `CustomerCreditBalance` on `POST /Sales/CompletePos` — client math is strictly for display convenience.
- **Sales Invoices (`Invoices.cshtml`, `CreateInvoice.cshtml`, `EditInvoice.cshtml`, `InvoiceDetails.cshtml`):**
  - Filter by Invoice Number, Customer Name, From/To Date.
  - `InvoiceDetails.cshtml` includes A4 print stylesheet (`@media print` in `wwwroot/css/sales-print.css`) and `Print Invoice` button (`window.print()`).
- **Customers (`Customers.cshtml`, `CreateCustomer.cshtml`, `EditCustomer.cshtml`, `CustomerDetails.cshtml`, `CustomerStatement.cshtml`):**
  - Show `CreditLimit`, derived `CurrentOutstanding`, and `AvailableCredit`.
  - Operational Statement with date range filter, debit/credit columns, and running balance.
- **Payments & Returns:** Dedicated Razor views mirroring `Purchasing` list/create/detail/void patterns.

---

## 6. Localization Strategy

- Add `Sales_*` keys to both `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG` default).
- Cover navigation labels, statuses, payment methods, sale types, validation error codes, print headings, and RTL-compatible spacing (`ms-*` / `me-*` Bootstrap logical classes).
- Use `DateDisplayFormat` and `EGP` currency display consistently.

---

## 7. Test Strategy

Mirror existing `ClothingStoreERP.UnitTests` and `ClothingStoreERP.IntegrationTests` structure:

1. **Unit Tests (`tests/ClothingStoreERP.UnitTests/Sales/`):**
   - `SalesDomainTests`: Customer credit limit rules, invoice discount math, line discount math, lifecycle transitions (`Draft -> Approved/Cancelled`, immutable `Approved`), split payment validation, Cash reference clearing, returnable qty invariants, document number formatting.
   - `SalesPersistenceModelTests`: EF Core model metadata verification (table names, `ValueGeneratedNever`, decimal precision `(18,2)` / `(18,3)`, `RowVersion`, check constraints, filtered unique indexes on `StockMovement`, `DeleteBehavior.Restrict`).
   - `SalesUseCasesTests`: Validation, normalization, Walk-in vs registered rules, credit limit rejection, overpayment rejection, void reason requirement.
   - `SalesViewModelTests`: Data annotations, search filters, POS form binding.
2. **SQL Integration Tests (`tests/ClothingStoreERP.IntegrationTests/Sales/`):** *(only during implementation phase, against isolated test DB — never `ClothingStoreERP_Dev`)*
   - Atomic POS completion (success + rollback on failure).
   - Concurrent POS sales competing for the last unit (`sp_getapplock` oversell prevention).
   - Concurrent credit sales competing for limited credit (`sp_getapplock` customer lock).
   - Draft lifecycle isolation (zero stock/payment/outstanding effect).
   - Partial/multiple returns + immediate stock restoration + refund cap enforcement.
   - Payment voiding + credit restoration + operational statement running balance.
3. **UI Integration Tests (`SalesUiIntegrationTests`):**
   - Authorization (`AdminOnly`), antiforgery, Arabic RTL & English LTR rendering, POS lookup & completion, A4 invoice details rendering.

---

## 8. Migration Considerations (Future Implementation Phase)

When approved for implementation:
- Single additive EF Core migration `SalesFoundation` on `ApplicationDbContext`.
- Adds tables: `Customers`, `SalesInvoices`, `SalesInvoiceLines`, `SalesPayments`, `SalesPaymentMethodLines`, `SalesReturns`, `SalesReturnLines`, and `CustomerCreditEntries` (UD-06).
- Alters `StockMovements` to add nullable `SalesInvoiceId` and `SalesReturnId` columns, FKs (`Restrict`), and two filtered unique indexes. No destructive changes to existing tables or data.
- Never apply to `ClothingStoreERP_Dev` without explicit user confirmation.

---

## 9. Risks & Architectural Conflicts

| Risk / Conflict | Impact | Mitigation |
|---|---|---|
| **No existing Customer module** | Sales needs Customer profiles + Credit Limit. | Create `Customer` inside `Sales` (mirroring `Supplier` in `Purchasing`). Keep contract clean if a standalone CRM module is ever extracted. |
| **No Inventory Valuation (FIFO / MWAC)** | Cannot compute COGS or gross margin in Sales V1. | Defer COGS; keep `SalesInvoiceLine` and `StockMovement` extensible for a future valuation/accounting feature. |
| **Barcode normalization asymmetry** | `ProductVariant.Barcode` is not trimmed or uppercased on save, unlike `NormalizedSku`. | Exact match lookup in POS; document that barcode scanners should match stored format. Do not change `CAT-001` behavior inside `SALES-001`. |
| **Deadlock risk across Inventory/Purchasing/Sales** | Simultaneous receipt and sale on overlapping SKUs could deadlock. | Enforce identical `sp_getapplock` resource key format and strict lock order: `Customer` → `Invoice` → sorted `Inventory:Balance` (`Guid` ascending). |
| **Cross-module dependency on `Domain.Purchasing`** | Reusing `DiscountType` and `MoneyValidation` couples `Domain.Sales` to `Domain.Purchasing` (`PaymentMethod` is intentionally *not* shared because Sales adds `CustomerCredit`). | Acceptable short-term to avoid touching `PUR-001` files. Document as a candidate for future extraction into `Domain.Common`. |
