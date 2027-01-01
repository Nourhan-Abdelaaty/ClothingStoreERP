# Purchasing & Suppliers Module — Business and Functional Specification

**Feature ID:** PUR-001  
**Folder:** `docs/specs/PUR-001/`  
**Status:** Implemented & Extended — Core MVP (Phases 1–6) plus Post-MVP Enhancements (see §14)  
**Module:** Purchasing & Suppliers  
**Authority:** Sections 1–13 preserve the approved PUR-001 Release 1 (MVP) baseline specification. Section 14 documents all features actually implemented beyond the original MVP baseline as verified on `2027-01-01`.

---

## 1. Objective

Define the business requirements, domain model, lifecycles, Inventory integration contract, validation rules, localization requirements, acceptance criteria, and open business decisions for Release 1 (MVP) of the NourERP **Purchasing & Suppliers** module.

PUR-001 enables NourERP administrators to:
1. Maintain a catalog of goods suppliers.
2. Record and approve direct Purchase Invoices (without a Purchase Order) that atomically receive accepted quantities into Inventory.
3. Record and void EGP Supplier Payments tied directly to Purchase Invoices.
4. Record and approve Purchase Returns referencing previously approved Purchase Invoices, atomically reducing Inventory.

The design reuses the existing Product Catalog (`CAT-001`) and Inventory (`INV-001`) modules without duplicating their responsibilities and preserves clean extension points for future Purchase Orders and independent Goods Receiving workflows.

---

## 2. Existing Solution Context (Verified)

Verified by inspecting `D:\Projects\ClothingStoreERP`:

- **Stack:** .NET 10, ASP.NET Core MVC, Entity Framework Core, SQL Server, ASP.NET Core Identity, Bootstrap, xUnit.
- **Architecture:** Modular Monolith with layers `Domain`, `Application`, `Infrastructure`, `Web`, `Seed`, `UnitTests`, `IntegrationTests`.
- **Database Context:** Single `ApplicationDbContext` (`IdentityDbContext<ApplicationUser, IdentityRole, string>`) in `ClothingStoreERP.Infrastructure.Persistence`. Entity configurations are discovered via `builder.ApplyConfigurationsFromAssembly(...)`. Existing migrations:
  - `20261128205347_IdentityFoundationInitial`
  - `20261216150732_CatalogFoundation`
  - `20261219223557_InventoryFoundation`
- **Catalog (`CAT-001`):**
  - `Product` (`Guid Id`, `Name`, `IsActive`, `_variants`) and `ProductVariant` (`Guid Id`, `ProductId` shadow FK, `Sku`, `SellingPrice` as `decimal(18,2)`, `Barcode?`, `Size?`, `Color?`, `IsActive`).
  - Unique `NormalizedSku` (`Latin1_General_100_BIN2`) populated in `ApplicationDbContext.ApplyCatalogNormalizedKeys()`.
  - `ProductVariant` has **no** cost price or average cost field.
  - `Category` and `Brand` enforce case-insensitive uniqueness using `GetNameComparisonKey()` and a shadow `NormalizedName` column with `Latin1_General_100_BIN2` collation.
- **Inventory (`INV-001`):**
  - Single default active `Warehouse` (`IsDefault = true && IsActive = true`).
  - `StockBalance`: `decimal(18,3)` `QuantityOnHand`, `RowVersion` optimistic concurrency token, `CK_StockBalances_QuantityOnHand_NonNegative`, unique index `UX_StockBalances_WarehouseId_ProductVariantId`.
  - `StockMovement`: immutable append-only ledger guarded by private setters and `ApplicationDbContext.GuardStockMovementImmutability()`. Current columns include `WarehouseId`, `ProductId`, `ProductVariantId`, `SkuSnapshot`, `MovementType`, `Direction`, `Quantity` (`decimal(18,3)`), `BalanceAfter` (`decimal(18,3)`), `SourceType`, `Reason`, `Notes?`, `OpeningBalanceBatchId?`, `StocktakeSessionId?`, `OccurredAtUtc`, `PerformedByUserId`.
  - Existing enums (`InventoryEnums.cs`):
    - `StockMovementType`: `OpeningBalance = 1`, `ManualAdjustment = 2`
    - `StockMovementDirection`: `Increase = 1`, `Decrease = 2`
    - `StockMovementSource`: `OpeningBalance = 1`, `ManualAdjustment = 2`, `Stocktake = 3`
    - `StocktakeStatus`: `Draft = 1`, `Posted = 2`, `Cancelled = 3`
  - Shared validation helper: `QuantityValidation` (`MaxScale = 3`, `MaxValue = 999_999_999_999_999.999m`).
  - Concurrency/locking: `InventoryStore` wraps multi-write operations in an explicit `IDbContextTransaction` and acquires transaction-scoped SQL Server `sp_getapplock` locks per `(warehouseId, variantId)` ordered by `variantId` (`ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`).
  - Document numbering pattern: `OB-{yyyyMMdd}-{id[..8]}` and `ST-{yyyyMMdd}-{id[..8]}`.
- **Persistence & Use-Case Conventions:**
  - Module-specific store port (`ICatalogStore`/`CatalogStore`, `IInventoryStore`/`InventoryStore`) — no generic repository or generic Unit of Work.
  - Discriminated outcome enums (`*Outcome`), error records (`*Error`), and result wrappers (`*Result`, `*Result<T>`).
  - `PagedResult<T>` in `ClothingStoreERP.Application.Inventory` (default page size `25`, max `100`).
  - `ValueGeneratedNever()` GUID primary keys, `DeleteBehavior.Restrict` on all FKs, `TimeProvider.System` for authoritative UTC timestamps.
- **Identity & Authorization:**
  - `ApplicationUser : IdentityUser` (`string Id`, `nvarchar(450)`) with `bool IsActive`.
  - Policy `"AdminOnly"` (authenticated + role `"Admin"`).
  - Global `AutoValidateAntiforgeryTokenAttribute` enabled in `Program.cs`.
  - `ActiveUserCookieEvents` validates active user and security stamp on protected requests.
