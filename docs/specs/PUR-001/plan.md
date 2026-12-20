# Purchasing & Suppliers Module — Technical Implementation Plan

**Feature ID:** PUR-001  
**Folder:** `docs/specs/PUR-001/`  
**Status:** Approved — Ready for Implementation (Documentation Only; Implementation Not Started)  
**Prerequisites:** All business open questions (`OQ-01` through `OQ-07`) are approved in `spec.md`. Ready for user sign-off to begin Phase 1.  
**Authority:** Planning document only. No source files, migrations, packages, or databases may be modified until explicitly approved.

---

## 1. Proposed Architecture

PUR-001 follows the exact Modular Monolith conventions already established by `CAT-001` and `INV-001`:

- **Domain (`ClothingStoreERP.Domain.Purchasing`)**: Pure domain entities, enums, invariants, and calculation methods. Zero EF Core, ASP.NET, or Identity dependencies.
- **Domain (`ClothingStoreERP.Domain.Inventory` — minimal additive extension)**: Extend `StockMovementType`, `StockMovementSource`, and `StockMovement` with `PurchaseInvoiceId?`, `PurchaseReturnId?`, and two factory methods.
- **Application (`ClothingStoreERP.Application.Purchasing`)**: Module-specific contracts (`IPurchasingStore`, `IPurchasingUseCases`), input/result records, `PurchasingOutcome`, `PurchasingError`, `PurchasingResult`/`PurchasingResult<T>`, and `PurchasingUseCases`. Reuses `PagedResult<T>` from `ClothingStoreERP.Application.Inventory` and `QuantityValidation` from `ClothingStoreERP.Domain.Inventory`.
- **Infrastructure (`ClothingStoreERP.Infrastructure.Purchasing`)**: `PurchasingStore` implementing `IPurchasingStore` directly against the single existing `ApplicationDbContext` (no generic repository, no generic Unit of Work). EF Core entity configurations under `Persistence/Configurations/Purchasing/`.
- **Web (`ClothingStoreERP.Web`)**: `PurchasingController` (`[Authorize(Policy = "AdminOnly")]`), `PurchasingViewModels.cs`, Razor views under `Views/Purchasing/`, optional minimal JS (`wwwroot/js/purchasing.js`) for dynamic invoice line rows/totals preview (always re-validated server-side), `SidebarNavigation.cs` group, and `SharedResource` (`en-US` & `ar-EG`) entries.
- **Tests**: Unit tests under `tests/ClothingStoreERP.UnitTests/Purchasing/` and guarded SQL Server integration tests under `tests/ClothingStoreERP.IntegrationTests/Purchasing/`.

No new projects, no new `DbContext`, and no new NuGet packages are required.

---

## 2. Reusable Existing Components

| Existing Component | Location | How PUR-001 Reuses It |
|---|---|---|
| `ApplicationDbContext` | `Infrastructure/Persistence/ApplicationDbContext.cs` | Single DbContext; hosts new `DbSet<>`s and `ApplyPurchasingNormalizedKeys()` |
| `StockBalance` & `ApplyMovement` | `Domain/Inventory/StockBalance.cs` | Reused directly for atomic increase (invoice approval) and decrease (return approval) + negative-stock guard |
| `StockMovement` | `Domain/Inventory/StockMovement.cs` | Extended minimally with nullable `PurchaseInvoiceId`/`PurchaseReturnId` + 2 factory methods; keeps immutability guard |
| `QuantityValidation` | `Domain/Inventory/QuantityValidation.cs` | Reused for all `decimal(18,3)` quantity validations |
| `sp_getapplock` pattern | `Infrastructure/Inventory/InventoryStore.cs` | Same resource key `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}` to prevent cross-module race conditions |
| `PagedResult<T>` | `Application/Inventory/InventoryContracts.cs` | Reused for paginated Supplier, Invoice, Payment, and Return lists |
| `NormalizedName` + `Latin1_General_100_BIN2` | `Infrastructure/Persistence/Configurations/Catalog/` | Same pattern for `Supplier.NormalizedName` and `PurchaseInvoice.NormalizedSupplierInvoiceNumber` |
| `TimeProvider.System` | `Infrastructure/DependencyInjection.cs` | Already registered; reused for authoritative UTC timestamps |
| `AdminOnly` policy & `ActiveUserCookieEvents` | `Web/Program.cs` | Reused directly for authorization and antiforgery |
| `SharedResource` & `SharedResourceTests` | `Web/Resources/`, `UnitTests/Localization/` | Reused for AR/EN strings and automated parity verification |

