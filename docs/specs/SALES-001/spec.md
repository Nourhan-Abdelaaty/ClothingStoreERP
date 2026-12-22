# Sales & POS Module — Business and Functional Specification

**Feature ID:** SALES-001  
**Folder:** `docs/specs/SALES-001/`  
**Status:** All Approved Decisions Applied (UD-01–UD-08, EC-01; Documentation Only; Pending Final Approval Before Implementation)  
**Module:** Sales & POS (V1)  
**Authority:** This specification records the approved V1 business requirements, repository-verified integration constraints, invariants, deferred items, and approved decisions (UD-01–UD-08, EC-01) for `SALES-001` in `D:\Projects\ClothingStoreERP` (NourERP). It does **not** authorize source-code changes, migrations, package installation, database commands, or implementation.

---

## 1. Business Objective & Scope

`SALES-001` delivers the core **Sales & Point of Sale (POS)** module for NourERP V1 (single-branch clothing store, default currency **EGP**).

### In Scope (V1)
1. **Customers (new foundation inside Sales V1, since none exists yet):** Registered customer profiles with configurable `CreditLimit`, plus anonymous **Walk-in Customer** support for cash sales.
2. **POS Screen:** Fast in-store sale entry with SKU/barcode lookup, quantities, line and invoice discounts, customer selection (registered or walk-in), full/partial/zero payment, split payment methods, and atomic completion.
3. **Sales Invoices Management:** Separate screen to list, search, view, create Draft, edit Draft, approve Draft, cancel Draft, view payments, initiate returns, and print (A4 browser print).
4. **Customer Payments:** Separate screen (and entry points from POS and invoice details) to record payments tied to specific sales invoices, split across multiple payment methods, and `Void Payment` with reason and audit trail.
5. **Sales Returns & Exchanges:** Full and partial returns referencing an approved sales invoice, immediate stock restoration, refund-only and exchange flows (cheaper replacement refunded in cash; higher return value refunded in cash or kept as customer credit).
6. **Operational Customer Statement:** Transaction-driven statement (invoices, payments, voids, returns, adjustments) with running balance and date range filter, independent of the future General Ledger.

### Out of Scope
See Section 14 (Explicitly Deferred from V1).

---

## 2. Existing Solution Context (Verified)

Verified by read-only inspection of `D:\Projects\ClothingStoreERP`:

- **Stack:** .NET 10, ASP.NET Core MVC, Entity Framework Core, SQL Server, ASP.NET Core Identity, Bootstrap, xUnit.
- **Architecture:** Modular Monolith with `Domain`, `Application`, `Infrastructure`, `Web`, `Seed`, `UnitTests`, `IntegrationTests`.
- **Database Context:** Single `ApplicationDbContext` (`IdentityDbContext<ApplicationUser, IdentityRole, string>`) with `builder.ApplyConfigurationsFromAssembly(...)`. Existing migrations:
  - `20261128205347_IdentityFoundationInitial`
  - `20261216150732_CatalogFoundation`
  - `20261219223557_InventoryFoundation`
  - `20261220212957_PurchasingFoundation`
  - `20261220224458_PurchaseInvoiceInitialPayment`
- **Catalog (`CAT-001`):**
  - `Product` (`Guid Id`, `Name`, `IsActive`, `_variants`) and `ProductVariant` (`Guid Id`, shadow `ProductId`, `Sku`, `SellingPrice` `decimal(18,2)`, `Barcode?`, `Size?`, `Color?`, `IsActive`).
  - Unique `NormalizedSku` shadow column (`Latin1_General_100_BIN2`, uppercase trimmed) populated in `ApplicationDbContext.ApplyCatalogNormalizedKeys()`.
  - Filtered unique index on `Barcode` where `[Barcode] IS NOT NULL`. **Note:** `ProductVariant.NormalizeOptionalBarcode` preserves exact value without trimming/uppercasing, so barcode lookup must match accurately (see Section 15 / Risk notes).
  - `ProductVariant` has **no** cost price or inventory valuation field.
  - `Category`/`Brand` use soft delete (`IsDeleted`, `DeletedAtUtc`), whereas `Product`/`ProductVariant`/`Supplier` use `IsActive`.