- **Localization & UI:**
  - Default culture `ar-EG` (RTL, Bootstrap RTL), secondary `en-US` (LTR, Bootstrap LTR).
  - Shared resources in `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG`), with 1:1 key parity verified by `SharedResourceTests`.
  - Sidebar navigation defined in `SidebarNavigation.cs`.

---

## 3. Scope and Exclusions

### 3.1 Approved MVP Scope (Release 1)

Exactly four functional areas:
1. **Supplier Management**
2. **Purchase Invoices**
3. **Supplier Payments**
4. **Purchase Returns**

### 3.2 Explicitly Deferred (Out of Scope for PUR-001)

- Purchase Orders (PO) as an independent workflow.
- Goods Receiving (GRN) as an independent workflow.
- Advanced purchasing reports and dashboards.
- Advanced accounting / GL integration.
- VAT and tax calculations.
- Multiple currencies (EGP only in V1).
- Multi-level approval workflows.
- Supplier portal.
- Advanced supplier price history.
- Deactivating a supplier blocked by open Purchase Orders (documented as a future compatibility rule only; not implemented in V1 because POs are deferred).

### 3.3 Future Extensibility Requirements (Without Speculative Implementation)

- Keep `PurchaseInvoice` able to accept a nullable `PurchaseOrderId` later without redesigning its lines, discounts, or payments.
- Extend `StockMovement` source-document references following the existing typed-nullable-FK pattern (`PurchaseInvoiceId`, `PurchaseReturnId`), so a future `GoodsReceiptId` / `StockMovementSource.GoodsReceipt` can be added without modifying Purchasing documents.
- Keep `Supplier` status checks isolated in the Supplier deactivation use case so a future PO-existence check plugs in cleanly.

---

## 4. Decision Classification

### 4.1 Approved Decisions

- Goods suppliers only in V1 (service providers excluded).
- Supplier fields: Name (required), Phone (optional, single), Email (optional), Address (optional), Notes (optional), `IsActive` (default `true`).
- Supplier name unique case-insensitively, trimmed at ends, internal whitespace preserved, enforced in backend & database.
- Exact duplicate supplier name validation message:
  - Arabic: `يوجد مورد بهذا الاسم.`
  - English: `A supplier with this name already exists.`
- Suppliers are never hard-deleted; deactivated only.
- Direct Purchase Invoices without Purchase Orders.
- Invoice lines reference `ProductVariant` / SKU (plus `ProductId` and `SkuSnapshot` convention), never `Product` only.
- Quantities use `decimal(18,3)` (reusing `QuantityValidation`).
- Monetary values use `decimal(18,2)` in EGP.
- No VAT/taxes and no per-line discounts in V1.
- Overall invoice discount supports `FixedAmount` or `Percentage` (`0%`–`100%`; fixed `<= subtotal`; final total `>= 0`).
- Each invoice line captures ordered/invoiced quantity (`Quantity`), `AcceptedQuantity`, `RejectedQuantity`, and optional `RejectionReason` / notes; only `AcceptedQuantity` enters Inventory.
- Invoice approval atomically updates Inventory via the existing immutable `StockMovement` ledger and records the financial balance; duplicate stock posting is strictly prevented.
- No independent Goods Receiving workflow in V1.
- Supplier Payments linked directly to a Purchase Invoice (no unlinked general supplier payments in V1).
- Three distinct payment methods: `Cash`, `BankTransfer`, `VodafoneCash`.
- Partial and full payments supported after Purchase Invoice approval; no supplier payments are allowed before a Purchase Invoice is approved; every `SupplierPayment` must reference an approved Purchase Invoice; payments exceeding the remaining balance are rejected in backend.
- Payments are never hard-deleted; use **Void Payment** with mandatory cancellation reason; original payment remains visible; voided payments excluded from paid/outstanding calculations.
- Purchase Returns reference an approved Purchase Invoice, select returnable variants/quantities not exceeding either the remaining returnable quantity from the original approved invoice line or the currently available stock quantity for the same `ProductVariant` in the warehouse, record return date & reason, atomically reduce Inventory via immutable `StockMovement` ledger, preserve history, and prevent duplicate processing.
- **OQ-01 (Approved — Supplier Payments Eligibility):** Supplier payments are allowed only after the related Purchase Invoice is approved. Every `SupplierPayment` must reference a specific approved Purchase Invoice. Partial and full payments are supported. Payments cannot exceed the invoice's remaining balance.
- **OQ-02 (Approved — Purchase Invoice Lifecycle):** Lifecycle is `Draft → Approved` or `Draft → Cancelled`. Draft invoices are editable. Approved invoices are immutable; corrections to approved invoices must use Purchase Returns. Editing or hard-deleting approved invoices is prohibited.
- **OQ-03 (Approved — Purchase Invoice & Return Financial Calculations):**
  - `LineTotal = AcceptedQuantity × UnitPurchasePrice` (rounded to 2 decimal places).
  - Rejected quantities are excluded from the invoice payable value and do **not** increase Inventory.
  - `ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice` (rounded to 2 decimal places).
  - Approved returns reduce the invoice's net payable amount.
  - `RemainingBalance = MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)`
  - `CreditDueInformational = MAX(TotalReturned + TotalPaid - InvoiceTotal, 0)`
  - Any excess is informational only in V1 — no reusable supplier credit balance, carry-forward, or credit allocation workflow.
  - A return must not be approved if its quantity exceeds either the remaining returnable quantity from the original approved invoice line or the currently available stock quantity for the same `ProductVariant` in the warehouse.
- **OQ-04 (Approved — Inventory Valuation):** FIFO and Weighted Average valuation are deferred from V1. Historical `UnitPurchasePrice` is preserved on each `PurchaseInvoiceLine`. No product cost or average-cost field is introduced in V1.
- **OQ-05 (Approved — Two Purchase Invoice Numbers):** Every Purchase Invoice has two distinct numbers clearly distinguished in the UI and documentation:
  1. **System Invoice Number (`InvoiceNumber`):** Generated automatically by NourERP, required, unique within the system. Pattern: `PINV-{yyyyMMdd}-{id[..8]}`.
  2. **Supplier Invoice Number (`SupplierInvoiceNumber?`):** Optional, entered manually by the user, leading/trailing whitespace trimmed. Unique case-insensitively **per Supplier** among non-cancelled invoices (`Status != Cancelled`) when provided. Different suppliers may use the same Supplier Invoice Number.