---

## 3. Domain Layer Changes

### 3.1 New Folder: `src/ClothingStoreERP.Domain/Purchasing/`
- `PurchasingEnums.cs`:
  - `PurchaseInvoiceStatus` (`Draft = 1`, `Approved = 2`, `Cancelled = 3`)
  - `DiscountType` (`None = 0`, `FixedAmount = 1`, `Percentage = 2`)
  - `PaymentMethod` (`Cash = 1`, `BankTransfer = 2`, `VodafoneCash = 3`)
  - `SupplierPaymentStatus` (`Active = 1`, `Voided = 2`)
  - `PurchaseReturnStatus` (`Draft = 1`, `Approved = 2`, `Cancelled = 3`)
- `MoneyValidation.cs`: Helper for `decimal(18,2)` validation (`MaxScale = 2`, `MaxValue`, non-negative / positive checks, `Round2(decimal)` with `MidpointRounding.AwayFromZero`).
- `Supplier.cs`: Factory `Create(...)`, `UpdateDetails(...)`, `Activate()`, `Deactivate()`, `GetNameComparisonKey()`. Trims leading/trailing whitespace on `Name` and preserves internal spaces. Max lengths: `Name` (200), `Phone` (50), `Email` (254), `Address` (500), `Notes` (1000).
- `PurchaseInvoice.cs` & `PurchaseInvoiceLine.cs`:
  - Factory `CreateDraft(...)`, `UpdateDraft(...)`, `Approve(DateTimeOffset, string)`, `Cancel(DateTimeOffset, string)`.
  - Enforces non-empty lines, unique `ProductVariantId` per invoice, `AcceptedQuantity + RejectedQuantity == Quantity`, mandatory `RejectionReason` when `RejectedQuantity > 0`, discount bounds, and server-side recalculation of `LineTotal = Round2(AcceptedQuantity × UnitPurchasePrice)` (excluding rejected quantities), `Subtotal`, `DiscountAmount`, and `FinalTotal`.
  - Max lengths: `InvoiceNumber` (50), `SupplierInvoiceNumber` (100), `SkuSnapshot` (200), `RejectionReason` (500), `Notes` (1000), `UserId` (450).
- `SupplierPayment.cs`:
  - Factory `Create(...)`, `Void(string reason, DateTimeOffset voidedAtUtc, string voidedByUserId)`.
  - Enforces `Amount > 0` (scale `<= 2`), valid `PaymentMethod`, `Currency = "EGP"`, mandatory `VoidReason` on void, and prevents double-voiding.
  - Max lengths: `PaymentNumber` (50), `Currency` (3), `ReferenceNumber` (100), `Notes` (1000), `VoidReason` (500), `UserId` (450).
- `PurchaseReturn.cs` & `PurchaseReturnLine.cs`:
  - Factory `CreateDraft(...)`, `UpdateDraft(...)`, `Approve(DateTimeOffset, string)`, `Cancel(DateTimeOffset, string)`.
  - Enforces non-empty lines, unique `PurchaseInvoiceLineId` per return, positive `ReturnQuantity` (`decimal(18,3)`), mandatory `Reason`, and server-side `ReturnAmount = Round2(ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice)` and `TotalReturnAmount` calculation.
  - Max lengths: `ReturnNumber` (50), `SkuSnapshot` (200), `Reason` (500), `Notes` (1000), `UserId` (450).

### 3.2 Minimal Extension: `src/ClothingStoreERP.Domain/Inventory/`
- `InventoryEnums.cs`:
  - Add `StockMovementType.PurchaseReceipt = 3`, `StockMovementType.PurchaseReturn = 4`.
  - Add `StockMovementSource.PurchaseInvoice = 4`, `StockMovementSource.PurchaseReturn = 5`.
- `StockMovement.cs`:
  - Add nullable `Guid? PurchaseInvoiceId` and `Guid? PurchaseReturnId` properties.
  - Add `DefaultPurchaseReceiptReason = "Purchase invoice receipt"` and `DefaultPurchaseReturnReason = "Purchase return"`.
  - Add `CreatePurchaseReceipt(...)` and `CreatePurchaseReturn(...)` factory methods.
  - Existing factory methods pass `purchaseInvoiceId: null, purchaseReturnId: null`.