- **Customers:** **No `Customer` entity, DbSet, table, service, or UI exists yet in the repository.**
- **Inventory (`INV-001`):**
  - Single active default `Warehouse` (`IsDefault = true && IsActive = true`).
  - `StockBalance`: `decimal(18,3)` `QuantityOnHand`, shadow `RowVersion`, `CK_StockBalances_QuantityOnHand_NonNegative`, unique index `(WarehouseId, ProductVariantId)`. Variants with no movement have no `StockBalance` row (effective on-hand = `0m`).
  - `StockMovement`: immutable append-only ledger enforced by private setters and `ApplicationDbContext.GuardStockMovementImmutability()`, explicit nullable FKs (`OpeningBalanceBatchId`, `StocktakeSessionId`, `PurchaseInvoiceId`, `PurchaseReturnId`), and filtered unique indexes per source document.
  - `InventoryEnums.cs`:
    - `StockMovementType`: `OpeningBalance = 1`, `ManualAdjustment = 2`, `PurchaseReceipt = 3`, `PurchaseReturn = 4`
    - `StockMovementSource`: `OpeningBalance = 1`, `ManualAdjustment = 2`, `Stocktake = 3`, `PurchaseInvoice = 4`, `PurchaseReturn = 5`
  - Concurrency: Explicit `IDbContextTransaction` + SQL Server `sp_getapplock` (`Exclusive`, `Transaction`, timeout `30000ms`) on `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}` acquired in ascending `Guid` order.
- **Purchasing (`PUR-001`):**
  - Reusable domain value conventions: `DiscountType` (`None`, `FixedAmount`, `Percentage`), `PaymentMethod` (`Cash = 1`, `BankTransfer = 2`, `VodafoneCash = 3`), `MoneyValidation` (`MaxScale = 2`, `decimal(18,2)`), and `QuantityValidation` (`MaxScale = 3`, `decimal(18,3)`).
  - Document numbering pattern: `PINV-{yyyyMMdd}-{id[..8]}`, `PRET-{yyyyMMdd}-{id[..8]}`, `PAY-{yyyyMMdd}-{id[..8]}`.
  - Lifecycle: `Draft -> Approved` or `Cancelled`, with shadow `RowVersion` and audit columns (`CreatedAtUtc/By`, `UpdatedAtUtc/By`, `ApprovedAtUtc/By`, `CancelledAtUtc/By`).
  - `PurchasingStore` coordinates atomic stock updates inside a single `ApplicationDbContext` transaction using the **same** `sp_getapplock` inventory balance resource keys as `InventoryStore`.
- **Authorization & Localization:**
  - Single policy `"AdminOnly"` (authenticated + role `"Admin"`).
  - Global `AutoValidateAntiforgeryTokenAttribute`.
  - `SharedResource` localization with `ar-EG` (default, RTL) and `en-US` (LTR) via `LanguageCookieRequestCultureProvider`.
  - `SidebarNavigation.Build(user, controller, action)` drives role-gated sidebar groups.

---

## 3. Functional Requirements

### 3.1 Sales Types & Payment Scenarios
- **FR-01:** Support both **Cash Sales** and **Credit Sales** (`SaleType`: `Cash = 1`, `Credit = 2`).
- **FR-02:** At sale completion:
  - For **registered customers**, allow **full payment**, **partial payment**, or **no payment** (zero paid).
  - For **Walk-in Customers** (`CustomerId == null`), **full payment is mandatory** (UD-01).
- **FR-03:** Support multiple subsequent payments against a specific sales invoice's outstanding balance.
- **FR-04:** A sales invoice's payment status is derived (never manually edited): `Unpaid`, `PartiallyPaid`, `Paid`.

### 3.2 Customers & Walk-in Customer
- **FR-05:** Support registered customers (with `Name`, optional `Phone`, `Email`, `Address`, `Notes`, `IsActive`, `CreditLimit`, audit fields).
- **FR-06:** Support anonymous **Walk-in Customer** (`CustomerId == null`) for **Cash Sales** only.
- **FR-07:** **Walk-in Customer Payment Rule (UD-01):** Walk-in customers **must pay the full invoice amount** (`PaidAmount == FinalTotal`). Partial payments and credit sales are **not allowed** for Walk-in customers. The system must prevent completing a Walk-in sale if the full amount has not been paid.
- **FR-08:** **Credit Sales require a registered, active customer** (`CustomerId != null`). Anonymous cash sales must **not** require creating or selecting a registered customer.

### 3.3 Customer Credit Limit & Debt
- **FR-09:** Each registered customer has a configurable `CreditLimit` (`decimal(18,2)`, default `0.00m`, must be `>= 0`).
- **FR-10:** Customer credit view exposes:
  - `CreditLimit` (stored on `Customer`)
  - `CurrentOutstanding` (derived from unpaid balances across all approved sales invoices minus active payments minus applicable return reductions — never independently edited)
  - `AvailableCredit = CreditLimit - CurrentOutstanding`
  - `CustomerCreditBalance` (derived from the separate per-customer `CustomerCreditEntry` ledger — see Section 3.11)