- **OQ-06 (Approved — Document Numbering):** System-generated unique numbers follow these patterns:
  - Purchase Invoice: `PINV-{yyyyMMdd}-{id[..8]}`
  - Purchase Return: `PRET-{yyyyMMdd}-{id[..8]}`
  - Supplier Payment: `PAY-{yyyyMMdd}-{id[..8]}`
- **OQ-07 (Approved — Multiple Payments):** Multiple non-voided partial or full payments are allowed against one approved Purchase Invoice. Each new payment must be no greater than the remaining balance at the time it is recorded. Voided payments are excluded from `TotalPaid`. Overpayment is not allowed.

### 4.2 Open Decisions Status

All seven business open questions (**OQ-01** through **OQ-07**) are **Approved**. There are **no remaining pending business decisions** for PUR-001 MVP.

### 4.3 Future Enhancements (Post-MVP)

- Purchase Orders (`PO`) and supplier deactivation guard when open POs exist.
- Independent Goods Receiving (`GRN`) documents and `StockMovement.GoodsReceiptId` / `StockMovementSource.GoodsReceipt`.
- Advance payments linked to Purchase Orders and allocated to invoices.
- Supplier Credit Notes, refund payouts, and unlinked on-account payments.
- Inventory cost valuation (Weighted Average / FIFO) and supplier price history.
- Multi-warehouse receiving selection (currently targets the single default active warehouse).
- Multi-currency purchasing and VAT/tax lines.
- Multi-level approval workflows and granular purchasing permissions beyond `AdminOnly`.
- Supplier portal and advanced purchasing analytics/reports.

---

## 5. User-Facing Workflows

### 5.1 Supplier Management
1. Admin opens **Purchasing → Suppliers** (`GET /Purchasing/Suppliers`) to view/search suppliers (filter by name/active status, paginated).
2. Admin creates a supplier (`CreateSupplier`) with Name, optional Phone, Email, Address, Notes.
3. System trims leading/trailing whitespace on Name, preserves internal whitespace, checks case-insensitive uniqueness, and saves with `IsActive = true`.
4. Admin edits supplier details (`EditSupplier`). Name uniqueness check excludes the current supplier.
5. Admin deactivates or reactivates a supplier (`DeactivateSupplier` / `ActivateSupplier`). No hard-delete action exists. Deactivated suppliers remain visible on historical invoices/payments/returns but cannot be selected for new Purchase Invoices.

### 5.2 Purchase Invoices
1. Admin opens **Purchasing → Purchase Invoices** (`GET /Purchasing/Invoices`) to view/filter invoices by supplier, status, invoice number, and date range.
2. Admin creates a Draft invoice (`CreateInvoice`): selects an active supplier, optionally enters **Supplier Invoice Number** (trimmed; distinct from the auto-generated **System Invoice Number** `PINV-{yyyyMMdd}-{id[..8]}`), enters Invoice Date, optional overall Discount (type + value), optional Notes, adds one or more Product Variant / SKU lines with `Quantity`, `AcceptedQuantity`, `RejectedQuantity`, `UnitPurchasePrice`, and optional `RejectionReason`, and reviews the **simple payment summary directly below the invoice total**:
   - **Invoice Total** (read-only, calculated automatically from accepted line totals and discount).
   - **Paid Amount** (manual input, default `0`, non-negative, `<= Invoice Total`; supports partial or full payment).
   - **Remaining Amount** (read-only, `Invoice Total - Paid Amount`, updated live).
   - When **Paid Amount > 0**, **Payment Method** (`Cash`, `BankTransfer`, `VodafoneCash`) is shown and required. Initial payment date automatically uses the **Purchase Invoice Date** (no separate payment date input). When **Bank Transfer** or **Vodafone Cash** is selected, an optional **Reference Number** (`InitialPaymentReferenceNumber`, max length 100, trimmed preserving internal whitespace) is shown and persisted; for **Cash** or `Paid Amount == 0`, it is hidden and cleared (`null`).
   - When **Paid Amount == 0**, no payment method is required and no `SupplierPayment` is created upon approval.
3. System validates all line, discount, and initial payment rules (`0 <= InitialPaidAmount <= FinalTotal`; `InitialPaymentMethod` required when `InitialPaidAmount > 0`), recalculates `LineTotal`, `Subtotal`, `DiscountAmount`, and `FinalTotal` on the server, and saves the invoice in `Draft` status. **No Inventory movement and no `SupplierPayment` occurs yet.**
4. Admin can edit or cancel a `Draft` invoice (`EditInvoice` / `CancelInvoice`).
5. Admin approves a `Draft` invoice (`ApproveInvoice`):
   - Runs in a single SQL Server transaction.
   - Acquires the invoice lock and sorted `sp_getapplock` variant locks for all lines with `AcceptedQuantity > 0`.
   - Re-verifies invoice is `Draft` and no stock movements exist for this invoice.
   - For each line with `AcceptedQuantity > 0`, updates `StockBalance` and appends an immutable `StockMovement` (`MovementType = PurchaseReceipt`, `SourceType = PurchaseInvoice`, `Direction = Increase`, `PurchaseInvoiceId = invoice.Id`, `SkuSnapshot = currentSku`).
   - Transitions invoice to `Approved`, recording `ApprovedAtUtc` and `ApprovedByUserId`.
   - If `InitialPaidAmount > 0`, verifies no duplicate initial payment exists and **atomically creates a real `SupplierPayment` record** using `Amount = InitialPaidAmount`, `PaymentMethod = InitialPaymentMethod`, `PaymentDate = InvoiceDate`, `PurchaseInvoiceId = invoice.Id`, and generated `PAY-{yyyyMMdd}-{id[..8]}`.
   - Commits all changes atomically (all succeed or all roll back).

