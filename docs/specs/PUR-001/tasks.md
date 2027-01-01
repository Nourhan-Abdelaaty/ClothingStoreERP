# Purchasing & Suppliers Module — Implementation Tasks

**Feature ID:** PUR-001  
**Folder:** `docs/specs/PUR-001/`  
**Status:** Complete — All Phases 1–7 Implemented & Unit-Verified (841/841 Unit Tests Passing on 2027-01-01)  
**Rule:** All business open questions (`OQ-01` through `OQ-07`) are approved. Do **not** begin implementation until the user explicitly requests starting Phase 1. Execute sequentially respecting dependencies.

> **Verification Legend:**
> - **No DB:** Verifiable via `dotnet build` / `dotnet test` (UnitTests) with no database connection.
> - **DB Required:** Requires an explicitly approved, isolated local `*_Test` SQL Server database target.

---

## Phase 1: Domain Model (No DB)

- [x] **T-01: Extend Inventory `StockMovement` and enums for purchasing source documents**
  - **Objective:** Enable immutable stock ledger entries for Purchase Invoice receipts and Purchase Returns following the existing Inventory FK pattern.
  - **Scope:** Add `PurchaseReceipt = 3`, `PurchaseReturn = 4` to `StockMovementType`; add `PurchaseInvoice = 4`, `PurchaseReturn = 5` to `StockMovementSource`; add nullable `PurchaseInvoiceId`, `PurchaseReturnId`, and factory methods `CreatePurchaseReceipt(...)` / `CreatePurchaseReturn(...)` to `StockMovement`.
  - **Relevant files:** `src/ClothingStoreERP.Domain/Inventory/InventoryEnums.cs`, `src/ClothingStoreERP.Domain/Inventory/StockMovement.cs`.
  - **Dependencies:** Explicit user instruction to begin implementation (all business decisions `OQ-01`–`OQ-07` are approved).
  - **Acceptance criteria:** Existing `OpeningBalance`, `ManualAdjustment`, and `StocktakeVariance` factories remain unchanged and pass existing tests; new factories enforce positive `decimal(18,3)` quantity, non-empty source document ID, `SkuSnapshot`, and immutability.
  - **Required tests:** Unit tests in `InventoryDomainTests.cs` or `PurchasingDomainTests.cs` (No DB).

- [x] **T-02: Add Purchasing enums, `MoneyValidation`, and `Supplier` entity**
  - **Objective:** Create core purchasing enums, `decimal(18,2)` validation/rounding helper, and `Supplier` aggregate.
  - **Scope:** Add `PurchaseInvoiceStatus`, `DiscountType`, `PaymentMethod`, `SupplierPaymentStatus`, `PurchaseReturnStatus`, `MoneyValidation`, and `Supplier` (`Create`, `UpdateDetails`, `Activate`, `Deactivate`, `GetNameComparisonKey`).
  - **Relevant files:** `src/ClothingStoreERP.Domain/Purchasing/PurchasingEnums.cs`, `MoneyValidation.cs`, `Supplier.cs`.
  - **Dependencies:** T-01.
  - **Acceptance criteria:** Name is trimmed at ends while preserving internal whitespace; `GetNameComparisonKey()` returns uppercase trimmed key; default `IsActive = true`; no hard-delete method; zero EF/Identity dependencies.
  - **Required tests:** Domain unit tests for `MoneyValidation` and `Supplier` (No DB).