- **FR-11:** **Registered Customer Outstanding Balances (UD-02):** Any unpaid balance on a registered customer's sale becomes customer debt. The outstanding balance is subject to the customer's `CreditLimit`. Prevent completing a sale if the resulting outstanding balance exceeds the customer's available credit.
- **FR-12:** A customer **cannot** complete a sale with an unpaid balance when `CreditLimit <= 0` or when `CurrentOutstanding + UnpaidAmount > CreditLimit`.
- **FR-13:** **Cash sales remain allowed regardless of the customer's credit limit** (when paid in full, `UnpaidAmount == 0`, so credit limit does not block the sale).
- **FR-14:** Subsequent active payments reduce `CurrentOutstanding` and increase `AvailableCredit`. Voiding a payment restores `CurrentOutstanding` and reduces `AvailableCredit`.
- **FR-15:** `CreditLimit` may be increased or decreased at any time without an approval workflow. It may be reduced **below** `CurrentOutstanding`: existing debt remains unchanged, and new sales creating unpaid debt remain blocked until `CurrentOutstanding < CreditLimit` and the new unpaid amount fits within available credit.
- **FR-16:** Credit limit validation must run at **final sale completion / draft approval inside the database transaction** under a customer-level lock to prevent concurrent overselling of credit.

### 3.4 Payment Methods & Split Payments
- **FR-17:** Support `SalesPaymentMethod`: `Cash = 1`, `BankTransfer = 2`, `VodafoneCash = 3`, and `CustomerCredit = 4` (UD-06). *Note: Use a Sales-specific enum so Purchasing's `PaymentMethod` is not polluted with `CustomerCredit`.*
- **FR-18:** Allow a single payment operation (both during POS completion and subsequent customer payments) to be **split across multiple payment methods** (e.g., `500 EGP Cash + 500 EGP BankTransfer`, or combining `CustomerCredit` with `Cash`).
- **FR-19:** Reference number rules:
  - `Cash`: No reference number required (stored as `null` to match Purchasing convention).
  - `BankTransfer`: Optional reference number (max 100 chars).
  - `VodafoneCash`: Optional reference number (max 100 chars).
  - `CustomerCredit`: Registered customers only; no external reference number required (linked directly to the immutable `CustomerCreditEntry` usage transaction). Must not exceed the customer's available `CustomerCreditBalance`.
- **FR-20:** Each payment method line / record preserves: `Amount`, `PaymentDate`, `PaymentMethod`, optional `ReferenceNumber`, related `SalesInvoiceId`, `CustomerId?`, `PaymentNumber`, and audit info (`CreatedAtUtc`, `CreatedByUserId`, void audit if voided).
- **FR-21:** Overpayment beyond the invoice's remaining outstanding balance is strictly rejected.

### 3.5 Discounts & Taxes
- **FR-22:** Support:
  - **Line-level discounts (UD-03):** Both **Fixed Amount** and **Percentage** (`0..100`) per line.
  - **Invoice-level discounts:** Fixed Amount and Percentage (`0..100`).
- **FR-23:** Line discounts cannot exceed gross line total. Total discounts (line + invoice) **cannot exceed** the invoice subtotal. Final total is always `>= 0`.
- **FR-24:** No discount approval workflow, special discount permission, or threshold rules in V1.
- **FR-25:** **Taxes are deferred from V1.** No tax is calculated or charged. Totals equal `Subtotal - DiscountAmount`. Document structure should avoid blocking a future `TaxAmount` column addition.

### 3.6 Sales Invoice Lifecycle & Duplicate Line Rules
- **FR-26:** Lifecycle: `Draft -> Approved` or `Draft -> Cancelled`.
- **FR-27:** Draft invoices:
  - Created via Sales Invoices management screen.
  - Editable (lines, quantities, discounts, customer, notes, optional planned initial payment details).
  - Cancellable (`Draft -> Cancelled`).
  - Do **not** affect inventory (`StockBalance` / `StockMovement`).
  - Do **not** create actual customer payment records (`SalesPayment`).
  - Do **not** affect customer outstanding balance, available credit, or `CustomerCreditEntry` ledger.
  - Do **not** create accounting entries.
- **FR-28:** Approving a Draft invoice executes the same atomic validation, inventory deduction, credit limit validation, customer credit ledger usage (if paid with `CustomerCredit`), and initial payment creation (if any) as POS completion.
- **FR-29:** **Approved invoices cannot be edited, deleted, or directly cancelled.** Corrections must use Sales Return documents. Original approved invoices and their history are preserved immutably.
- **FR-29a:** **Prevent Duplicate SKU Lines (UD-08):**
  - The same Product Variant/SKU **must not** appear more than once in the same Sales Invoice.
  - When a user attempts to add a SKU that already exists on the current invoice (via SKU search, barcode scanning, or any other product selection mechanism), **reject the addition** and display the localized validation message: `"This item has already been added to the invoice."`
  - **Do not automatically merge** duplicate lines and **do not silently ignore** the attempt; the user must update the quantity on the existing line instead.
  - Enforce this rule in the Domain and Application validation layers (and unique SQL index), not only in the UI.