### 5.3 Supplier Payments
1. **Independent Supplier Payments Page (`GET /Purchasing/Payments`, `GET/POST /Purchasing/CreatePayment`):** Admin can open **Purchasing → Supplier Payments** from the sidebar, view/filter existing payments, click **Record Payment**, select a Supplier and an eligible **Approved** Purchase Invoice (with `RemainingBalance > 0`), enter partial or full `Amount`, `PaymentMethod` (`Cash`, `BankTransfer`, `VodafoneCash`), `PaymentDate`, optional `ReferenceNumber`, and optional `Notes`, and save.
2. **From Invoice Details (`InvoiceDetails`):** Admin can also view payment history and record additional partial or full payments directly on an `Approved` Purchase Invoice.
3. Both interfaces **share the exact same** `IPurchasingUseCases.RecordSupplierPaymentAsync(...)` application use case and persistence rules — no duplicated payment logic.
4. Backend validates the invoice is `Approved`, `Amount > 0`, scale `<= 2`, and `Amount <= RemainingBalance`.
5. System saves the payment (`Status = Active`) and updates the displayed paid/outstanding amounts.
6. To reverse an erroneous payment, Admin selects **Void Payment** and enters a mandatory `VoidReason`. System marks payment `Voided` (with `VoidedAtUtc`, `VoidedByUserId`, `VoidReason`). Voided payments remain visible in history and are excluded from totals.

### 5.4 Purchase Returns
1. From an `Approved` Purchase Invoice detail page (or Returns list), Admin selects **Create Return**.
2. System displays the original invoice's lines that had `AcceptedQuantity > 0`, showing `AcceptedQuantity`, `AlreadyReturnedQuantity`, and `RemainingReturnableQuantity`.
3. Admin enters `ReturnDate`, mandatory `Reason`, optional `Notes`, and positive `ReturnQuantity` for one or more returnable lines (not exceeding `RemainingReturnableQuantity`).
4. System saves the return in `Draft` status (no Inventory change yet). Admin may edit or cancel a `Draft` return.
5. Admin approves the `Draft` return (`ApproveReturn`):
   - Runs in a single SQL Server transaction.
   - Acquires sorted `sp_getapplock` variant locks for all returned variants.
   - Re-verifies return is `Draft`, no movements exist for this return, and for each line `ReturnQuantity <= RemainingReturnableQuantity` (counting already-approved returns for the same invoice line).
   - Updates `StockBalance` (enforcing non-negative stock via `StockBalance.ApplyMovement(Decrease, ...)`).
   - Appends an immutable `StockMovement` (`MovementType = PurchaseReturn`, `SourceType = PurchaseReturn`, `Direction = Decrease`, `PurchaseReturnId = returnDoc.Id`, `SkuSnapshot = currentSku`).
   - Transitions return to `Approved`, recording `ApprovedAtUtc` and `ApprovedByUserId`.
   - Commits atomically.

---

## 6. Functional Requirements

| ID | Area | Requirement |
|---|---|---|
| **FR-SUP-01** | Suppliers | Create, view, search, edit, deactivate, and reactivate goods suppliers. No hard-delete. |
| **FR-SUP-02** | Suppliers | Enforce case-insensitive uniqueness on trimmed `Supplier.Name` (preserving internal whitespace) at both application and SQL Server index level. |
| **FR-SUP-03** | Suppliers | Return exact localized error on duplicate supplier name: `يوجد مورد بهذا الاسم.` (`ar-EG`) / `A supplier with this name already exists.` (`en-US`). |
| **FR-SUP-04** | Suppliers | Default `IsActive = true`. Deactivated suppliers cannot be selected on new Purchase Invoices, while historical documents remain intact. |
| **FR-INV-01** | Invoices | Create Draft Purchase Invoices directly without a Purchase Order, referencing an active Supplier. |
| **FR-INV-02** | Invoices | Each line references `ProductVariantId` (and stores `ProductId` + `SkuSnapshot` upon creation/approval). Multiple products/variants allowed per invoice. Duplicate `ProductVariantId` within the same invoice is rejected. |
| **FR-INV-03** | Invoices | Store `Quantity`, `AcceptedQuantity`, `RejectedQuantity` as `decimal(18,3)` and `UnitPurchasePrice`, `LineTotal`, `Subtotal`, `DiscountAmount`, `FinalTotal` as `decimal(18,2)`. |
| **FR-INV-04** | Invoices | Enforce `AcceptedQuantity + RejectedQuantity == Quantity` on every line. Require `RejectionReason` when `RejectedQuantity > 0`. |
| **FR-INV-05** | Invoices | Calculate `LineTotal = Round2(AcceptedQuantity * UnitPurchasePrice)`. Rejected quantities do **not** contribute to `LineTotal`, `Subtotal`, `FinalTotal`, or Inventory. |
| **FR-INV-06** | Invoices | Support optional overall invoice discount: `None`, `FixedAmount`, or `Percentage`. `Percentage` must be in `[0, 100]`. `FixedAmount` must be in `[0, Subtotal]`. `FinalTotal = Subtotal - DiscountAmount >= 0`. No VAT/tax, no per-line discounts. |
| **FR-INV-07** | Invoices | Server always recomputes all line totals, subtotal, discount amount, and final total. Client-submitted totals are ignored. |
| **FR-INV-08** | Invoices | Approval atomically transitions `Draft → Approved` and posts one `StockMovement` per line with `AcceptedQuantity > 0`. Lines with `AcceptedQuantity == 0` do not create stock movements. |
| **FR-INV-09** | Invoices | Same invoice can never increase Inventory twice (enforced by state check + DB filtered unique index). |
| **FR-PAY-01** | Payments | Record partial or full EGP payments linked to an `Approved` Purchase Invoice. No unlinked supplier payments. |
| **FR-PAY-02** | Payments | Require `Amount > 0` (scale `<= 2`), `PaymentDate`, and `PaymentMethod` (`Cash`, `BankTransfer`, `VodafoneCash`). Optional `ReferenceNumber` and `Notes`. |
| **FR-PAY-03** | Payments | Reject payments where `Amount > InvoiceRemainingBalance` in the backend under concurrency protection (transaction/lock). |
| **FR-PAY-04** | Payments | Support **Void Payment** with mandatory `VoidReason`. No hard-delete. Voided payments remain readable and are excluded from paid/outstanding totals. |
| **FR-RET-01** | Returns | Create Purchase Returns referencing an `Approved` Purchase Invoice and one or more lines with `AcceptedQuantity > 0`. |
| **FR-RET-02** | Returns | Reject any return line where `ReturnQuantity <= 0`, scale `> 3`, `ReturnQuantity > RemainingReturnableQuantity` (where `RemainingReturnableQuantity = AcceptedQuantity - Sum(ApprovedReturnQuantitiesForLine)`), or `ReturnQuantity > AvailableStockQuantity` for the same `ProductVariant` in the warehouse. |
| **FR-RET-03** | Returns | Require `ReturnDate` and `Reason`. Optional `Notes`. |
| **FR-RET-04** | Returns | Calculate each return line amount as `ReturnAmount = Round2(ReturnQuantity * OriginalInvoiceLineUnitPurchasePrice)`. Approval atomically transitions `Draft → Approved`, decreases `StockBalance` (respecting non-negative stock prevention), and appends immutable `StockMovement` records. |
| **FR-RET-05** | Returns | Same return can never decrease Inventory twice (enforced by state check + DB filtered unique index). |
| **FR-SEC-01** | Security | All Purchasing controllers/actions require `[Authorize(Policy = "AdminOnly")]` and anti-forgery tokens (global filter). |
| **FR-LOC-01** | Localization | Full `ar-EG` (RTL) and `en-US` (LTR) localization in `SharedResource.resx` and `SharedResource.ar-EG.resx` with 1:1 key parity. |