---

## 4. Application Layer Changes

### New Folder: `src/ClothingStoreERP.Application/Purchasing/`
- `PurchasingContracts.cs`:
  - `PurchasingDefaults` (`DefaultPageSize = 25`, `MaxPageSize = 100`, `CurrencyCode = "EGP"`).
  - `PurchasingOutcome` (`Succeeded`, `ValidationFailed`, `InsufficientStock`, `Conflict`, `NotFound`, `Failure`, `Cancelled`).
  - `PurchasingError`, `PurchasingResult`, `PurchasingResult<T>`.
  - Input records: `CreateSupplierInput`, `UpdateSupplierInput`, `SupplierSearchCriteria`, `PurchaseInvoiceLineInput`, `CreatePurchaseInvoiceInput`, `UpdatePurchaseInvoiceInput`, `PurchaseInvoiceSearchCriteria`, `RecordSupplierPaymentInput`, `VoidSupplierPaymentInput`, `SupplierPaymentSearchCriteria`, `PurchaseReturnLineInput`, `CreatePurchaseReturnInput`, `UpdatePurchaseReturnInput`, `PurchaseReturnSearchCriteria`.
  - Output records: `SupplierResult`, `PurchaseInvoiceSummaryResult`, `PurchaseInvoiceDetailResult` (explicitly exposing `TotalReturned`, `TotalPaid`, `NetPayable = MAX(InvoiceTotal - TotalReturned, 0)`, `RemainingBalance = MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)`, `CreditDueInformational = MAX(TotalReturned + TotalPaid - InvoiceTotal, 0)`), `PurchaseInvoiceLineResult` (`LineTotal = AcceptedQuantity × UnitPurchasePrice`), `SupplierPaymentResult`, `PurchaseReturnSummaryResult`, `PurchaseReturnDetailResult`, `PurchaseReturnLineResult` (`ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice`), `ReturnableInvoiceLineResult` (including `RemainingReturnableQuantity` and `AvailableStockQuantity`).
  - `IPurchasingStore` and `IPurchasingUseCases` covering:
    - Suppliers: list/search, get, create, update, activate, deactivate.
    - Purchase Invoices: list/search, get details (with computed `TotalPaid`, `TotalReturned`, `NetPayable`, `RemainingBalance`, `CreditDueInformational`, and per-line `AlreadyReturnedQuantity` / `RemainingReturnableQuantity`), create draft, update draft, approve, cancel.
    - Supplier Payments: list/search, get, record payment, void payment.
    - Purchase Returns: list/search, get details, get returnable lines for invoice, create draft, update draft, approve, cancel.
- `PurchasingUseCases.cs`:
  - Validates inputs, pagination, user IDs, whitespace normalization, and enum ranges.
  - Uses `TimeProvider.GetUtcNow()` for authoritative UTC timestamps.
  - Handles `OperationCanceledException` cleanly returning `Cancelled`.
  - Delegates persistence & atomic multi-write transactions to `IPurchasingStore`.

---

## 5. Infrastructure and Persistence Changes

### 5.1 Entity Configurations (`Persistence/Configurations/Purchasing/`)
- `PurchasingModelConstants.cs`: Table names, index names, check constraint names, shadow column names (`NormalizedName`, `NormalizedSupplierInvoiceNumber`, `RowVersion`).
- `SupplierConfiguration.cs`:
  - Table `Suppliers`, `NormalizedName` (`Latin1_General_100_BIN2`, unique index `IX_Suppliers_NormalizedName`).