- [x] **T-03: Add `PurchaseInvoice` and `PurchaseInvoiceLine` entities**
  - **Objective:** Model direct Purchase Invoices with variant-level lines, accepted/rejected quantities, and overall fixed/percentage discount calculation.
  - **Scope:** Implement `PurchaseInvoice` (`CreateDraft`, `UpdateDraft`, `Approve`, `Cancel`) and `PurchaseInvoiceLine` reusing `QuantityValidation` and `MoneyValidation`.
  - **Relevant files:** `src/ClothingStoreERP.Domain/Purchasing/PurchaseInvoice.cs`, `PurchaseInvoiceLine.cs`.
  - **Dependencies:** T-02.
  - **Acceptance criteria:** Enforces `>= 1` line, no duplicate `ProductVariantId`, **required System Invoice Number (`PINV-{yyyyMMdd}-{id[..8]}`) and optional trimmed `SupplierInvoiceNumber`**, `AcceptedQuantity + RejectedQuantity == Quantity`, mandatory `RejectionReason` when `RejectedQuantity > 0`, `LineTotal = Round2(AcceptedQuantity × UnitPurchasePrice)` (rejected quantities excluded from payable totals and inventory), percentage discount `0–100`, fixed discount `<= Subtotal`, `FinalTotal >= 0`, `Draft → Approved/Cancelled` lifecycle, and immutable Approved/Cancelled state (no editing/deletion of Approved invoices).
  - **Required tests:** Domain unit tests covering totals, rounding, **rejected quantities excluded from invoice totals**, discounts, breakdown checks, and invalid state transitions (No DB).

- [x] **T-04: Add `SupplierPayment` entity**
  - **Objective:** Model invoice-linked EGP supplier payments with soft-void support.
  - **Scope:** Implement `SupplierPayment` (`Create`, `Void`) with `PaymentMethod` (`Cash`, `BankTransfer`, `VodafoneCash`), `Currency = "EGP"`, and mandatory `VoidReason`.
  - **Relevant files:** `src/ClothingStoreERP.Domain/Purchasing/SupplierPayment.cs`.
  - **Dependencies:** T-02.
  - **Acceptance criteria:** Enforces `Amount > 0` with scale `<= 2`, valid `PaymentMethod`, non-empty invoice/supplier IDs, mandatory `VoidReason` when voiding, and rejects double-voiding.
  - **Required tests:** Domain unit tests for payment creation and voiding (No DB).

- [x] **T-05: Add `PurchaseReturn` and `PurchaseReturnLine` entities**
  - **Objective:** Model Purchase Returns referencing an approved Purchase Invoice and its returnable lines.
  - **Scope:** Implement `PurchaseReturn` (`CreateDraft`, `UpdateDraft`, `Approve`, `Cancel`) and `PurchaseReturnLine` reusing `QuantityValidation` and `MoneyValidation`.
  - **Relevant files:** `src/ClothingStoreERP.Domain/Purchasing/PurchaseReturn.cs`, `PurchaseReturnLine.cs`.
  - **Dependencies:** T-02, T-03.
  - **Acceptance criteria:** Enforces `>= 1` line, no duplicate `PurchaseInvoiceLineId`, positive `ReturnQuantity`, mandatory `Reason`, server-computed `ReturnAmount = Round2(ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice)` and `TotalReturnAmount`, and `Draft → Approved/Cancelled` lifecycle.
  - **Required tests:** Domain unit tests for return validation, `ReturnAmount` calculation, and lifecycle transitions (No DB).