### 3.7 POS Screen & Atomic Completion
- **FR-30:** Dedicated fast POS screen supporting:
  - Search and add products/variants by **SKU** (case-insensitive normalized match).
  - Search and add products/variants by **Barcode** (exact match).
  - Clear rejection message `"This item has already been added to the invoice."` if a duplicate SKU/barcode is added (UD-08).
  - Edit line quantities on existing lines.
  - Apply line discounts (Fixed Amount or Percentage — UD-03).
  - Apply invoice-level fixed or percentage discounts.
  - Select registered customer or anonymous Walk-in Customer.
  - Select Cash or Credit sale type.
  - Record full, partial, or zero payment (full payment mandatory for Walk-in — UD-01) with one or more payment methods including `CustomerCredit` for registered customers (UD-06).
  - Live summary display: subtotal, total discounts, final total, paid amount, remaining balance (plus `CreditLimit`, `CurrentOutstanding`, `AvailableCredit`, and `CustomerCreditBalance` when a registered customer is selected).
  - Complete sale action.
- **FR-31:** POS completion **creates and approves** the invoice in **one atomic database transaction**:
  1. Validate invoice header, lines, no duplicate `ProductVariantId` (UD-08), positive quantities, discounts (UD-03), and Walk-in/registered rules (UD-01).
  2. Validate product and variant exist and are active (`Product.IsActive && ProductVariant.IsActive`).
  3. Acquire transaction-scoped `sp_getapplock` locks (customer lock if registered, then inventory balance locks in ascending `ProductVariantId` order).
  4. Validate stock availability against locked current `StockBalance` (`QuantityOnHand >= Quantity`).
  5. Validate customer credit limit if `UnpaidAmount > 0` (UD-02) and validate `CustomerCreditBalance >= CreditPaymentAmount` if `CustomerCredit` is used (UD-06).
  6. Persist `SalesInvoice` in `Approved` status with generated `SINV-...` number.
  7. Deduct `StockBalance.QuantityOnHand` and insert immutable `StockMovement` (`MovementType = SalesIssue`, `Direction = Decrease`, `SourceType = SalesInvoice`, `SalesInvoiceId = invoice.Id`).
  8. Create actual `SalesPayment` (with split `SalesPaymentMethodLine` rows) if paid amount > 0.
  9. Append immutable `CustomerCreditEntry` debit (`Usage`) transaction if `CustomerCredit` payment method was used (UD-06).
  10. Commit transaction. On **any** failure, roll back completely.

### 3.8 Sales Invoices Management Screen
- **FR-32:** Dedicated screen supporting:
  - List and search by **Invoice Number**, **Customer Name**, and **Date Range** (no unnecessary advanced search).
  - View invoice details (lines, discounts, totals, paid amount, remaining balance, linked payments, linked returns, linked exchanges, stock movement reference).
  - Create Draft invoice.
  - Edit Draft invoice.
  - Approve Draft invoice / Cancel Draft invoice.
  - Access related payments (and trigger Record Payment).
  - Initiate Sales Return / Exchange from an approved invoice.
  - `Print Invoice` action using standard browser print with a clean A4 CSS layout.

### 3.9 Customer Payments & Void Payment
- **FR-33:** Dedicated Customer Payments screen supporting:
  - Select customer and specific approved sales invoice (with remaining balance shown).
  - Record payment amount, date, one or more payment methods (split, including `CustomerCredit` for registered customers), optional reference number (non-Cash / non-CustomerCredit), and notes.
  - View payment history with status (`Active` / `Voided`) and link to invoice.
- **FR-34:** Every subsequent payment must be tied to a **specific** sales invoice. No automatic allocation across multiple invoices in V1.
- **FR-35:** **Void Customer Payments (UD-07):**
  - Payments are **never hard-deleted**. Use `Void Payment`.
  - Requires a non-empty cancellation reason.
  - Preserves the original payment row with `Status = Voided`, `VoidedAtUtc`, `VoidedByUserId`, and `VoidReason`.
  - Excludes voided payments from paid totals and remaining balance calculations.
  - Recalculates customer debt (`CurrentOutstanding`) and `AvailableCredit` excluding voided payments.
  - If a voided payment included a `CustomerCredit` allocation, atomically append a reversing credit ledger entry (`VoidReversal`) in `CustomerCreditEntry` to restore the customer's credit balance.

### 3.10 Sales Returns & Exchanges
- **FR-36:** Support full and partial sales returns, repeatable multiple times against an approved sales invoice.
- **FR-37:** Every return must reference its original approved `SalesInvoice`.
- **FR-38:** The person requesting a return does **not** need to be the same customer recorded on the original invoice.
- **FR-39:** Validate remaining returnable quantity per original `SalesInvoiceLine`: `AlreadyReturnedQty + RequestedReturnQty <= OriginalSoldQty`.
- **FR-40:** **Return Valuation (UD-04):**
  - Calculate returned quantities using the **actual net selling price after applying all applicable line-level and invoice-level discounts**.
  - Partial returns must preserve accurate proportional discount allocation (with rounding remainder absorbed on the final remaining unit/line so total returnable value never exceeds `FinalTotal`).
  - **Never** calculate a refund using the original undiscounted price.