- `PurchaseInvoiceConfiguration.cs` & `PurchaseInvoiceLineConfiguration.cs`:
  - Tables `PurchaseInvoices`, `PurchaseInvoiceLines`.
  - Unique index `IX_PurchaseInvoices_InvoiceNumber`.
  - Filtered unique index `UX_PurchaseInvoices_Supplier_SupplierInvoiceNumber` on `(SupplierId, NormalizedSupplierInvoiceNumber)` where `[NormalizedSupplierInvoiceNumber] IS NOT NULL AND [Status] <> 3` (`Cancelled`). Different suppliers may use the same optional `SupplierInvoiceNumber`.
  - `RowVersion` concurrency token on `PurchaseInvoices`.
  - Precision: quantities `decimal(18,3)`, prices/totals `decimal(18,2)`.
  - Check constraints: `[Subtotal] >= 0`, `[DiscountAmount] >= 0`, `[FinalTotal] >= 0`, `[Quantity] > 0`, `[AcceptedQuantity] >= 0`, `[RejectedQuantity] >= 0`, `[AcceptedQuantity] + [RejectedQuantity] = [Quantity]`, `[UnitPurchasePrice] >= 0`.
  - All FKs `DeleteBehavior.Restrict`.
- `SupplierPaymentConfiguration.cs`:
  - Table `SupplierPayments`, unique index `IX_SupplierPayments_PaymentNumber`, index on `(PurchaseInvoiceId, Status)`.
  - Check constraint: `[Amount] > 0`.
  - All FKs `DeleteBehavior.Restrict`.
- `PurchaseReturnConfiguration.cs` & `PurchaseReturnLineConfiguration.cs`:
  - Tables `PurchaseReturns`, `PurchaseReturnLines`.
  - Unique index `IX_PurchaseReturns_ReturnNumber`, `RowVersion` concurrency token on `PurchaseReturns`.
  - Precision: `ReturnQuantity` `decimal(18,3)`, prices/totals `decimal(18,2)`.
  - Check constraints: `[ReturnQuantity] > 0`, `[UnitPurchasePrice] >= 0`, `[TotalReturnAmount] >= 0`.
  - All FKs `DeleteBehavior.Restrict`.

### 5.2 Extended `StockMovementConfiguration.cs` & `InventoryModelConstants.cs`
- Map nullable `PurchaseInvoiceId` and `PurchaseReturnId` with `DeleteBehavior.Restrict`.
- Add filtered unique indexes:
  - `UX_StockMovements_PurchaseInvoice_Warehouse_Variant` (`[PurchaseInvoiceId] IS NOT NULL AND [MovementType] = 3`)
  - `UX_StockMovements_PurchaseReturn_Warehouse_Variant` (`[PurchaseReturnId] IS NOT NULL AND [MovementType] = 4`)

### 5.3 `ApplicationDbContext.cs`
- Add `DbSet`s: `Suppliers`, `PurchaseInvoices`, `PurchaseInvoiceLines`, `SupplierPayments`, `PurchaseReturns`, `PurchaseReturnLines`.
- Add `ApplyPurchasingNormalizedKeys()` called from both `SaveChanges` and `SaveChangesAsync`. For `PurchaseInvoice`, populate `NormalizedSupplierInvoiceNumber` only when optional `SupplierInvoiceNumber` is non-null/non-whitespace (otherwise `null`).

### 5.4 `PurchasingStore.cs` & DI Registration
- Create `src/ClothingStoreERP.Infrastructure/Purchasing/PurchasingStore.cs`.
- Implement atomic transactions for:
  - `ApprovePurchaseInvoiceAsync`: acquire sorted variant `sp_getapplock`s → reload invoice & lines → assert `Draft` → verify no existing receipt movements → apply `StockBalance.ApplyMovement(Increase, AcceptedQuantity)` for lines with `AcceptedQuantity > 0` → insert `StockMovement`s → mark `Approved` → `SaveChangesAsync` → commit.
  - `RecordSupplierPaymentAsync`: lock invoice (`sp_getapplock` resource `ClothingStoreERP:Purchasing:Invoice:{invoiceId:N}`) → reload invoice + active payments + approved returns → assert `Status == Approved` (no payments before approval) and `Amount <= MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)` → insert `SupplierPayment` → commit.
  - `ApprovePurchaseReturnAsync`: acquire invoice lock + sorted variant `sp_getapplock`s → reload return & invoice & approved prior returns → assert `Draft`, `ReturnQuantity <= RemainingReturnableQuantity`, and `ReturnQuantity <= AvailableStockQuantity` (same `ProductVariant` in default warehouse) → apply `StockBalance.ApplyMovement(Decrease, ReturnQuantity)` (catch `InsufficientStockException`) → insert `StockMovement`s → mark `Approved` → commit.