- [x] **T-06: Write Purchasing domain unit test suite**
  - **Objective:** Thoroughly verify all Phase 1 domain invariants without a database.
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingDomainTests.cs`.
  - **Relevant files:** `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingDomainTests.cs`.
  - **Dependencies:** T-01 through T-05.
  - **Acceptance criteria:** All unit tests compile and pass with 100% coverage of invariants and edge cases, including **rejected quantities excluded from invoice totals** and `ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice`.
  - **Required tests:** `dotnet test tests/ClothingStoreERP.UnitTests` (No DB).

---

## Phase 2: Application Contracts & Use Cases (No DB)

- [x] **T-07: Define Purchasing application contracts**
  - **Objective:** Define store port, use-case interface, DTOs, and outcome/error types following `INV-001` conventions.
  - **Scope:** Create `PurchasingContracts.cs` (`PurchasingDefaults`, `PurchasingOutcome`, `PurchasingError`, `PurchasingResult`, `PurchasingResult<T>`, inputs, results including `RemainingBalance = MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)`, `CreditDueInformational = MAX(TotalReturned + TotalPaid - InvoiceTotal, 0)`, `ReturnAmount`, `RemainingReturnableQuantity`, and `AvailableStockQuantity`, plus `IPurchasingStore`, `IPurchasingUseCases`). Reuse `PagedResult<T>` from `Application.Inventory`.
  - **Relevant files:** `src/ClothingStoreERP.Application/Purchasing/PurchasingContracts.cs`.
  - **Dependencies:** T-05.
  - **Acceptance criteria:** Zero EF/Web dependencies; covers Suppliers, Invoices, Payments, and Returns; no generic repository/UoW.
  - **Required tests:** Solution builds cleanly (No DB).

- [x] **T-08: Implement `PurchasingUseCases`**
  - **Objective:** Orchestrate validation, pagination, timestamps (`TimeProvider`), cancellation, and store delegation for all four functional areas.
  - **Scope:** Create `PurchasingUseCases.cs` implementing `IPurchasingUseCases`.
  - **Relevant files:** `src/ClothingStoreERP.Application/Purchasing/PurchasingUseCases.cs`.
  - **Dependencies:** T-07.
  - **Acceptance criteria:** Trims/normalizes inputs, rejects invalid IDs/enums/scales/pagination, uses `TimeProvider.GetUtcNow()`, maps `OperationCanceledException` to `Cancelled`, and never swallows store conflicts or `InsufficientStock`.
  - **Required tests:** `PurchasingUseCasesTests.cs` (T-09).

- [x] **T-09: Write Purchasing use-case unit tests**
  - **Objective:** Verify application-layer validation and orchestration with an in-memory fake `IPurchasingStore`.
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingUseCasesTests.cs`.
  - **Relevant files:** `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingUseCasesTests.cs`.
  - **Dependencies:** T-08.
  - **Acceptance criteria:** Tests cover all four modules (success, validation failures, duplicate errors, cancellation, timestamp propagation) plus explicit cases for:
    - Rejected quantities excluded from invoice totals.
    - No supplier payments allowed before invoice approval.
    - Returns reducing outstanding balances.
    - Returns after full or partial payment where combined `TotalReturned + TotalPaid > InvoiceTotal` creating accurate `CreditDueInformational` (while rejecting any individual payment exceeding `RemainingBalance`).
    - Returns exceeding available stock being rejected.
    - Multiple partial payments and returns producing correct `RemainingBalance` and `CreditDueInformational`.
  - **Required tests:** `dotnet test tests/ClothingStoreERP.UnitTests` (No DB).

---

## Phase 3: Infrastructure & Persistence

- [x] **T-10: Add EF Core configurations and extend `StockMovementConfiguration`**
  - **Objective:** Configure Purchasing tables, indexes, check constraints, collations, concurrency tokens, and Inventory FK extensions.
  - **Scope:** Create `PurchasingModelConstants.cs`, `SupplierConfiguration.cs`, `PurchaseInvoiceConfiguration.cs`, `PurchaseInvoiceLineConfiguration.cs`, `SupplierPaymentConfiguration.cs`, `PurchaseReturnConfiguration.cs`, `PurchaseReturnLineConfiguration.cs`. Extend `InventoryModelConstants.cs` and `StockMovementConfiguration.cs` with `PurchaseInvoiceId`, `PurchaseReturnId`, and filtered unique indexes.
  - **Relevant files:** `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Purchasing/*`, `src/ClothingStoreERP.Infrastructure/Persistence/Configurations/Inventory/InventoryModelConstants.cs`, `StockMovementConfiguration.cs`.
  - **Dependencies:** T-08.
  - **Acceptance criteria:** `ValueGeneratedNever()` GUID PKs, `DeleteBehavior.Restrict` on all FKs, `decimal(18,3)` quantities, `decimal(18,2)` money, `Latin1_General_100_BIN2` collations on normalized columns, `RowVersion` on `PurchaseInvoice` and `PurchaseReturn`, unique indexes on `PINV-...`/`PRET-...`/`PAY-...`, filtered unique index on `(SupplierId, NormalizedSupplierInvoiceNumber)` where `[NormalizedSupplierInvoiceNumber] IS NOT NULL AND [Status] <> 3`, and filtered unique indexes preventing duplicate stock movements.
  - **Required tests:** `PurchasingPersistenceModelTests.cs` (T-13).