- **FR-41:** Upon return approval (no quarantine/inspection step in V1):
  - Returned quantities **immediately** return to inventory via immutable `StockMovement` (`MovementType = SalesReturn`, `Direction = Increase`, `SourceType = SalesReturn`, `SalesReturnId = return.Id`).
  - Return is atomic with inventory and financial effects (balance reduction / cash refund / customer credit / exchange replacement invoice) inside one transaction.
- **FR-42:** Returns are allowed whether the original invoice is fully paid, partially paid, or unpaid.
- **FR-43:** Return reduces the customer's outstanding balance on the invoice where applicable.
- **FR-44:** Cash refunds **must not exceed** the refundable amount actually paid by the customer, taking all previous refunds into account.
- **FR-45:** Original invoice and all return history are preserved immutably.
- **FR-46:** **Exchanges (UD-05 & EC-01):**
  - Support refund-only returns and product exchanges referencing the original approved sales invoice.
  - When the replacement item(s) are **cheaper** than the returned item(s):
    - For **registered customers** (with a customer account): the positive difference becomes **Customer Credit** (via `CustomerCreditEntry`) or can be **refunded in cash**, subject to the maximum amount actually paid.
    - For **Walk-in customers** (`CustomerId == null`, **EC-01**): the positive difference **must be refunded in cash only**, subject to the maximum amount actually paid. Walk-in customers **cannot** retain the difference as Customer Credit, and no Customer Credit account or `CustomerCreditEntry` ledger row may ever be created for a Walk-in customer.
  - When the replacement item(s) are **more expensive** than the returned item(s): the customer **pays the difference** (using standard payment methods; Walk-in must pay in full per UD-01; registered customer unpaid difference is subject to `CreditLimit` per UD-02).
  - Preserve clear bidirectional links between the return (`SalesReturn`) and the replacement sale invoice (`SalesInvoice.ExchangeForReturnId` / `SalesReturn.ExchangeSalesInvoiceId`), and preserve transactional consistency between the return, replacement sale, inventory movements, and refund.

### 3.11 Customer Credit Ledger (UD-06)
- **FR-47:** Maintain Customer Credit in a **separate per-customer immutable transaction ledger** (`CustomerCreditEntry`). Customer Credit is available **only to registered customers with a customer account** — never to Walk-in customers (**EC-01**).
- **FR-48:** Record every credit **addition** (e.g., from return/exchange excess or voided credit payment reversal) and **usage** (when `CustomerCredit` is used as a payment method on a sales invoice) as a separate transaction row.
- **FR-49:** Preserve the complete transaction history; never hard-delete or mutate ledger rows.
- **FR-50:** Derive `CustomerCreditBalance = SUM(Credits) - SUM(Debits)` (must never go negative; validated under the customer `sp_getapplock`).

### 3.12 Operational Customer Statement
- **FR-51:** Provide an operational Customer Statement screen per registered customer based solely on **approved** operational transactions:
  - Approved sales invoices (debit)
  - Active customer payments (credit)
  - **Voided payments (UD-07):** Displayed in the customer statement, **clearly marked as Voided** (with cancellation reason and date), **without affecting the running balance**.
  - Approved sales returns (credit / balance reduction)
  - Relevant Customer Credit ledger entries (informational / clearly labeled where credit is issued or applied)
- **FR-52:** Columns: Transaction Date, Document Number, Transaction Type, Status (showing `Voided` badge for voided payments), Debit, Credit, Running Balance after each transaction, plus current outstanding balance and current `CustomerCreditBalance` summary.
- **FR-53:** Support date range filtering (with opening balance brought forward before `FromDate`, excluding voided payments from balance sums).
- **FR-54:** Must **not** depend on General Ledger or Accounting tables. Must **not** rely on an independently editable customer balance column.

### 3.13 Document Numbering
- **FR-55:** Unique, non-reused, system-generated numbers matching Purchasing conventions:
  - Sales Invoice: `SINV-{yyyyMMdd}-{id[..8]}`
  - Sales Return: `SRET-{yyyyMMdd}-{id[..8]}`
  - Sales Payment: `SPAY-{yyyyMMdd}-{id[..8]}`
  where `{id[..8]}` is `id.ToString("N")[..8].ToUpperInvariant()`. Enforced by unique SQL indexes.

### 3.14 Printing
- **FR-56:** Invoice details page includes a `Print Invoice` action using standard browser print (`window.print()`) with `@media print` A4 styling. Thermal receipts and printer integrations are deferred.

---

## 4. Business Invariants