- Map SQL errors (`2601`/`2627` → duplicate supplier name, duplicate invoice number, duplicate movement conflict; `547` → foreign key / check constraint failure) and `DbUpdateConcurrencyException` → `Conflict`, clearing `ChangeTracker` on failure.
- Register `IPurchasingStore` / `PurchasingStore` and `IPurchasingUseCases` / `PurchasingUseCases` in `Infrastructure/DependencyInjection.cs`.

### 5.5 Migration (Only After Approval During Implementation)
- One new EF Core migration: `PurchasingFoundation`. Do **not** modify any existing migration.

---

## 6. Web Layer Changes

- **Controller**: `src/ClothingStoreERP.Web/Controllers/PurchasingController.cs` (`[Authorize(Policy = "AdminOnly")]`).
- **ViewModels**: `src/ClothingStoreERP.Web/Models/PurchasingViewModels.cs`.
- **Views (`src/ClothingStoreERP.Web/Views/Purchasing/`)**:
  - `_PurchasingAlerts.cshtml`
  - `Suppliers.cshtml`, `CreateSupplier.cshtml`, `EditSupplier.cshtml`
  - `Invoices.cshtml`, `CreateInvoice.cshtml`, `EditInvoice.cshtml`, `InvoiceDetails.cshtml` (clearly displays both **System Invoice Number** `PINV-...` and optional **Supplier Invoice Number**; `InvoiceDetails` shows lines, totals, balance summary, Payments panel + Record/Void actions, Returns panel + Create Return action)
  - `Payments.cshtml` (filterable list with Void action)
  - `Returns.cshtml`, `CreateReturn.cshtml`, `EditReturn.cshtml`, `ReturnDetails.cshtml`
- **Client Script**: `src/ClothingStoreERP.Web/wwwroot/js/purchasing.js` (dynamic add/remove invoice line rows, accepted/rejected/discount live preview; no authoritative business logic).
- **Navigation**: Add a `Purchasing` group (`Suppliers`, `Invoices`, `Payments`, `Returns`) to `SidebarNavigation.cs` for `Admin` role, plus icon names in `GetIconName(...)`.
- **Localization**: Add `Purchasing_*` keys to `SharedResource.resx`, `SharedResource.ar-EG.resx`, and `SharedResource.cs` (for DataAnnotation error properties).

---

### 6.1 Payment UX & Initial Payment Enhancement
- **Domain (`PurchaseInvoice`):** Persists optional draft initial payment intent: `InitialPaidAmount` (`decimal(18,2)`, default `0`, `0 <= value <= FinalTotal`), `InitialPaymentMethod` (`PaymentMethod?`, required when `InitialPaidAmount > 0`, cleared to `null` when `InitialPaidAmount == 0`), and `InitialPaymentReferenceNumber` (`nvarchar(100)?`, optional for `BankTransfer`/`VodafoneCash`, cleared to `null` for `Cash` or `InitialPaidAmount == 0`).
- **Atomic Approval (`PurchasingStore.ApprovePurchaseInvoiceAsync`):** Inside the single `IDbContextTransaction`, approves the invoice, updates `StockBalance` + appends `StockMovement`s for accepted quantities, and if `InitialPaidAmount > 0` verifies no payment exists yet for this invoice and creates the real `SupplierPayment` (`Amount = InitialPaidAmount`, `PaymentMethod = InitialPaymentMethod`, `PaymentDate = InvoiceDate`, `ReferenceNumber = InitialPaymentReferenceNumber` for non-Cash methods, `PAY-{yyyyMMdd}-{id[..8]}`).
- **Independent Supplier Payments Page:** Adds `GET /Purchasing/CreatePayment` and `POST /Purchasing/CreatePayment` (plus `GET /Purchasing/EligibleInvoices` JSON lookup for the selected supplier), calling the **exact same** `IPurchasingUseCases.RecordSupplierPaymentAsync(...)` use case used by `InvoiceDetails`.
- **Views & JS:** Updates `CreateInvoice.cshtml`, `EditInvoice.cshtml`, `purchasing.js` with the 3-field payment summary (`Invoice Total`, `Paid Amount`, `Remaining Amount`) and conditional `Payment Method` selector when `Paid Amount > 0`. Adds `CreatePayment.cshtml` and a **Record Payment** button on `Payments.cshtml`.