---

## 7. Business Rules & Financial Calculation Details

### 7.1 Supplier Name Normalization
- Trim leading and trailing whitespace (`name.Trim()`).
- Preserve internal whitespace (e.g., `"Al  Nour Textiles"` keeps both spaces).
- Comparison key: `TrimmedName.ToUpperInvariant()` stored in shadow column `NormalizedName` with collation `Latin1_General_100_BIN2`.
- Unique index: `IX_Suppliers_NormalizedName`.

### 7.2 Invoice Financial Calculation Rules
- Monetary rounding: `MidpointRounding.AwayFromZero` to 2 decimal places (`decimal(18,2)`).
- Quantity precision: `decimal(18,3)` validated via `QuantityValidation`.
- **Discount rules:**
  - `DiscountType.None`: `DiscountValue = 0`, `DiscountAmount = 0`.
  - `DiscountType.FixedAmount`: `0 <= DiscountValue <= Subtotal`, `DiscountAmount = DiscountValue`.
  - `DiscountType.Percentage`: `0 <= DiscountValue <= 100`, `DiscountAmount = Round2(Subtotal * DiscountValue / 100m)`.
  - `FinalTotal = Subtotal - DiscountAmount` (always `>= 0`).
- **Line total basis (Approved — OQ-03):** `LineTotal = Round2(AcceptedQuantity * UnitPurchasePrice)`. Rejected quantities do not contribute to the invoice payable amount and do not increase Inventory.