- [x] **T-11: Update `ApplicationDbContext` and DI registration**
  - **Objective:** Register Purchasing `DbSet`s, normalized-key population, and services using the single existing `ApplicationDbContext`.
  - **Scope:** Update `ApplicationDbContext.cs` (`DbSet<>`s + `ApplyPurchasingNormalizedKeys()` in `SaveChanges`/`SaveChangesAsync`) and `DependencyInjection.cs` (`IPurchasingStore`/`PurchasingStore`, `IPurchasingUseCases`/`PurchasingUseCases`).
  - **Relevant files:** `src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs`, `src/ClothingStoreERP.Infrastructure/DependencyInjection.cs`.
  - **Dependencies:** T-10.
  - **Acceptance criteria:** `GuardStockMovementImmutability()` remains intact; no second DbContext introduced; `TimeProvider.System` reused.
  - **Required tests:** `PurchasingPersistenceModelTests.cs` (T-13).

- [x] **T-12: Implement `PurchasingStore`**
  - **Objective:** Implement all queries and atomic transactional commands (including `sp_getapplock` Inventory integration) in `PurchasingStore`.
  - **Scope:** Create `src/ClothingStoreERP.Infrastructure/Purchasing/PurchasingStore.cs` implementing `IPurchasingStore` with:
    - Supplier CRUD + case-insensitive duplicate handling.
    - Invoice CRUD + filtered unique supplier invoice number + atomic `ApprovePurchaseInvoiceAsync` (using same `sp_getapplock` resource key format as `InventoryStore`).
    - Payment listing + locked `RecordSupplierPaymentAsync` (requiring `Status == Approved` and checking `Amount <= MAX(InvoiceTotal - TotalReturned - TotalPaid, 0)`) + `VoidSupplierPaymentAsync`.
    - Return listing + returnable-lines query + atomic `ApprovePurchaseReturnAsync` (invoice lock + sorted variant locks + verifying `ReturnQuantity <= RemainingReturnableQuantity` AND `ReturnQuantity <= AvailableStockQuantity` + `StockBalance.ApplyMovement(Decrease, ...)` + `InsufficientStockException` handling).
    - SQL error mapping (`2601`, `2627`, `547`) and `ChangeTracker.Clear()` on failure.
  - **Relevant files:** `src/ClothingStoreERP.Infrastructure/Purchasing/PurchasingStore.cs`.
  - **Dependencies:** T-11.
  - **Acceptance criteria:** Exact duplicate-name error code mapped cleanly; zero duplicate stock posting possible; negative stock prevented; atomic rollback on any failure.
  - **Required tests:** Build check (No DB) + `PurchasingPersistenceSqlTests.cs` (T-19, DB Required).