## 7. Testing Strategy

### 7.1 Unit Tests (`tests/ClothingStoreERP.UnitTests/Purchasing/`) — No DB
- `PurchasingDomainTests.cs`: Supplier name trim/preserve internal spaces/comparison key; invoice totals (`LineTotal = AcceptedQuantity × UnitPurchasePrice`, **rejected quantities excluded from invoice totals**) & discounts (fixed, percentage, boundary `0%`/`100%`, exceeding subtotal, accepted+rejected breakdown, mandatory rejection reason); payment validation & void rules; return line validation (`ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice`) & lifecycle transitions; extended `StockMovement` factory methods.
- `PurchasingUseCasesTests.cs`: In-memory fake `IPurchasingStore`; validates error mapping, cancellation, `TimeProvider` usage, inactive supplier rejection, duplicate checks, optional `SupplierInvoiceNumber` trimming/uniqueness, no payment before invoice approval, rejection of payments exceeding remaining balance, over-return rejection, **returns exceeding available stock rejected**, **returns reducing outstanding balances**, **returns after full or partial payment causing `TotalReturned + TotalPaid > InvoiceTotal` to produce accurate `CreditDueInformational`**, and **multiple partial payments and returns producing correct balances**.
- `PurchasingPersistenceModelTests.cs`: Builds EF model via `ModelBuilder` (no DB) and verifies table names, decimal precisions `(18,3)` and `(18,2)`, `Latin1_General_100_BIN2` collations, unique/filtered indexes, `RowVersion`, check constraints, and `DeleteBehavior.Restrict`.
- `PurchasingViewModelTests.cs`: ViewModel validation attributes and culture-independent binding.
- Update `SidebarNavigationTests.cs` for the new Purchasing group and verify `SharedResourceTests.cs` passes with 1:1 parity.

### 7.2 Integration Tests (`tests/ClothingStoreERP.IntegrationTests/Purchasing/`) — DB Required (Isolated `*_Test` DB Only, After Approval)
- `PurchasingPersistenceSqlTests.cs`: Supplier uniqueness (case-insensitive, Arabic & English), **two invoice numbers (required unique `PINV-{yyyyMMdd}-{id[..8]}` and optional per-supplier case-insensitive `SupplierInvoiceNumber`, reusable by different suppliers and after cancellation)**, invoice approval atomicity & stock increase (only accepted qty; **rejected quantities excluded from invoice totals and inventory**), duplicate invoice approval rejection (DB unique index), concurrent invoice/payment/return locking, **no payments before approval**, rejection of payments exceeding remaining balance, void payment exclusion from balances, **multiple partial payments and returns producing correct `RemainingBalance` and `CreditDueInformational`** (including **returns after full or partial payment where combined `TotalReturned + TotalPaid > InvoiceTotal` creates informational credit due** and **returns reducing outstanding balances**), purchase return stock decrease, **returns exceeding available stock rejected with negative-stock rollback**, and over-return rejection.
- `PurchasingUiIntegrationTests.cs`: Auth (`AdminOnly`), antiforgery, AR/EN rendering & RTL/LTR, duplicate supplier name exact message verification, end-to-end supplier → invoice → approve → pay → void → return flow.

---

## 8. Implementation Sequence

1. **Phase 1 — Domain**: Inventory `StockMovement` additive extension → Purchasing enums, `MoneyValidation`, `Supplier`, `PurchaseInvoice`/`Line`, `SupplierPayment`, `PurchaseReturn`/`Line` → Domain unit tests.
2. **Phase 2 — Application**: `PurchasingContracts` & `PurchasingUseCases` → Use-case unit tests.
3. **Phase 3 — Infrastructure**: EF configurations, `StockMovementConfiguration` extension, `ApplicationDbContext` updates, `PurchasingStore`, DI registration → Persistence model unit tests → EF migration generation (only after user approval).
4. **Phase 4 — Web & Localization**: `SharedResource` (`en-US`/`ar-EG`), `SidebarNavigation`, `PurchasingViewModels`, `PurchasingController`, Razor views, `purchasing.js` → ViewModel, Sidebar, and Resource parity unit tests.
5. **Phase 5 — Integration Tests & Verification**: Guarded SQL Server & UI integration tests (only against approved isolated `*_Test` database).