1. `Draft` invoices never create `StockMovement`, never modify `StockBalance`, never create `SalesPayment`, never create `CustomerCreditEntry`, and never affect customer `CurrentOutstanding`.
2. `Approved` invoices, `Approved` returns, `CustomerCreditEntry` rows, and `StockMovement` rows are immutable (no edit, delete, or direct cancellation).
3. `StockBalance.QuantityOnHand >= 0` always (negative stock is prohibited in domain, application, and SQL check constraint).
4. Sum of `SalesReturnLine.Quantity` for any `SalesInvoiceLineId` across all approved returns `<= SalesInvoiceLine.Quantity`.
5. For any invoice: `LineDiscountAmount <= GrossLineTotal`, `TotalDiscount <= Subtotal`, and `FinalTotal = Subtotal - TotalDiscount >= 0`.
6. The same `ProductVariantId` (SKU) cannot appear more than once on the same `SalesInvoice` (UD-08); duplicate additions are rejected with `"This item has already been added to the invoice."` and never auto-merged.
7. Walk-in Customer sales (`CustomerId == null`) must always have `SaleType == Cash` and `PaidAmount == FinalTotal` (UD-01).
8. For any registered customer sale with `UnpaidAmount > 0`: at approval/completion time, `Customer.CreditLimit > 0` and `CurrentOutstanding + UnpaidAmount <= Customer.CreditLimit` (UD-02). Fully paid Cash sales remain allowed regardless of `CreditLimit`.
9. For any invoice: total active payments `<= net invoice payable after returns` (no overpayment).
10. `CustomerCreditBalance = SUM(CreditAdditions) - SUM(CreditUsages)` must always be `>= 0` (UD-06). Customer Credit exists only for registered customers; no `CustomerCreditEntry` may ever be created for a Walk-in customer (**EC-01**).
11. For any return cash refund: `CumulativeCashRefunds <= CumulativeNetPaid` on that invoice; return values always use net discounted selling price after line-level and invoice-level discounts (UD-04).
12. Every sales stock movement references either `SalesInvoiceId` or `SalesReturnId` (never both, never neither) and is enforced by filtered unique indexes to prevent duplicate postings.
13. Document numbers (`SINV-*`, `SRET-*`, `SPAY-*`) are globally unique and never reused even if a draft is cancelled or a payment is voided.
14. `SalesPayment` rows are never physically deleted; voiding transitions `Active -> Voided` with a mandatory reason and date, excludes them from customer debt calculations, and displays them marked `Voided` in the customer statement without affecting the running balance (UD-07).

---

## 5. Failure & Concurrency Scenarios

| Scenario | Required Behavior |
|---|---|
| Two POS checkouts simultaneously sell the last 1 unit of SKU X | Serialized by `sp_getapplock` on `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`. First commits; second reads updated balance `0` and fails atomically with `InsufficientStock` conflict. |
| Two sales simultaneously complete using the same Customer Credit balance or limited Credit Limit | Serialized by `sp_getapplock` on `ClothingStoreERP:Sales:Customer:{customerId:N}`. First commits; second re-reads `CurrentOutstanding` and `CustomerCreditBalance` and fails atomically with `CreditLimitExceeded` or `InsufficientCustomerCredit`. |
| Same Draft invoice approved twice concurrently | Serialized by `sp_getapplock` on `ClothingStoreERP:Sales:Invoice:{invoiceId:N}` plus `RowVersion`. Second sees `Status != Draft` and fails with `InvalidInvoiceStatus`. |
| Payment recorded concurrently against the same invoice | Serialized by invoice lock (`ClothingStoreERP:Sales:Invoice:{invoiceId:N}`). Second recalculates remaining balance and rejects if it would overpay. |
| Payment recorded while a payment is being voided or return approved on the same invoice | Serialized by the same invoice lock, preventing inconsistent balances or refunds. |
| POS completion fails during payment save after stock deduction | Entire SQL transaction rolls back; no approved invoice, no stock deduction, no movement, no payment persisted. |
| Multi-line invoice deadlocks with Purchasing receipt on same variants | Both acquire `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}` locks in **ascending `Guid` order**, and document/customer locks before inventory locks (fixed lock hierarchy). |
| Inactive Product or Variant submitted during Draft approval or POS completion | Validation fails before committing; transaction rolls back. |
| SQL `sp_getapplock` timeout or deadlock | Mapped to `SalesOutcome.Conflict` (`LockTimeout` / `ConcurrencyConflict`) with localized retry message. |

---

## 6. Authorization & Localization

- **Authorization:** Use existing `[Authorize(Policy = "AdminOnly")]` on Sales & Customers controllers and global `AutoValidateAntiforgeryTokenAttribute`. No new cashier roles or discount permissions in V1.
- **Localization:** All labels, validation errors, statuses, navigation items, and print headers must be localized in `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG` default, RTL layout). Dates follow `DateDisplayFormat`. Currency displays `EGP`.