- [x] **T-13: Write Purchasing persistence model unit tests**
  - **Objective:** Verify EF Core model metadata without connecting to a database.
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingPersistenceModelTests.cs`.
  - **Relevant files:** `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingPersistenceModelTests.cs`.
  - **Dependencies:** T-11, T-12.
  - **Acceptance criteria:** Verifies tables, precisions, collations, unique/filtered indexes, check constraints, `RowVersion`, and `DeleteBehavior.Restrict`.
  - **Required tests:** `dotnet test tests/ClothingStoreERP.UnitTests` (No DB).

- [x] **T-14: Generate `PurchasingFoundation` EF Core migration**
  - **Objective:** Add a single additive migration without modifying existing migrations.
  - **Scope:** Generate migration using `dotnet ef migrations add PurchasingFoundation` (do **not** apply to production DB without separate approval).
  - **Relevant files:** `src/ClothingStoreERP.Infrastructure/Persistence/Migrations/*_PurchasingFoundation.cs`.
  - **Dependencies:** T-12, T-13, and explicit user authorization to run migration generation.
  - **Acceptance criteria:** Migration creates only Purchasing tables and adds nullable columns/indexes to `StockMovements`; existing migrations untouched.
  - **Required tests:** Review generated migration code + apply only against approved isolated `*_Test` DB during Phase 5.

---

## Phase 4: Web UI, Navigation & Localization (No DB)

- [x] **T-15: Add `ar-EG` and `en-US` localization keys**
  - **Objective:** Localize all Purchasing UI strings, enum labels, and exact validation messages.
  - **Scope:** Add `Purchasing_*` keys to `SharedResource.resx`, `SharedResource.ar-EG.resx`, and static properties in `SharedResource.cs`. Include exact duplicate supplier name message (`يوجد مورد بهذا الاسم.` / `A supplier with this name already exists.`).
  - **Relevant files:** `src/ClothingStoreERP.Web/Resources/SharedResource.resx`, `SharedResource.ar-EG.resx`, `SharedResource.cs`.
  - **Dependencies:** T-07.
  - **Acceptance criteria:** 1:1 key parity with zero blank or duplicate values.
  - **Required tests:** `SharedResourceTests.cs` (No DB).

- [x] **T-16: Add Purchasing ViewModels, Controller, and Sidebar Navigation**
  - **Objective:** Expose Admin-only MVC endpoints and navigation group for Suppliers, Invoices, Payments, and Returns.
  - **Scope:** Create `PurchasingViewModels.cs` and `PurchasingController.cs` (`[Authorize(Policy = "AdminOnly")]`); update `SidebarNavigation.cs` with Purchasing group and icon names.
  - **Relevant files:** `src/ClothingStoreERP.Web/Models/PurchasingViewModels.cs`, `src/ClothingStoreERP.Web/Controllers/PurchasingController.cs`, `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs`.
  - **Dependencies:** T-08, T-15.
  - **Acceptance criteria:** All actions validate antiforgery (global filter), map `PurchasingOutcome` cleanly to localized errors/alerts, and never bypass backend validation.
  - **Required tests:** `PurchasingViewModelTests.cs` and updated `SidebarNavigationTests.cs` (No DB).

- [x] **T-17: Build Purchasing Razor views and `purchasing.js`**
  - **Objective:** Deliver RTL/LTR Bootstrap views for all four functional areas with minimal dynamic line-entry JS.
  - **Scope:** Create views under `src/ClothingStoreERP.Web/Views/Purchasing/` (`_PurchasingAlerts`, `Suppliers`, `CreateSupplier`, `EditSupplier`, `Invoices`, `CreateInvoice`, `EditInvoice`, `InvoiceDetails`, `Payments`, `Returns`, `CreateReturn`, `EditReturn`, `ReturnDetails`) and `wwwroot/js/purchasing.js`.
  - **Relevant files:** `src/ClothingStoreERP.Web/Views/Purchasing/*`, `src/ClothingStoreERP.Web/wwwroot/js/purchasing.js`.
  - **Dependencies:** T-16.
  - **Acceptance criteria:** Clean RTL (`ar-EG`) and LTR (`en-US`) layout; clear status badges; `Invoices`, `CreateInvoice`, `EditInvoice`, and `InvoiceDetails` clearly distinguish **System Invoice Number** (`PINV-{yyyyMMdd}-{id[..8]}`) and optional **Supplier Invoice Number**; `InvoiceDetails` displays balance summary (`NetPayable`, `TotalPaid`, `TotalReturned`, `RemainingBalance`, optional `CreditDueInformational`), Payments list + Record/Void forms, and Returns list + Create Return link.
  - **Required tests:** Solution builds cleanly (No DB); UI integration tests in T-20 (DB Required).

- [x] **T-18: Write Web ViewModel and navigation unit tests**
  - **Objective:** Verify ViewModel validation attributes and Purchasing sidebar links/icons.
  - **Scope:** Create `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingViewModelTests.cs` and update `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs`.
  - **Relevant files:** `tests/ClothingStoreERP.UnitTests/Purchasing/PurchasingViewModelTests.cs`, `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs`.
  - **Dependencies:** T-16, T-17.
  - **Acceptance criteria:** All unit tests pass with no database connection.
  - **Required tests:** `dotnet test tests/ClothingStoreERP.UnitTests` (No DB).

---

## Phase 5: Integration Tests & Final Verification (DB Required)

- [x] **T-19: Write SQL Server persistence & concurrency integration tests**
  - **Objective:** Verify database constraints, atomicity, locking, and idempotency against an isolated `*_Test` SQL Server database.
  - **Scope:** Create `tests/ClothingStoreERP.IntegrationTests/Purchasing/PurchasingPersistenceSqlTests.cs` covering:
    - Supplier case-insensitive uniqueness (AR & EN) and internal whitespace preservation.
    - **System document numbers (`PINV-`, `PRET-`, `PAY-`) and optional `SupplierInvoiceNumber`** (per-supplier case-insensitive uniqueness across non-cancelled invoices, reuse by different suppliers and after Draft cancellation).
    - Invoice approval increasing `StockBalance` by `AcceptedQuantity` only and creating immutable `StockMovement`s; **rejected quantities excluded from invoice totals and inventory**.
    - Concurrent/duplicate invoice approval prevention.
    - **No payments allowed before invoice approval**; multiple partial payments, rejection of payments exceeding `RemainingBalance`, void payment exclusion.
    - **Returns reducing outstanding balances**, **returns after full or partial payment where combined `TotalReturned + TotalPaid > InvoiceTotal` creating informational credit due**, and **multiple partial payments and returns producing correct `RemainingBalance` and `CreditDueInformational`**.
    - Purchase return decreasing `StockBalance`, over-return rejection, and **returns exceeding available stock rejected with negative-stock rollback**.
  - **Relevant files:** `tests/ClothingStoreERP.IntegrationTests/Purchasing/PurchasingPersistenceSqlTests.cs`.
  - **Dependencies:** T-14, explicit user approval for isolated `*_Test` DB.
  - **Acceptance criteria:** All SQL integration tests pass against isolated `*_Test` database.
  - **Required tests:** Guarded `dotnet test` (DB Required).

- [x] **T-20: Write Purchasing UI integration tests**

---

## Phase 6: Payment UX & Initial Payment Workflow Enhancement

- [x] **T-21: Add `InitialPaidAmount` and `InitialPaymentMethod` to `PurchaseInvoice`, contracts, use cases, and persistence**
  - **Objective:** Persist optional initial payment intent on Draft invoices and create a real `SupplierPayment` atomically during `ApprovePurchaseInvoiceAsync` when `InitialPaidAmount > 0`.
  - **Dependencies:** T-01–T-18.
  - **Acceptance criteria:** `0 <= InitialPaidAmount <= FinalTotal`; `InitialPaymentMethod` required when `InitialPaidAmount > 0`; `PaymentDate = InvoiceDate`; atomic single-transaction approval + stock receipt + initial payment creation; no duplicate initial payment on retry; additive migration `PurchaseInvoiceInitialPayment`.

- [x] **T-22: Complete independent Supplier Payments page (`CreatePayment`) and Purchase Invoice payment summary UI**
  - **Objective:** Add the 3-field payment summary (`Invoice Total`, `Paid Amount`, `Remaining Amount`) + conditional `Payment Method` on `CreateInvoice`/`EditInvoice`, and add full `CreatePayment` flow on the independent Payments page sharing `RecordSupplierPaymentAsync`.
  - **Dependencies:** T-21.
  - **Acceptance criteria:** Clean AR/EN RTL/LTR UI; `Remaining Amount` updates live in `purchasing.js`; independent Payments page lists payments and creates new payments against eligible approved invoices via the shared use case.

- [x] **T-23: Add database-free unit tests for initial payment workflow and independent payment entry**
  - **Objective:** Verify all initial payment validation rules, real `SupplierPayment` creation, date/method rules, no duplicate payment on repeated approval, and shared use-case invocation.
  - **Dependencies:** T-21, T-22.
  - **Acceptance criteria:** All database-free unit tests compile and pass.

- [x] **T-24: Persist `InitialPaymentReferenceNumber` on `PurchaseInvoice` and pass to initial `SupplierPayment`**
  - **Objective:** Persist optional initial payment reference number across Draft Save → Edit → Approve (cleared for Cash or zero paid amount).
  - **Dependencies:** T-21–T-23.
  - **Acceptance criteria:** Nullable `nvarchar(100)` column added via additive migration `PurchaseInvoiceInitialPaymentReferenceNumber` (unapplied); copied to `SupplierPayment.ReferenceNumber` on approval; covered by unit tests.
  - **Objective:** Verify authorization, localization (AR/EN, RTL/LTR), exact duplicate error messages, and end-to-end MVC workflows.
  - **Scope:** Create `tests/ClothingStoreERP.IntegrationTests/Purchasing/PurchasingUiIntegrationTests.cs`.
  - **Relevant files:** `tests/ClothingStoreERP.IntegrationTests/Purchasing/PurchasingUiIntegrationTests.cs`.
  - **Dependencies:** T-17, T-19.
  - **Acceptance criteria:** Unauthenticated/non-Admin blocked; AR/EN pages render expected strings; end-to-end supplier → invoice → approve → pay → void → return succeeds.
  - **Required tests:** Guarded `dotnet test` (DB Required).

---

## Phase 7: Post-MVP Extensions & Hardening (Verified 2027-01-01)

- [x] **T-25: Multi-warehouse receiving/returns and Units of Measure (`UoM`) snapshots**
  - **Scope:** Added `WarehouseId` on `PurchaseInvoice`/`PurchaseReturn`, warehouse filters, `ReturnableStock` JSON endpoint, and `UoM` conversion/snapshot fields (`UnitOfMeasureId`, `UnitNameSnapshot`, `ConversionFactorSnapshot`, `BaseQuantity`, `BaseAcceptedQuantity`) with fractional-quantity checks.

- [x] **T-26: Per-line discount proration & immediate supplier refund on return approval**
  - **Scope:** Added `ApplyPerLineDiscountProration(...)` on `PurchaseReturn` and atomic `CreateAndApprovePurchaseReturnAsync`, `UpdateAndApprovePurchaseReturnAsync`, and `ApprovePurchaseReturnWithRefundAsync`.

- [x] **T-27: Supplier refund void support (`VoidSupplierRefundAsync`)**
  - **Scope:** Added `SupplierRefundStatus`, `SupplierRefund.Void(...)`, `SupplierCreditEntryType.RefundVoidReversal`, `VoidSupplierRefundAsync` (with GL reversal), `_VoidSupplierRefundModal.cshtml`, UI integration in `SupplierDetails`/`SupplierRefunds`, `AccountingStore`/`DashboardStore` updates, and additive migration `20270101192412_AddSupplierRefundVoidSupport`.

- [x] **T-28: Unified Supplier Statement, Payment Receipt & Excel exports**
  - **Scope:** Added `GetSupplierStatementAsync`, `SupplierStatement.cshtml`, `PaymentReceipt.cshtml`, and `PurchasingExcelService` (`ExportSupplierStatementExcel`, `ExportInvoiceExcel`, `ExportReturnExcel`, `ExportPaymentExcel`).

- [x] **T-29: Review hardening, permission consistency, localization & unit tests**
  - **Scope:** Normalized `ReferenceNumber = null` for `Cash` in `SupplierPayment.Create` and `PurchasingUseCases.RecordSupplierPaymentAsync`; localized `Voided:` prefix in `SupplierCreditNoteLocalizer` and `SupplierStatement.cshtml`; completed missing `LocalizeError` mappings and EN/AR keys; gated payment/settlement/refund/void/return buttons with `IScreenPermissionService` across Purchasing views and safe `VoidRefund` redirect; populated warehouse/settlement metadata in `GetInvoiceAsync` returns and `GetSupplierPayableSummaryAsync`; linked `SupplierRefundId` in `SupplierDetails.cshtml`; added unit tests across `PurchasingDomainTests`, `PurchasingUseCasesTests`, and `PurchasingSupplierCreditControllerTests` (841/841 passing in Release build, 0 warnings/0 errors).