### 7.3 Invoice Payment Balance Formula (Approved — OQ-03)
For an `Approved` Purchase Invoice (where `InvoiceTotal` is the invoice's `FinalTotal`):
- `TotalPaid = SUM(SupplierPayment.Amount WHERE Status == Active)`
- `TotalReturned = SUM(PurchaseReturnLine.ReturnAmount WHERE PurchaseReturn.Status == Approved)`, where `ReturnAmount = Round2(ReturnQuantity * OriginalInvoiceLineUnitPurchasePrice)`
- `NetPayable = MAX(InvoiceTotal - TotalReturned, 0)`
- `RemainingBalance = MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)`
- `CreditDueInformational = MAX(TotalReturned + TotalPaid - InvoiceTotal, 0)`

`CreditDueInformational` is informational only in V1 — no reusable supplier credit balance, credit allocation, or credit carry-forward workflow is introduced. Individual payments may never exceed `RemainingBalance` at the time they are recorded; a positive `CreditDueInformational` arises only when the **combined total of active payments and approved returns** (`TotalReturned + TotalPaid`) exceeds `InvoiceTotal` (for example, a fully paid or partially paid invoice followed by an approved return).

Derived payment display status (not stored redundantly, computed cleanly):
- `Unpaid`: `TotalPaid == 0 && RemainingBalance > 0`
- `PartiallyPaid`: `TotalPaid > 0 && RemainingBalance > 0`
- `Paid`: `RemainingBalance == 0`

---

## 8. Entity and Relationship Overview

```mermaid
erDiagram
    Supplier ||--o{ PurchaseInvoice : supplies
    PurchaseInvoice ||--|{ PurchaseInvoiceLine : contains
    PurchaseInvoice ||--o{ SupplierPayment : receives
    PurchaseInvoice ||--o{ PurchaseReturn : referenced_by
    PurchaseReturn ||--|{ PurchaseReturnLine : contains
    PurchaseInvoiceLine ||--o{ PurchaseReturnLine : returned_by
    Product ||--o{ ProductVariant : has
    ProductVariant ||--o{ PurchaseInvoiceLine : purchased_as
    ProductVariant ||--o{ PurchaseReturnLine : returned_as
    PurchaseInvoice ||--o{ StockMovement : posts_receipt
    PurchaseReturn ||--o{ StockMovement : posts_return
    Warehouse ||--o{ StockBalance : holds
    Warehouse ||--o{ StockMovement : logs
```

### Entities (New — `ClothingStoreERP.Domain.Purchasing`)
1. `Supplier`: `Id`, `Name`, `Phone?`, `Email?`, `Address?`, `Notes?`, `IsActive`, `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc?`, `UpdatedByUserId?`. (Shadow column: `NormalizedName`.)
2. `PurchaseInvoice`: `Id`, `InvoiceNumber` (required **System Invoice Number**, globally unique `PINV-{yyyyMMdd}-{id[..8]}`), `SupplierId`, `SupplierInvoiceNumber?` (optional **Supplier Invoice Number**, trimmed), `InvoiceDate` (`DateOnly`), `Status` (`Draft`, `Approved`, `Cancelled`), `DiscountType` (`None`, `FixedAmount`, `Percentage`), `DiscountValue` (`decimal(18,2)`), `Subtotal`, `DiscountAmount`, `FinalTotal`, `Currency` (`"EGP"` constant/default), `Notes?`, `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc?`, `UpdatedByUserId?`, `ApprovedAtUtc?`, `ApprovedByUserId?`, `CancelledAtUtc?`, `CancelledByUserId?`, `_lines`. (Shadow: `NormalizedSupplierInvoiceNumber?`, `RowVersion`.)
3. `PurchaseInvoiceLine`: `Id`, `PurchaseInvoiceId`, `ProductId`, `ProductVariantId`, `SkuSnapshot`, `Quantity` (`decimal(18,3)`), `AcceptedQuantity` (`decimal(18,3)`), `RejectedQuantity` (`decimal(18,3)`), `UnitPurchasePrice` (`decimal(18,2)`), `LineTotal` (`decimal(18,2)`), `RejectionReason?`.
4. `SupplierPayment`: `Id`, `PaymentNumber` (`PAY-...`), `PurchaseInvoiceId`, `SupplierId` (denormalized convenience FK matching invoice supplier, restricted), `Amount` (`decimal(18,2)`), `Currency` (`"EGP"`), `PaymentDate` (`DateOnly`), `PaymentMethod` (`Cash`, `BankTransfer`, `VodafoneCash`), `Status` (`Active`, `Voided`), `ReferenceNumber?`, `Notes?`, `CreatedAtUtc`, `CreatedByUserId`, `VoidedAtUtc?`, `VoidedByUserId?`, `VoidReason?`.
5. `PurchaseReturn`: `Id`, `ReturnNumber` (`PRET-...`), `PurchaseInvoiceId`, `SupplierId`, `ReturnDate` (`DateOnly`), `Status` (`Draft`, `Approved`, `Cancelled`), `Reason`, `Notes?`, `TotalReturnAmount` (`decimal(18,2)`), `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc?`, `UpdatedByUserId?`, `ApprovedAtUtc?`, `ApprovedByUserId?`, `CancelledAtUtc?`, `CancelledByUserId?`, `_lines`. (Shadow: `RowVersion`.)
6. `PurchaseReturnLine`: `Id`, `PurchaseReturnId`, `PurchaseInvoiceLineId`, `ProductId`, `ProductVariantId`, `SkuSnapshot`, `ReturnQuantity` (`decimal(18,3)`), `UnitPurchasePrice` (`decimal(18,2)` — snapshot of `OriginalInvoiceLineUnitPurchasePrice`), `ReturnAmount` (`decimal(18,2)` = `Round2(ReturnQuantity × UnitPurchasePrice)`), `Notes?`.

### Minimal Extension to Existing Inventory Entity (`StockMovement`)
- Extend `StockMovementType`: add `PurchaseReceipt = 3`, `PurchaseReturn = 4`.
- Extend `StockMovementSource`: add `PurchaseInvoice = 4`, `PurchaseReturn = 5`.
- Add nullable `Guid? PurchaseInvoiceId` and `Guid? PurchaseReturnId` with `DeleteBehavior.Restrict`.
- Add factory methods: `StockMovement.CreatePurchaseReceipt(...)` and `StockMovement.CreatePurchaseReturn(...)`.
- Add DB filtered unique indexes to guarantee idempotency:
  - `UX_StockMovements_PurchaseInvoice_Warehouse_Variant` on `(WarehouseId, PurchaseInvoiceId, ProductVariantId)` where `[PurchaseInvoiceId] IS NOT NULL AND [MovementType] = 3`
  - `UX_StockMovements_PurchaseReturn_Warehouse_Variant` on `(WarehouseId, PurchaseReturnId, ProductVariantId)` where `[PurchaseReturnId] IS NOT NULL AND [MovementType] = 4`

---

## 9. Lifecycles

### 9.1 Purchase Invoice Lifecycle
```mermaid
stateDiagram-v2
    [*] --> Draft : Create
    Draft --> Draft : Edit lines / header
    Draft --> Approved : Approve (atomic stock increase)
    Draft --> Cancelled : Cancel
    Approved --> [*]
    Cancelled --> [*]
```
- **Draft**: Editable; cancellable; no Inventory or payment effect.
- **Approved**: Immutable; accepted quantities received into Inventory; eligible for payments and returns.
- **Cancelled**: Immutable; no Inventory or payment effect.

### 9.2 Supplier Payment Lifecycle
```mermaid
stateDiagram-v2
    [*] --> Active : Record Payment (on Approved Invoice)
    Active --> Voided : Void Payment (mandatory reason)
    Voided --> [*]
```
- **Active**: Included in `TotalPaid`.
- **Voided**: Excluded from `TotalPaid`; record permanently retained with void metadata.

### 9.3 Purchase Return Lifecycle
```mermaid
stateDiagram-v2
    [*] --> Draft : Create (referencing Approved Invoice)
    Draft --> Draft : Edit lines / reason
    Draft --> Approved : Approve (atomic stock decrease)
    Draft --> Cancelled : Cancel
    Approved --> [*]
    Cancelled --> [*]
```
- **Draft**: Editable; cancellable; no Inventory effect.
- **Approved**: Immutable; returned quantities deducted from Inventory; reduces invoice returnable quantities and net payable balance (per approved OQ-03).
- **Cancelled**: Immutable; no Inventory effect.

---

## 10. Inventory Integration Behavior

- Uses the **default active warehouse** (`Warehouse.IsDefault && Warehouse.IsActive`). If missing, approval fails cleanly with `DefaultWarehouseMissing` (same convention as `InventoryStore`).
- Both **Invoice Approval** and **Return Approval** execute inside a single SQL Server `IDbContextTransaction` on `ApplicationDbContext`.
- Acquires sorted `sp_getapplock` locks using the **exact same resource key format** as `InventoryStore`:
  `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`
  so Purchasing approvals serialize cleanly with manual adjustments, opening balances, and stocktakes.
- Reuses `StockBalance.ApplyMovement(...)` for both increases and decreases (preserving negative-stock prevention and `InsufficientStockException` handling).
- Reuses `QuantityValidation` for `decimal(18,3)` validation.
- Records `SkuSnapshot` from current `ProductVariant.Sku` at the time of approval.
- Never updates or deletes `StockMovement` rows (`GuardStockMovementImmutability()` remains intact).
- Uses `TimeProvider.GetUtcNow()` for a single authoritative UTC timestamp per approval transaction.
- **Duplicate-posting protection:** Dual defense:
  1. Domain/app check inside the transaction (`Status == Draft`).
  2. SQL Server filtered unique index (`UX_StockMovements_PurchaseInvoice_Warehouse_Variant`, `UX_StockMovements_PurchaseReturn_Warehouse_Variant`).

---

## 11. Validation and Error Scenarios

| Scenario | Layer | Behavior / Error |
|---|---|---|
| Duplicate supplier name (case-insensitive, trimmed) | Domain/App/DB | Reject with localized message: `يوجد مورد بهذا الاسم.` / `A supplier with this name already exists.` |
| Empty supplier name | Domain/App/UI | Required validation error. |
| Duplicate supplier invoice number for same supplier (non-cancelled) | App/DB | Reject with `DuplicateSupplierInvoiceNumber`. |
| Selecting inactive supplier for new invoice | App | Reject with `SupplierInactive`. |
| Invoice with 0 lines or duplicate variant line | Domain/App | Reject with `AtLeastOneLine` / `DuplicateVariantLine`. |
| Quantity `<= 0` or scale `> 3` | Domain/App | Reject using `QuantityValidation` rules. |
| `AcceptedQuantity + RejectedQuantity != Quantity` | Domain/App | Reject with `QuantityBreakdownMismatch`. |
| `RejectedQuantity > 0` without `RejectionReason` | Domain/App | Reject with `RejectionReasonRequired`. |
| `UnitPurchasePrice < 0` or scale `> 2` | Domain/App | Reject with `InvalidUnitPrice`. |
| Discount percentage `< 0` or `> 100` | Domain/App | Reject with `InvalidDiscountPercentage`. |
| Fixed discount `< 0` or `> Subtotal` | Domain/App | Reject with `DiscountExceedsSubtotal`. |
| Approving non-Draft invoice or double-approving | Domain/App/DB | Reject with `InvalidInvoiceStatus` / `Conflict`. |
| Payment on non-Approved invoice | App | Reject with `InvoiceNotApproved`. |
| Payment `Amount <= 0` or scale `> 2` | Domain/App | Reject with `InvalidPaymentAmount`. |
| Payment `Amount > RemainingBalance` | App (locked tx) | Reject with `PaymentExceedsOutstanding` exposing remaining balance. |
| Voiding payment without `VoidReason` | Domain/App | Reject with `VoidReasonRequired`. |
| Voiding already-voided payment | Domain/App | Reject with `PaymentAlreadyVoided`. |
| Return referencing non-Approved invoice | App | Reject with `InvoiceNotApproved`. |
| Return line not in original invoice or with `AcceptedQuantity == 0` | App | Reject with `LineNotReturnable`. |
| `ReturnQuantity > RemainingReturnableQuantity` | App (locked tx) | Reject with `ReturnExceedsReturnableQuantity`. |
| Return approval causing negative stock | Inventory Domain | Rollback atomically; return `InsufficientStock` with SKU, requested, and available quantity. |
| Missing default warehouse on approval | Infrastructure | Rollback atomically; return `DefaultWarehouseMissing`. |

---

## 12. Localization Requirements

- Default language: `ar-EG` (RTL). Secondary: `en-US` (LTR).
- All navigation labels, headings, column headers, buttons, enum display labels (`Cash`, `BankTransfer`, `VodafoneCash`, invoice/payment/return statuses, discount types, new stock movement types/sources), validation errors, alerts, and empty states must be added to both `SharedResource.resx` and `SharedResource.ar-EG.resx`.
- Maintain strict 1:1 key parity verified by `SharedResourceTests`.
- Key prefix convention: `Purchasing_*`.
- Required exact duplicate supplier name resource:
  - `Purchasing_Error_DuplicateSupplierName`:
    - `ar-EG`: `يوجد مورد بهذا الاسم.`
    - `en-US`: `A supplier with this name already exists.`
- Use currency label `EGP` / `ج.م` consistent with the existing UI locale conventions.

---

## 13. Acceptance Criteria

1. Admin can create, search, edit, deactivate, and reactivate suppliers; duplicate names differing only in case or leading/trailing whitespace are rejected with the exact AR/EN message; internal spaces are preserved; no hard-delete exists.
2. Admin can create, edit, and cancel Draft Purchase Invoices referencing an active supplier and one or more `ProductVariant` SKUs with `decimal(18,3)` quantities, `decimal(18,2)` prices, accepted/rejected breakdown, rejection reason, and optional overall fixed or percentage discount.
3. Server ignores client totals and recomputes `LineTotal = AcceptedQuantity × UnitPurchasePrice` (excluding rejected quantities), `Subtotal`, `DiscountAmount`, and `FinalTotal` accurately.
4. Approving a Draft invoice atomically increases `StockBalance` by `AcceptedQuantity` only (excluding `RejectedQuantity`) and writes immutable `StockMovement` rows with `SourceType = PurchaseInvoice` and `PurchaseInvoiceId`.
5. Approving the same invoice concurrently or twice never increases stock twice.
6. No supplier payments are allowed before a Purchase Invoice is approved; Admin can record multiple partial or full payments (`Cash`, `BankTransfer`, `VodafoneCash`) in EGP against an Approved invoice; overpayments exceeding `RemainingBalance = MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)` are rejected in backend.
7. Admin can void a payment only with a mandatory reason; voided payments remain visible and are excluded from paid/outstanding totals.
8. Admin can create and approve a Purchase Return referencing an Approved invoice; returning more than either the remaining returnable quantity from the original approved invoice line or the currently available stock quantity for the same `ProductVariant` is rejected; `ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice`; approval atomically reduces stock (preventing negative stock), writes immutable `StockMovement` rows with `SourceType = PurchaseReturn` and `PurchaseReturnId`, and accurately updates `RemainingBalance` and `CreditDueInformational = MAX(TotalReturned + TotalPaid - InvoiceTotal, 0)` (when combined payments and approved returns exceed `InvoiceTotal`, e.g., after a full or partial payment followed by an approved return).
9. Existing `Catalog`, `Inventory`, and `Identity` behavior and tests remain unaffected.
10. All Purchasing pages render properly in both `ar-EG` (RTL) and `en-US` (LTR) with complete `SharedResource` key parity and `AdminOnly` authorization.

---

## 14. Current Implemented State & Post-MVP Additions (Verified 2027-01-01)

The original PUR-001 MVP sections above remain preserved for historical traceability. The live codebase in `D:\Projects\ClothingStoreERP` implements all PUR-001 requirements **plus** the following verified extensions:

| Area | Implemented Capability | Key Locations |
|---|---|---|
| **Multi-Warehouse** | `WarehouseId` on `PurchaseInvoice` and `PurchaseReturn`; warehouse filter on lists; dynamic stock refresh JSON endpoint (`ReturnableStock`) on return forms. | `PurchaseInvoice.cs`, `PurchaseReturn.cs`, `PurchasingStore.cs`, `PurchasingController.cs` |
| **Units of Measure (UoM)** | `UnitOfMeasureId`, `UnitNameSnapshot`, `ConversionFactorSnapshot`, `BaseQuantity`, `BaseAcceptedQuantity` on invoice/return lines; fractional-quantity validation per unit; inventory movement posted in base units. | `PurchaseInvoiceLine.cs`, `PurchaseReturnLine.cs`, `PurchasingStore.cs` |
| **Inventory Costing & GL Posting** | Pooled MWAC valuation on receipt (`ApplyIncreaseWithValue`), exact original net discounted cost reversal on return (`ApplyDecreaseWithExactValue`, zero PPV), and balanced automatic journal entries via `IAccountingPostingEngine` gated by `AccountingSettings.CutoverDate != null` (matching `SalesStore` and `InventoryStore`). | `PurchasingPostingBuilder.cs`, `PurchasingStore.cs` |
| **Initial Invoice Payment** | Optional `InitialPaidAmount`, `InitialPaymentMethod`, and `InitialPaymentReferenceNumber` (cleared for `Cash` or zero paid) on Draft invoices, atomically converted into a `SupplierPayment` upon approval. | `PurchaseInvoice.cs`, `PurchasingStore.cs` |
| **Per-Line Return Discount Proration** | `PurchaseReturn.ApplyPerLineDiscountProration(...)` prorates original invoice-level discount per invoice line with penny-residual absorption on the final return of each line. | `PurchaseReturn.cs`, `PurchaseReturnLine.cs` |
| **Immediate Refund on Return Approval** | Atomic `CreateAndApprovePurchaseReturnAsync`, `UpdateAndApprovePurchaseReturnAsync`, and `ApprovePurchaseReturnWithRefundAsync` accepting optional `ImmediateSupplierRefundInput`. | `PurchasingContracts.cs`, `PurchasingUseCases.cs`, `PurchasingStore.cs` |
| **Supplier Credits & Refunds** | Immutable append-only `SupplierCreditEntry` ledger (`ReturnOverpaymentCredit`, `InvoiceSettlement`, `RefundPayout`, `OpeningBalance`, `RefundVoidReversal`) guarded in `ApplicationDbContext`; `SettleSupplierCreditAsync`; `RecordSupplierRefundAsync`; **`VoidSupplierRefundAsync`** (with `SupplierRefund.Status`, `VoidedAtUtc`, `VoidedByUserId`, `VoidReason`, credit reversal, and GL reversal via migration `20270101192412_AddSupplierRefundVoidSupport`); dedicated `SupplierDetails`, `SupplierCreditLedger`, and `SupplierRefunds` pages. | `SupplierCreditEntry.cs`, `SupplierRefund.cs`, `PurchasingStore.cs`, `20270101192412_AddSupplierRefundVoidSupport.cs` |
| **Statement, Receipts & Exports** | Unified `SupplierStatement` timeline (opening balance, period debit/credit, running balance, closing balance, credit ledger, print/PDF), printable `PaymentReceipt`, and Excel exports via `PurchasingExcelService` (`ExportSupplierStatementExcel`, `ExportInvoiceExcel`, `ExportReturnExcel`, `ExportPaymentExcel`). | `PurchasingController.cs`, `PurchasingExcelService.cs`, `SupplierStatement.cshtml`, `PaymentReceipt.cshtml` |
| **Granular Screen Permissions** | `[Authorize]` + `[HasScreenPermission(...)]` replacing class-level `AdminOnly`, using `PurchasingSuppliers`, `PurchasingInvoices`, `PurchasingPayments`, and `PurchasingReturns`. Razor views gate payment/settlement/refund/void/return controls via `IScreenPermissionService`; `VoidRefund` redirects safely to `Payments` if the user lacks `PurchasingSuppliers`. | `PurchasingController.cs`, `SidebarNavigation.cs`, `Views/Purchasing/*.cshtml` |
| **Localization & Hardening (2027-01-01)** | 333 `Purchasing_*` keys with 1:1 `en-US`/`ar-EG` parity; `SupplierPayment.Create` and `PurchasingUseCases.RecordSupplierPaymentAsync` normalize `ReferenceNumber` to `null` for `Cash`; `SupplierCreditNoteLocalizer` localizes `Voided:` notes in `SupplierStatement`; explicit `LocalizeError` mappings added for all emitted error codes; warehouse/settlement fields populated in `GetInvoiceAsync` returns and `GetSupplierPayableSummaryAsync` open invoices; `SupplierRefundId` links to `SupplierRefunds` in `SupplierDetails`. | `SupplierPayment.cs`, `PurchasingUseCases.cs`, `SupplierCreditNoteLocalizer.cs`, `PurchasingController.cs`, `SharedResource*.resx` |
| **Still Deferred** | Purchase Orders (`PO`), independent Goods Receiving (`GRN`), VAT/taxes, per-line discounts, multi-currency (EGP only), multi-level approvals, supplier portal, and standalone purchase price-history analytics. | — |
| **Database Check Note** | Latest additive migration `20270101192412_AddSupplierRefundVoidSupport` exists in source; verify whether it has been applied to your target SQL Server instance using `dotnet ef migrations list`. | `Migrations/` |