---

## 7. Accounting Integration Boundary & Inventory Valuation Dependency

### 7.1 Accounting Integration Boundary
Accounting is implemented separately via the centralized **Accounting Posting Engine** (`ACC-001` Phase 8). `SALES-001` business rules (`UD-01`–`UD-08`, `EC-01`) remain unchanged, and `SALES-001` **must not** independently construct GL entries or own GL balances. It preserves all data needed for centralized posting:
- Approved sales invoices (gross subtotal, line & invoice discounts combined as `DiscountAmount` for `4120` per `ACC-001` **UQ-02**, net total, sale type, customer, date, document number, and Phase 7 captured `CogsAmount`).
- Active customer payments and split payment methods/references.
- Payment voids (with cancellation date, reason, and audit trail — reversal dated on cancellation date per `ACC-OQ-04`, strict `OriginalJournalEntryNotFound` blocking once Sales accounting integration is active per **UQ-04**).
- Approved sales returns (returned lines, net discounted amounts, cash refunds always crediting `1110` `CASH_ON_HAND` in V1 per **UQ-01**, customer credit created, and Phase 7 saved `ReversedCogsAmount` with no current MWAC substitution).
- Exchanges (bidirectional links with `ExchangeValueApplied` credited to `1120` `ACCOUNTS_RECEIVABLE` inside `SalesReturnRevenue` per `ACC-001` **C-01** — no fake payment or `CustomerCreditEntry` created for the offset; AR reconciliation subtracts verified `ExchangeOffsetApplied` per **C-02**).
- Linked immutable `StockMovement` rows.

> **Operational activation gate:** All three accounting integration flags (`IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, `IsInventoryIntegrationActive`) remain `false` until explicitly authorized. Known limitations `M-02` (temporary historical reconciliation drift for voided payments between `PaymentDate` and `VoidDate`) and `M-03` (pre-integration historical data safety and full-history reconciliation scope per **UQ-03**) must be reviewed before enabling Sales Accounting Integration operationally.

### 7.2 Inventory Valuation Dependency (Critical)
`PUR-001` deferred FIFO / Moving Weighted Average Cost (MWAC) valuation. `ProductVariant` currently stores **only `SellingPrice`**, with no cost price field or valuation ledger.

- **Impact:** Sales V1 **cannot** compute accurate Cost of Goods Sold (COGS) or gross profit margins yet.
- **V1 Policy:** Do **not** invent or implement a cost valuation method in `SALES-001`. Keep `SalesInvoiceLine` and `StockMovement` extensible (future optional cost snapshot / valuation link via the future Accounting / Valuation feature) without fabricating cost numbers.

---

## 8. Explicitly Deferred from V1

- Hold Sale / Resume Sale.
- Cashier shifts and cash drawer management.
- Cashier-specific roles or new authentication capabilities.
- Discount approval workflows, special discount permissions, or thresholds.
- Sales taxes (VAT / tax lines).
- Thermal receipt layouts and dedicated POS printer integrations.
- Automatic payment allocation across multiple invoices.
- GL-based customer statement and accounting journal posting.
- Stock quarantine / inspection workflow for returned items.
- Advanced search filters or BI reporting dashboards.
- Multi-branch / multi-warehouse sales.
- Inventory cost valuation (FIFO / Weighted Average Cost / COGS).

---

## 9. Acceptance Criteria (Testable Summary)

1. **Cash Walk-in Sale (UD-01):** Completing a POS cash sale with Walk-in Customer and full payment (`Paid == FinalTotal`) succeeds atomically; attempting partial or zero payment or a Credit sale for a Walk-in Customer is rejected with no DB changes.
2. **Registered Customer Debt & Credit Limit (UD-02):** Any unpaid balance on a registered customer's sale counts toward `CurrentOutstanding` and is rejected if `CreditLimit <= 0` or `CurrentOutstanding + UnpaidAmount > CreditLimit`. Fully paid Cash sales succeed regardless of `CreditLimit`.
3. **Credit Limit Reduction:** Reducing `CreditLimit` below `CurrentOutstanding` succeeds, preserves existing debt, and blocks new sales creating unpaid debt until balance drops below the new limit.
4. **Split Payment & Customer Credit (UD-06):** A single payment split across `Cash` + `BankTransfer` + `VodafoneCash` + `CustomerCredit` persists each component with its method, amount, and optional reference number (`null` for `Cash`/`CustomerCredit`). Using `CustomerCredit` writes an immutable debit entry to `CustomerCreditEntry` and rejects amounts exceeding `CustomerCreditBalance`. Overpayment is rejected.
5. **Line & Invoice Discounts (UD-03):** Both Fixed Amount and Percentage line-level discounts and invoice-level discounts calculate accurately and cannot exceed line gross or invoice subtotal.
6. **Duplicate SKU Rejection (UD-08):** Attempting to add an already-present SKU/barcode via SKU search, barcode scan, or any other entry method is rejected without auto-merging and displays `"This item has already been added to the invoice."` The rule is also enforced in Application/Domain validation and via a unique SQL index.
7. **Draft Isolation:** Creating/editing/cancelling a Draft invoice produces zero `StockMovement` rows, zero `SalesPayment` rows, zero `CustomerCreditEntry` rows, and zero change to `StockBalance` or customer `CurrentOutstanding`.
8. **Immutability & Void Payment (UD-07):** Approved invoices cannot be edited, deleted, or cancelled; voiding a payment preserves the record as `Voided` with reason/date, excludes it from customer debt calculations, displays it clearly marked `Voided` on the statement without affecting the running balance, and reverses any `CustomerCredit` allocation.
9. **Concurrent Stock & Credit Protection:** Two concurrent completions competing for insufficient stock or credit result in exactly one success and one conflict failure; `StockBalance` and `CustomerCreditBalance` never go negative.
10. **Partial & Multi Returns with Net Discounted Valuation (UD-04):** Multiple partial returns against an approved invoice succeed up to original sold quantity; refund amounts are always calculated from the net discounted selling price (line + proportional invoice discount), never the undiscounted price. Stock is immediately restored with `SalesReturn` movements.
11. **Refund Cap:** Cash refund exceeding refundable net paid amount (after previous refunds) is rejected.
12. **Exchange (UD-05 & EC-01):** For registered customers, cheaper replacement yields Customer Credit or cash refund (up to refundable paid cap). For Walk-in customers, cheaper replacement is **cash refund only** (capped at amount actually paid) with zero `CustomerCreditEntry` rows created. More expensive replacement collects the difference from the customer; bidirectional links connect the return and replacement sale invoice inside one atomic transaction.
13. **Operational Statement:** Customer statement lists approved invoices, active payments, voided payments (marked `Voided`, no balance effect), and returns in date order with accurate running balance and date-range filtering without any Accounting/GL dependency.
14. **A4 Printing:** Invoice details screen renders a clean A4 printable layout via browser print in both `ar-EG` (RTL) and `en-US` (LTR).

---

## 10. Approved Decisions Log (UD-01–UD-08, EC-01)

All approved business decisions have been incorporated across `spec.md`, `plan.md`, and `tasks.md`:

| ID | Decision | Approved Rule Summary | Status |
|---|---|---|---|
| **UD-01** | Walk-in Customer Payments | Full payment mandatory; no partial payments or credit sales for Walk-in customers. | Approved |
| **UD-02** | Registered Customer Outstanding Balances | Any unpaid balance becomes customer debt subject to `CreditLimit`; Cash sales remain allowed regardless of `CreditLimit`. | Approved |
| **UD-03** | Line Discounts | Support both **Fixed Amount** and **Percentage** discounts at line level. | Approved |
| **UD-04** | Return Valuation | Use actual net selling price after line-level and invoice-level discounts; preserve accurate proportional discount allocation on partial returns; never refund undiscounted price. | Approved |
| **UD-05** | Exchanges | Cheaper replacement: difference becomes Customer Credit or cash refund (capped at amount actually paid). More expensive replacement: customer pays the difference. Preserve clear links between return and replacement sale. | Approved |
| **UD-06** | Customer Credit Ledger | Separate per-customer immutable transaction ledger recording every addition and usage; Customer Credit usable as a payment method on future sales invoices. | Approved |
| **UD-07** | Void Customer Payments | Never hard-delete; keep `Voided` status with reason and date; exclude from debt; display clearly marked as `Voided` in the customer statement without affecting the running balance. | Approved |
| **UD-08** | Duplicate SKU Lines | Reject duplicate Product Variant/SKU lines across all entry methods with `"This item has already been added to the invoice."`; do not auto-merge or silently ignore; enforce in application/business validation. | Approved |
| **EC-01** | Walk-in Exchange Refund | When a Walk-in customer exchanges an item for a cheaper replacement item, the price difference must be refunded in cash only (capped at amount actually paid). No Customer Credit may be retained, and no Customer Credit account or ledger entry may be created for a Walk-in customer. Return, replacement sale, inventory movements, and cash refund must remain transactionally consistent. | Approved |

### Remaining Minor Edge Case Note (Non-Blocking)
- **EC-02 — Cash Sale vs. Unpaid Balance Labeling:** Under **UD-02**, a fully paid Cash Sale is always allowed regardless of `CreditLimit`. If a registered customer has an *unpaid* balance on a `SaleType == Cash` invoice, that unpaid balance becomes customer debt and is blocked if it exceeds `AvailableCredit`. Confirm UI labels make this clear to cashiers during UI implementation.
