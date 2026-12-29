# Accounting Foundation Module — Business and Functional Specification

**Feature ID:** ACC-001  
**Folder:** `docs/specs/ACC-001-accounting/`  
**Status:** Approved — Final Decisions Applied (Documentation Only; Pending Explicit Approval to Begin Implementation)  
**Follow-Up Amendments:** [ACC-002 Go-Live Hardening & Automated Year-End Closing](../ACC-002-go-live-hardening-and-year-end-closing/spec.md)  
**Module:** Accounting & General Ledger (NourERP)  
**Authority:** This specification records the approved Accounting module business decisions, mandatory General Ledger architectural principle, repository-verified integration context, posting examples, reconciliation strategy, acceptance criteria, and genuine unresolved confirmation items for `ACC-001` in `D:\Projects\ClothingStoreERP` (NourERP). It does **not** authorize source-code changes, migrations, database commands, Seed execution, or implementation.

---

## 1. Objective

Establish the **Accounting & General Ledger Foundation** for NourERP so that the General Ledger (GL) serves as the single authoritative source of financial transactions and financial balances across the ERP.

Specifically, `ACC-001` defines:
1. A hierarchical, system-seeded **Chart of Accounts (COA)** with Admin customization and protection of essential system accounts.
2. **Monthly and Annual Accounting Periods** with period closing/reopening controls and full auditability.
3. **Immutable Journal Entries** (both automatic and manual) with `Draft → Posted` workflow for manual entries, reversal-only corrections, strict double-entry balance (`Total Debit = Total Credit`), and annual sequential numbering (`JE-2026-000001`).
4. **Opening Balances** starting from an explicit accounting cutover date, with customer, supplier, and inventory subledger reconciliation and no automatic historical backfill.
5. A centralized **Accounting Posting Engine** enforcing account mappings, source document traceability, idempotency, atomic posting, period validation, balance validation, reversals, and auditability.
6. Integration specifications for **Purchasing** (first operational integration), plus future-ready contracts for **Sales** and **Inventory**.
7. Eight foundational **Accounting Web UI** screens (full financial statements — Income Statement, Balance Sheet, Cash Flow — follow in a subsequent reporting feature after integration review).

---

## 2. Existing Solution Context (Verified Read-Only)

Verified by inspecting `D:\Projects\ClothingStoreERP` (no database access, no SQL executed, no tests run):

### 2.1 Technology & Architecture
- **Stack:** .NET 10, ASP.NET Core MVC, Entity Framework Core, SQL Server, ASP.NET Core Identity, Bootstrap 5, xUnit.
- **Architecture:** Modular Monolith with simplified Clean Architecture layers: `Domain`, `Application`, `Infrastructure`, `Web`, `Seed`, `UnitTests`, `IntegrationTests`.
- **Database Context:** Single `ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>` in `ClothingStoreERP.Infrastructure.Persistence` discovering configurations via `builder.ApplyConfigurationsFromAssembly(...)`.
- **Existing Migrations (8):**
  1. `20261128205347_IdentityFoundationInitial`
  2. `20261216150732_CatalogFoundation`
  3. `20261219223557_InventoryFoundation`
  4. `20261220212957_PurchasingFoundation`
  5. `20261220224458_PurchaseInvoiceInitialPayment`
  6. `20261220225701_PurchaseInvoiceInitialPaymentReferenceNumber`
  7. `20261221112641_BrandCategorySoftDelete`
  8. `20261221171412_SalesFoundation`
- **Current Accounting Implementation:** **None.** Zero accounting domain entities, application contracts, posting engine services, EF Core configurations, DbSets, migrations, controllers, views, or localization keys currently exist.

### 2.2 Existing Module Inventory & Gaps Relevant to Accounting

| Module | Current Implemented Capabilities (Verified) | Key Gaps / Integration Risks for Accounting |
|---|---|---|
| **Catalog (`CAT-001`)** | `Category`, `Brand` (soft delete via `IsDeleted`/`DeletedAtUtc`), `Product`, `ProductVariant` (`SellingPrice` `decimal(18,2)`, unique `NormalizedSku`, filtered unique `Barcode`, `IsActive`). | `ProductVariant` has **no** cost price, purchase price, or average cost field. |
| **Inventory (`INV-001`)** | Single active default `Warehouse`. `StockBalance` (`decimal(18,3)`, `RowVersion`, non-negative `CHECK`). Immutable `StockMovement` guarded by `ApplicationDbContext.GuardStockMovementImmutability()` with typed nullable FKs (`OpeningBalanceBatchId`, `StocktakeSessionId`, `PurchaseInvoiceId`, `PurchaseReturnId`, `SalesInvoiceId`, `SalesReturnId`) and filtered unique indexes. `OpeningBalanceBatch` and `StocktakeSession`/`StocktakeLine`. | Tracks **quantities only** — no unit cost, no FIFO/MWAC valuation layer, no monetary inventory balance. |
| **Purchasing (`PUR-001`)** | `Supplier` (unique `NormalizedName`, `IsActive`). `PurchaseInvoice` (`PINV-{yyyyMMdd}-{id[..8]}`, `Draft → Approved / Cancelled`, overall `DiscountType` `None/FixedAmount/Percentage`, `InitialPaidAmount`/`InitialPaymentMethod`/`InitialPaymentReferenceNumber` atomically converted into `SupplierPayment` on approval). `PurchaseInvoiceLine` (`AcceptedQuantity`, `RejectedQuantity`, `UnitPurchasePrice`, `LineTotal`). `SupplierPayment` (`PAY-...`, `Cash/BankTransfer/VodafoneCash`, `Active/Voided`). `PurchaseReturn` (`PRET-...`, `Draft → Approved / Cancelled`). `PurchaseReturnLine` (`ReturnQuantity`, `UnitPurchasePrice`, `ReturnAmount`). | **1)** No `SupplierRefund` entity exists yet (approved to add in Phase 4 per **ACC-OQ-06**). **2)** No reusable supplier credit balance ledger exists (`CreditDueInformational` is derived and informational only; `SupplierCreditEntry` approved to add in Phase 4 per **ACC-OQ-06**). **3)** Purchase Invoice approval currently commits stock and optional initial payment directly inside `PurchasingStore` without calling any posting engine. |
| **Sales (`SALES-001`)** | `Customer` (`CreditLimit`, `IsActive`, unique `NormalizedName`). `SalesInvoice` (`SINV-...`, `Cash/Credit`, `Draft → Approved / Cancelled`, line & invoice discounts, Walk-in full payment, optional `ExchangeForReturnId`). `SalesInvoiceLine` (net selling prices, no cost snapshot). `SalesPayment` (`SPAY-...`, split `SalesPaymentMethodLine` with `Cash/BankTransfer/VodafoneCash/CustomerCredit`, `Active/Voided`). `SalesReturn` (`SRET-...`, `RefundOnly/Exchange`, `CashRefundAmount`, `CustomerCreditAmount`, `BalanceReductionAmount`, optional `ExchangeSalesInvoiceId`). Immutable `CustomerCreditEntry` guarded by `ApplicationDbContext.GuardCustomerCreditEntryImmutability()`. | **1)** No inventory costing/COGS values exist on `SalesInvoiceLine` or `StockMovement`. **2)** No posting engine calls exist in `SalesStore`. |
| **Shared Conventions** | `MoneyValidation` (`decimal(18,2)`, `MidpointRounding.AwayFromZero`) in `Domain.Purchasing`; `QuantityValidation` (`decimal(18,3)`) in `Domain.Inventory`; `PagedResult<T>` in `Application.Inventory`; `ValueGeneratedNever()` GUID keys; `DeleteBehavior.Restrict`; `Latin1_General_100_BIN2` normalized shadow columns; `TimeProvider.System`; `sp_getapplock` (`Exclusive`, `Transaction`, `30000ms`). | Existing document numbering uses `{PREFIX}-{yyyyMMdd}-{id[..8]}`, whereas ACC-001 **requires** annual sequential numbering (`JE-2026-000001`), which requires a dedicated DB-backed concurrency-safe sequence/counter table. |
| **Identity, Auth & UI** | `ApplicationUser : IdentityUser`, single `"AdminOnly"` policy, global `AutoValidateAntiforgeryTokenAttribute`, `ActiveUserCookieEvents`. `ar-EG` (default, RTL) / `en-US` (LTR), `SharedResource.resx` / `SharedResource.ar-EG.resx` (1:1 key parity via `SharedResourceTests`). `SidebarNavigation.cs`. Centralized `/seed` page (`InitialSetupController`). | All Accounting routes require `"AdminOnly"`. New `Accounting_*` resource keys must maintain 1:1 parity across both `.resx` files. |

### 2.3 Existing Test Coverage (Verified Structure Only)
- `tests/ClothingStoreERP.UnitTests/`: `Authentication`, `Catalog`, `Inventory`, `Layout`, `Localization`, `Purchasing`, `Sales`.
- `tests/ClothingStoreERP.IntegrationTests/`: `Authentication`, `Catalog`, `Inventory`, `Layout`, `Localization`, `Purchasing`, `Sales`.
- **No Accounting tests exist yet.** (Per task constraints, no tests were executed during documentation.)

---

## 3. Scope and Exclusions

### 3.1 In Scope (ACC-001 Foundation)
1. **Chart of Accounts (COA)** management with system-provided hierarchy, protected essential accounts, uniqueness validation, and historical integrity protection.
2. **Accounting Periods** (monthly and annual) with open/close/reopen workflows, posting locks, and audit trails.
3. **Journal Entries** (automatic and manual), `Draft → Posted` manual lifecycle, immutable posted entries, reversal-only corrections, annual sequential numbering (`JE-YYYY-NNNNNN`), and duplicate-posting prevention.
4. **Opening Balances** from an explicit accounting cutover date, supporting GL + customer + supplier + inventory subledger reconciliation, with duplicate prevention and no historical backfill.
5. **Centralized Accounting Posting Engine & Account Mappings** in Application/Infrastructure layers (account mapping table, idempotency, atomicity, balanced entry validation, period validation, reversals, traceability, reconciliation queries).
6. **Purchasing Integration** (active in ACC-001 roadmap): Purchase Invoices, Supplier Payments, Payment Voids, Purchase Returns, Supplier Credit Settlement, and separate Supplier Refund transactions.
7. **Accounting Contracts & Design** for future **Sales Integration** and **Inventory Integration** (preserving all approved `SALES-001` and `INV-001` rules).
8. **Tax & Currency Foundation**: EGP only, 2 decimal places, consistent rounding, VAT-ready extensible schema without implementing VAT logic.
9. **Eight Foundation UI Screens**: Chart of Accounts, Journal Entries List, Manual Journal Entry Creation, Journal Entry Details, Account Ledger, Trial Balance, Accounting Periods, Opening Balances.

### 3.2 Explicitly Out of Scope (Deferred)
- Full financial statements (**Income Statement**, **Balance Sheet**, **Cash Flow Statement**, **Purchase Discount Report UI**) — **implemented, verified, and CLOSED in [financial-reports-spec.md](financial-reports-spec.md) (Phase 10)**.
- VAT/tax calculation, tax rates, tax returns, or tax reporting (schema readiness only).
- Multi-currency transactions, exchange rates, or FX revaluation (EGP only in V1).
- Automatic backfilling of historical operational transactions created before the accounting cutover date.
- **Deferred post-sale purchase discount allocation, multi-receipt discount pool-ratio allocation, and per-invoice lot tracking** (V1 allocates 100% of invoice discounts immediately to Inventory at Purchase Invoice approval).
- Budget management, cost centers, projects, or multi-branch accounting (single branch only).
- Implementing FIFO / Moving Weighted Average Cost inside `ACC-001` core (tracked as an explicit prerequisite before Sales COGS and Inventory valuation posting).
- Approval hierarchies beyond `AdminOnly`.

---

## 4. Mandatory Architectural Principle: General Ledger Authority

> **The General Ledger (GL) is the authoritative source of financial transactions and financial balances across NourERP.**

1. All financial operations must ultimately be reflected in the GL through the **centralized Accounting Posting Engine** (`IAccountingPostingEngine`).
2. Business modules (`Purchasing`, `Sales`, `Inventory`) must **not** independently construct, persist, number, or post `JournalEntry` / `JournalEntryLine` records.
3. The Posting Engine guarantees:
   - **Account mappings** (logical posting keys → active postable GL accounts).
   - **Source module and document references** (`SourceModule`, `SourceDocumentType`, `SourceDocumentId`, `SourceDocumentNumber`).
   - **Idempotency and duplicate prevention** (application check + SQL filtered unique index on `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` for non-reversal postings).
   - **Atomic posting** (runs inside the **same** SQL Server `IDbContextTransaction` as the operational module write).
   - **Balanced journal validation** (`Total Debit == Total Credit` and `Total Debit > 0`).
   - **Period validation** (posting date must fall within an **Open** monthly and annual accounting period on or after the cutover date).
   - **Reversal entries** (posted entries are immutable; corrections generate linked reversing journal entries).
   - **Auditability** (immutable posted rows, actor identity ID, UTC timestamp, optional reversal link and reason).
   - **Bidirectional traceability** (from source document → journal entry and from journal entry → source document).
   - **Subledger reconciliation** (GL control accounts reconciled against Purchasing, Sales, and Inventory subledgers).
4. **All-or-Nothing Rule:** Once a module's accounting integration is activated, its financial operation and its required GL posting **must succeed or fail together**. Operational modules remain responsible for their business data and workflows; the GL remains the authoritative financial ledger.

---

## 5. Approved Business Decisions

### 5.1 Chart of Accounts
- System-provided hierarchical Chart of Accounts (Assets, Liabilities, Equity, Revenue, Expenses).
- Hierarchical account codes with uniqueness validation (e.g., `1000`, `1100`, `1110`, `1111`).
- Only **leaf / postable** accounts (`IsPostable = true`) may receive journal lines; header/group accounts (`IsPostable = false`) are used for hierarchy and aggregation only.
- Admin may add, edit, and deactivate eligible accounts.
- **Essential system accounts are protected** (`IsSystemAccount = true`): cannot be deleted, deactivated, reclassified to a different `AccountType`, or have their core code/role altered.
- Changes that would invalidate historical postings are prevented (e.g., cannot change `AccountType`, `NormalBalance`, or toggle `IsPostable` from `true` to `false` once posted journal lines exist; cannot reparent in a way that creates cycles or breaks hierarchy).
- Accounts are never hard-deleted once referenced.

### 5.2 Accounting Periods
- Support **monthly** and **annual** accounting periods.
- Prevent posting into **closed** periods (both monthly status and parent annual status are checked).
- **Only Admin** can close or reopen periods.
- Audit every period closing and reopening (`ClosedAtUtc`, `ClosedByUserId`, `ReopenedAtUtc`, `ReopenedByUserId`, `ReopenReason`, plus an immutable `AccountingPeriodAuditLog` table recording every close/reopen event with actor, timestamp, and reason).
- **Annual closing must respect monthly period status:** an annual period cannot be closed while any of its 12 monthly periods remains `Open`. Reopening a monthly period inside a closed annual period is blocked until the annual period is reopened (or must explicitly fail with a clear error).

### 5.3 Journal Entries
- Support both **Automatic** (engine-posted from business modules) and **Manual** journal entries.
- Manual entries follow `Draft → Posted` (with `Draft → Cancelled` allowed to discard drafts). Automatic entries post directly as `Posted` within the operational transaction.
- **Posted entries are immutable** — no edit, no delete, no direct cancellation (enforced in Domain, Application, and `ApplicationDbContext` save guard, matching `StockMovement` and `CustomerCreditEntry` immutability conventions).
- Corrections **must use reversal entries** (new posted entry swapping Debit/Credit on every line, referencing `ReversalOfJournalEntryId`). A posted entry can be reversed **at most once**.
- Every posted journal entry must satisfy `Total Debit = Total Credit` (and `> 0`, at least 2 lines, each line either debit-only or credit-only, non-negative values, max 2 decimal places).
- **Annual sequential numbering:** `JE-{YYYY}-{000001}` (e.g., `JE-2026-000001`), where `YYYY` is the fiscal/calendar year of the entry's `EntryDate`. Numbering is assigned **on posting** (not Draft creation, so discarded drafts never leave gaps in posted sequence numbers). Concurrency-safe using a SQL Server `JournalNumberSequences` table locked via `sp_getapplock`.
- Prevent duplicate posting (both by state check and unique idempotency index).
- Preserve source document references (`SourceModule`, `SourceDocumentType`, `SourceDocumentId`, `SourceDocumentNumber`).

### 5.4 Opening Balances
- Support **opening balance journal entries** starting from an explicit **Accounting Cutover Date** (stored in `AccountingSettings`).
- Support:
  - GL account opening balances (Assets, Liabilities, Equity).
  - Customer opening balances (AR subledger reconciliation).
  - Supplier opening balances (AP subledger reconciliation).
  - Inventory opening balances (Inventory valuation reconciliation).
- **Do not automatically backfill** historical operational transactions prior to the cutover date.
- **Prevent duplicate opening balances:** enforce at most one posted GL opening balance entry per cutover / entity (and per-customer / per-supplier / inventory batch uniqueness rules).
- Opening balance journal entries must balance (`Total Debit = Total Credit`); any balancing plug posts explicitly to **Opening Balance Equity** (`3900` or equivalent system Equity account) rather than silently hiding differences.

### 5.5 Purchasing Integration
- Approved **Purchase Invoices** must generate journal entries.
- Approved **Supplier Payments** must generate journal entries.
- **Voided Supplier Payments** must generate reversing journal entries (never delete or mutate posted entries).
- Approved **Purchase Returns** must generate journal entries.
- **Do not assume that approving a return means money has been refunded.** Return approval reduces Accounts Payable (or creates a Supplier Credit receivable/balance when overpaid); cash/bank money only moves upon a separate **Supplier Refund** transaction.
- Support **supplier credit settlement** (applying supplier credit against future/open payable invoices) and separate **Supplier Refund** transactions (receiving cash/bank/VodafoneCash back from a supplier), backed by additive `SupplierCreditEntry` and `SupplierRefund` entities (**ACC-OQ-06**).
- **V1 Immediate Purchase Discount Allocation (Approved):**
  1. **Recognition JE** at Purchase Invoice approval: Dr `1130` Inventory (`Subtotal`), Cr `2110` Accounts Payable (`FinalTotal`), Cr `5110` Purchase Discounts Received (`DiscountAmount`).
  2. **Immediate Allocation JE** at Purchase Invoice approval (inside the **same atomic transaction**): allocate **100%** of `DiscountAmount` to `1130` Inventory (Dr `5110` / Cr `1130`), referencing the Recognition JE. **Deferred post-sale discount allocation and multi-receipt pool-ratio allocation are explicitly OUT OF SCOPE for V1.**
  3. **Purchase Return Discount Proration (Approved):** Prorate the original invoice-level discount across returned quantities so `PurchaseReturnLine.ReturnAmount` and the AP/Supplier Credit reduction reflect the **net discounted amount**, with linked reversal JEs preserving `5110 = 0.00` clearing balance and accurate GL-only historical discount reports (`Recognition - Reversal`).
  4. See Section 8.2 for full journal-entry examples, existing-stock MWAC math, original net invoice cost return policy (**ACC-OQ-09**, zero PPV), partial/multiple returns, and rounding/residual rules.
- Post **Purchase Invoice** and its **Initial Payment** (`InitialPaidAmount > 0`) as **two separate journal entries** within the **same atomic database transaction** (**ACC-OQ-03**).
- Voided payment reversals post on the **cancellation (void) date** in an **open** accounting period while retaining the original journal entry reference (**ACC-OQ-04**).
- Calendar fiscal year: **January 1 – December 31** (**ACC-OQ-05**).
- Inventory valuation method approved for future COGS / Sales Returns / Inventory Adjustments: **Moving Weighted Average Cost (MWAC)** (**ACC-OQ-02**). Must be implemented before Sales COGS integration.

### 5.6 Sales Integration (Future Phase — Contracts Prepared in ACC-001)
- Sales invoices must generate **revenue** and **COGS** postings (once inventory costing is approved).
- Customer payments must generate **collection** postings (supporting split payment methods: `Cash`, `BankTransfer`, `VodafoneCash`, `CustomerCredit`).
- Voided customer payments must generate **reversing** postings (and restore `CustomerCredit` liability if applicable).
- Sales returns must reverse the applicable **net discounted revenue** (`UD-04`) and **inventory cost**.
- Exchanges (`UD-05`, `EC-01`) must account for **both** the return and the replacement sale (and cash refund / customer credit difference as applicable; Walk-in exchanges are cash refund only).
- **Customer Credit** must have a dedicated **liability account** (e.g., `2120 Customer Credit Liability`).
- Prevent duplicate postings across invoices, payments, returns, and customer credit transactions.
- Preserve all approved `SALES-001` business rules (`UD-01`–`UD-08`, `EC-01`).

### 5.7 Inventory Integration (Future Phase — Contracts Prepared in ACC-001)
- Support accounting contracts for **stock adjustments** (surplus/shortage, including stocktake variances), **opening stock**, and **write-offs**.
- Maintain reconciliation between inventory valuation and the GL `Inventory` control account.
- Use the approved inventory costing rules (dependency: costing method must be approved before activating valuation postings).

### 5.8 Taxes and Currency
- **EGP only** in V1 (`Currency = "EGP"`).
- Monetary amounts use **2 decimal places** (`decimal(18,2)`).
- **Rounding rule:** `MidpointRounding.AwayFromZero` to 2 decimal places (reusing `MoneyValidation.Round2(...)`).
  - Line-level amounts are rounded first.
  - Totals are computed from rounded lines.
  - On proportional allocations (e.g., partial returns with discounts), the **final remaining unit/line absorbs the rounding remainder** so cumulative amounts equal the original total exactly.
  - Every posted journal entry enforces exact equality (`TotalDebit == TotalCredit`) with zero implicit rounding tolerance.
- **VAT Readiness (without implementing VAT in V1):** Keep `JournalEntryLine` extensible with nullable future metadata (`TaxCodeId?`, `TaxAmount` nullable/default `0`) or clean tax-line extension design, and reserve tax accounts in the default COA (e.g., `1150 Input VAT Receivable`, `2150 Output VAT Payable` — optionally inactive or unused in V1) so VAT can be enabled later without redesigning the GL schema.

---

## 6. Default System Chart of Accounts (Proposed Seed Structure)

All essential accounts marked `System` are protected (`IsSystemAccount = true`).

| Code | Account Name (en-US) | Account Name (ar-EG) | Type | Normal | Postable | System | Mapping Key / Purpose |
|---|---|---|---|---|---|---|---|
| `1000` | Assets | الأصول | Asset | Debit | No | Yes | Root group |
| `1100` | Current Assets | الأصول المتداولة | Asset | Debit | No | Yes | Group |
| `1110` | Cash on Hand | النقدية بالخزينة | Asset | Debit | Yes | Yes | `CASH_ON_HAND` |
| `1111` | Bank Account | الحساب البنكي | Asset | Debit | Yes | Yes | `BANK_TRANSFER` |
| `1112` | Vodafone Cash | فودافون كاش | Asset | Debit | Yes | Yes | `VODAFONE_CASH` |
| `1120` | Accounts Receivable | العملاء (ذمم مدينة) | Asset | Debit | Yes | Yes | `ACCOUNTS_RECEIVABLE` (Control) |
| `1130` | Merchandise Inventory | مخزون البضاعة | Asset | Debit | Yes | Yes | `INVENTORY` (Control) |
| `1140` | Supplier Credits / Advances | أرصدة ومقدمات الموردين | Asset | Debit | Yes | Yes | `SUPPLIER_CREDIT_RECEIVABLE` |
| `1150` | Input VAT Receivable *(Reserved)* | ضريبة قيمة مضافة مدخلات *(محجوز)* | Asset | Debit | Yes | No | Future VAT only (inactive/unused in V1) |
| `2000` | Liabilities | الالتزامات | Liability | Credit | No | Yes | Root group |
| `2100` | Current Liabilities | الالتزامات المتداولة | Liability | Credit | No | Yes | Group |
| `2110` | Accounts Payable | الموردون (ذمم دائنة) | Liability | Credit | Yes | Yes | `ACCOUNTS_PAYABLE` (Control) |
| `2120` | Customer Credit Liability | رصيد ائتمان العملاء | Liability | Credit | Yes | Yes | `CUSTOMER_CREDIT_LIABILITY` |
| `2150` | Output VAT Payable *(Reserved)* | ضريبة قيمة مضافة مخرجات *(محجوز)* | Liability | Credit | Yes | No | Future VAT only (inactive/unused in V1) |
| `3000` | Equity | حقوق الملكية | Equity | Credit | No | Yes | Root group |
| `3100` | Owner's Capital | رأس المال | Equity | Credit | Yes | Yes | `OWNERS_CAPITAL` |
| `3200` | Retained Earnings | الأرباح المحتجزة | Equity | Credit | Yes | Yes | `RETAINED_EARNINGS` |
| `3900` | Opening Balance Equity | أرصدة افتتاحية لحقوق الملكية | Equity | Credit | Yes | Yes | `OPENING_BALANCE_EQUITY` |
| `4000` | Revenue | الإيرادات | Revenue | Credit | No | Yes | Root group |
| `4100` | Sales Revenue | إيرادات المبيعات | Revenue | Credit | Yes | Yes | `SALES_REVENUE` |
| `4110` | Sales Returns & Allowances | مردودات ومسموحات المبيعات | Revenue | Debit *(contra)* | Yes | Yes | `SALES_RETURNS` |
| `4120` | Sales Discounts | خصومات المبيعات | Revenue | Debit *(contra)* | Yes | Yes | `SALES_DISCOUNTS` |
| `5000` | Expenses | المصروفات | Expense | Debit | No | Yes | Root group |
| `5100` | Cost of Goods Sold (COGS) | تكلفة البضاعة المباعة | Expense | Debit | Yes | Yes | `COGS` |
| `5110` | Purchase Discounts Received | خصم مكتسب مشتريات | Expense | Credit *(contra)* | Yes | Yes | `PURCHASE_DISCOUNTS` (**ACC-OQ-01** clearing/recognition account; `0.00` balance after immediate allocation) |
| `5200` | Inventory Adjustments & Write-Offs | تسويات وهوالك المخزون | Expense | Debit | Yes | Yes | `INVENTORY_ADJUSTMENT` |
| `5210` | Inventory Shrinkage / Shortage | عجز المخزون | Expense | Debit | Yes | Yes | `INVENTORY_SHORTAGE` |
| `5220` | Inventory Surplus / Gain | زيادة المخزون | Expense | Credit *(contra)* | Yes | Yes | `INVENTORY_SURPLUS` |
| `5300` | Operating Expenses | المصروفات التشغيلية | Expense | Debit | No | No | Group (Admin adds sub-accounts e.g. Rent, Utilities, Salaries) |

> **Note:** Payment method accounts (`1110`, `1111`, `1112`) allow clean reconciliation per tender type (`Cash`, `BankTransfer`, `VodafoneCash`). Admin may add additional sub-accounts (e.g., multiple bank accounts) under `1110`/`1111`/`5300`.

---

## 7. Account Mapping Strategy

Rather than hardcoding account codes inside business modules or posting handlers, the Posting Engine resolves accounts through an `AccountMappings` database table:

| Column | Purpose |
|---|---|
| `Id` (`Guid`) | PK |
| `MappingKey` (`string`, unique) | Stable logical key (e.g., `ACCOUNTS_PAYABLE`, `INVENTORY`, `CASH_ON_HAND`, `CUSTOMER_CREDIT_LIABILITY`) |
| `AccountId` (`Guid`, FK) | Points to an **active, postable** `Account` matching the expected `AccountType` |
| `Description` (`string`) | Human-readable explanation |
| `IsRequired` (`bool`) | If `true`, posting fails fast with `AccountMappingMissing` if unconfigured or inactive |
| `UpdatedAtUtc`, `UpdatedByUserId` | Audit metadata |

- **Payment Method Resolution:** Helper maps `PaymentMethod` / `SalesPaymentMethod` to mapping key:
  - `Cash` → `CASH_ON_HAND`
  - `BankTransfer` → `BANK_TRANSFER`
  - `VodafoneCash` → `VODAFONE_CASH`
  - `CustomerCredit` *(Sales only)* → `CUSTOMER_CREDIT_LIABILITY`
- **Validation:** Engine verifies the mapped account exists, `IsActive == true`, and `IsPostable == true` inside the posting transaction.

---

## 8. Accounting Posting Examples

### 8.1 Opening Balances (Cutover Date)
Example: Starting with 50,000.00 EGP cash, 120,000.00 EGP inventory, 15,000.00 EGP customer receivables, and 25,000.00 EGP supplier payables:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1110` Cash on Hand | 50,000.00 | |
| `1130` Merchandise Inventory | 120,000.00 | |
| `1120` Accounts Receivable | 15,000.00 | |
| `2110` Accounts Payable | | 25,000.00 |
| `3900` Opening Balance Equity | | 160,000.00 |
| **Total** | **185,000.00** | **185,000.00** |

### 8.2 Purchasing — Approved Purchase Invoice, Immediate Discount Allocation & Purchase Returns

Example Invoice: **10 units**, Gross Subtotal = `1,000.00` EGP (`100.00`/unit gross), Overall Invoice Discount = `100.00` EGP (`10%`), Final Total = `900.00` EGP (`90.00`/unit net).

#### Stage 1 — Discount Recognition JE (Posted at Purchase Invoice Approval)
`PostingKey = "InvoiceApproval"`, `DiscountPostingRole = Recognition`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1130` Merchandise Inventory | 1,000.00 | |
| `2110` Accounts Payable | | 900.00 |
| `5110` Purchase Discounts Received | | 100.00 |
| **Total** | **1,000.00** | **1,000.00** |

#### Stage 2 — Immediate 100% Discount Allocation JE (Same Atomic Approval Transaction)
`PostingKey = "DiscountAllocation"`, `DiscountPostingRole = Allocation`, `ReferenceJournalEntryId = RecognitionJE.Id`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `5110` Purchase Discounts Received | 100.00 | |
| `1130` Merchandise Inventory | | 100.00 |
| **Total** | **100.00** | **100.00** |

*Result at approval:*
- Net `1130` Merchandise Inventory added: **`900.00` EGP** (`10 × 90.00`/unit net).
- `2110` Accounts Payable credited: **`900.00` EGP**.
- `5110` Purchase Discounts Received ending balance: **`0.00` EGP** (clearing account).
- **Historical Purchase Discounts Recognized (GL report):** **`100.00` EGP** (queried strictly from `Recognition` lines — never from the `5110` ending balance or `Allocation` entries).
- *(Rejected quantities are excluded from payable and inventory per `PUR-001` OQ-03. If `InitialPaidAmount > 0`, a **separate** Supplier Payment JE posts in the **same atomic transaction** per **ACC-OQ-03**.)*

#### Stage 3 — Purchase Return with Prorated Discount Reversal (**Approved Decision 1**)
When returning **2 units** from the discounted invoice above:
- Gross return value = `2 × 100.00 = 200.00` EGP
- Prorated discount reversal = `Round2(200.00 / 1,000.00 × 100.00) = 20.00` EGP
- **Net `PurchaseReturnLine.ReturnAmount`** = `200.00 - 20.00 = 180.00` EGP *(reduces `2110` AP and/or creates `1140` Supplier Credit if already paid — never assumes cash refund)*

**Two Linked Immutable JEs (Same Atomic Return Approval Transaction):**

1. **JE A — Return Settlement & Discount Recognition Reversal**  
   `PostingKey = "ReturnApproval"`, `DiscountPostingRole = Reversal`, `ReferenceJournalEntryId = RecognitionJE.Id`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `2110` Accounts Payable *(and/or `1140` Supplier Credits)* | 180.00 | |
| `5110` Purchase Discounts Received | 20.00 | |
| `1130` Merchandise Inventory | | 200.00 |
| **Total** | **200.00** | **200.00** |

2. **JE B — Return Discount Allocation Reversal**  
   `PostingKey = "ReturnDiscountAllocationReversal"`, `DiscountPostingRole = Allocation`, `ReferenceJournalEntryId = AllocationJE.Id`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1130` Merchandise Inventory | 20.00 | |
| `5110` Purchase Discounts Received | | 20.00 |
| **Total** | **20.00** | **20.00** |

*Net Result after returning 2 units:*
- `2110` AP reduced by **`180.00` EGP** (exact net return value).
- `1130` Merchandise Inventory reduced by `200.00 - 20.00` = **`180.00` EGP**.
- `5110` Purchase Discounts Received balance remains **`0.00` EGP** (`+20.00 - 20.00`).
- **Historical Purchase Discounts Recognized (GL report = `Recognition - Reversal`):** `100.00 - 20.00` = **`80.00` EGP** *(JE B `Allocation` is NOT counted)*.

- **Purchase Return Cost Basis — Original Net Invoice Cost (`ACC-OQ-09` Approved):**
  - Returning goods to a supplier **always** values the returned quantity at its **original purchase invoice net discounted acquisition cost** (`OriginalInvoiceLine.UnitPurchasePrice` after prorating the original invoice-level discount + final-return residual rule) — **never** at current pooled MWAC.
  - **Zero Purchase Price Variance (PPV):** No variance is posted to a PPV account; the remaining MWAC pool recalculates from the remaining quantity and value after subtracting the original net return cost.
  - **Worked Example (Mixed-Cost Inventory Pool):**
    - Existing stock: `10` units × `80.00` = `800.00` EGP.
    - New receipt (discounted): `10` units × `100.00` gross = `1,000.00` EGP, Invoice Discount = `100.00` EGP → net **`90.00`/unit** = **`900.00` EGP**.
    - Before return: `20` units, Inventory value = **`1,700.00` EGP**, MWAC = **`85.00`/unit**.
    - Return `2` units from the new receipt:
      - Gross return = `2 × 100.00` = `200.00` EGP; prorated discount reversal = `20.00` EGP.
      - Net return valuation (**original net cost**) = `2 × 90.00` = **`180.00` EGP** *(NOT `2 × 85.00 = 170.00`)*.
      - Inventory GL (`1130`) reduction = **`180.00` EGP** *(JE A Cr `200.00` + JE B Dr `20.00`)*.
      - Supplier AP (`2110`) reduction (or `1140` Supplier Credit if overpaid) = **`180.00` EGP**.
      - Remaining quantity = **`18` units**; remaining Inventory value = `1,700.00 - 180.00` = **`1,520.00` EGP**.
      - Recalculated **MWAC** = `1,520.00 / 18` ≈ **`84.44`/unit** *(subledger stores exact remaining value `1,520.00` so `GL 1130 == subledger` with `0.00` drift)*.
      - **Purchase Price Variance = `0.00` EGP**.
      - `5110` Purchase Discounts Received balance = **`0.00` EGP**; GL Historical Purchase Discount Report (`Recognition - Reversal`) = `100.00 - 20.00` = **`80.00` EGP**.
- **Identifying Original Net Cost Without Full Lot Tracking:**
  - Every `PurchaseReturnLine` **already persists a mandatory FK `PurchaseInvoiceLineId`** linking directly to the exact original approved `PurchaseInvoiceLine` (`AcceptedQuantity`, `UnitPurchasePrice`, `LineTotal`) and parent `PurchaseInvoice` (`Subtotal`, `DiscountAmount`, `FinalTotal`). **No per-invoice lot tracking is required.**
  - **Minimum additive persisted fields on `PurchaseReturnLine` (Phase 4):** `GrossReturnAmount` (`decimal(18,2)`), `ProratedDiscountAmount` (`decimal(18,2)`), and `ReturnAmount` (`decimal(18,2)` = net discounted return amount, `GrossReturnAmount - ProratedDiscountAmount`). Persisting `ProratedDiscountAmount` makes `SUM(PreviouslyReversedDiscounts)` deterministic across partial/multiple returns.
  - **Blocking Conditions (No Silent Fallback to Current MWAC):** Return approval MUST fail cleanly (rolling back atomically) rather than falling back to current MWAC if:
    1. `PurchaseInvoiceLineId` is missing or does not reference an `Approved` `PurchaseInvoice` (`OriginalCostUnavailable`).
    2. `OriginalInvoice.Subtotal <= 0` while `OriginalInvoice.DiscountAmount > 0` (`InvalidDiscountBasis`).
    3. Previously approved returns plus the current return would exceed eligible unreturned line quantity (`ReturnExceedsReturnableQuantity`) or the original invoice's `FinalTotal` / `DiscountAmount`.
    4. Available physical stock is insufficient (`ReturnQuantity > AvailableStockQuantity` → `InsufficientStock`).
    5. Subtracting the original net return cost from the variant's current MWAC pool value would yield a **negative remaining inventory value** (`RemainingValue < 0` → `InventoryValueWouldBecomeNegative`), or exhausting the last physical units (`RemainingQty == 0`) leaves a non-zero residual value (blocked for explicit review — never silently written off or posted to PPV).

#### V1 Technical Rules (MWAC, Partial/Multiple Returns, Rounding & Scope Exclusions)

1. **Deferred Allocation Out of Scope (Approved Decision 2):** V1 **always** allocates 100% of invoice discounts immediately to `1130` Inventory at Purchase Invoice approval. Deferred post-sale allocation, multi-receipt pool-ratio allocation, and per-invoice lot tracking are **explicitly excluded** from V1.
2. **MWAC Update with Existing Stock:** On Purchase Receipt, the net receipt cost (`FinalTotal` = `900.00`) MUST be blended with **existing** on-hand stock balance & value — never assuming zero prior stock. On Purchase Return, the original net return cost (`180.00`) is subtracted from the pool value and MWAC recalculates from `RemainingValue / RemainingQty` (see worked example above). Subsequent sales consume the updated net MWAC naturally.
3. **Partial & Multiple Returns with Rounding/Residual Absorption:**
   - All monetary calculations use `MidpointRounding.AwayFromZero` to 2 decimal places (`MoneyValidation.Round2`).
   - For each return line: `GrossReturnAmount = Round2(ReturnQty × OriginalUnitPurchasePrice)`.
   - Invoice-level discount proration per line: `ProratedDiscountAmount = Round2(OriginalInvoiceDiscount × GrossReturnAmount / OriginalInvoiceSubtotal)`.
   - Net return amount: `ReturnAmount = GrossReturnAmount - ProratedDiscountAmount`.
   - **Final-return residual rule:** When a return brings total returned quantity across the invoice up to the **total accepted quantity** (final remaining return), `ProratedDiscountAmount` absorbs the exact remaining unreversed discount (`OriginalInvoiceDiscount - Sum(PreviouslyReversedDiscounts)`) so cumulative `ReturnAmount` equals `OriginalInvoiceFinalTotal` and cumulative reversed discount equals `OriginalInvoiceDiscount` with **`0.00` residual**.
   - When multiple lines return simultaneously and leave `0` remaining returnable quantity, the **last line** absorbs any `0.01` rounding penny residual.
4. **Sales Returns:** Restore inventory at the **net MWAC unit cost captured on the original sale's COGS posting** (`Dr 1130 / Cr 5100`). Does **not** touch `5110`.
5. **Inventory Adjustments & Write-Offs:** Post at the current **net MWAC unit cost** (`5200/5210/5220` vs. `1130`). Does **not** touch `5110`.
6. **Atomic Posting, Concurrency & Idempotency:** All JEs for an invoice approval (Recognition + Allocation + optional Initial Payment) and all JEs for a return approval (JE A + JE B) execute inside a **single SQL Server transaction** under the lock hierarchy (`Document → Inventory Balance → Accounting Sequence`). Duplicate postings/reversals are blocked by the filtered unique index `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)`.

### 8.3 Purchasing — Approved Supplier Payment (or Initial Payment on Invoice)
Example: Pay `4,000.00` EGP by Bank Transfer against approved invoice:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `2110` Accounts Payable | 4,000.00 | |
| `1111` Bank Account | | 4,000.00 |
| **Total** | **4,000.00** | **4,000.00** |

*(Voiding this payment generates a **reversal JE** posted on the **cancellation date** in an **open** accounting period, retaining `ReversalOfJournalEntryId` pointing to the original JE per **ACC-OQ-04**: Dr `1111` Bank Account `4,000.00` / Cr `2110` Accounts Payable `4,000.00`.)*

### 8.4 Purchasing — Approved Purchase Return Settlement Split (No Cash Refund Assumed)
*(The `2,000.00` example below represents the **original net discounted return amount** after prorating any invoice-level discount per **ACC-OQ-07** & **ACC-OQ-09**; when the original invoice carried a discount, **JE A** & **JE B** from §8.2 Stage 3 preserve `5110 = 0.00` and accurate GL discount reporting.)*

- **Case A: Unpaid or Partially Paid Invoice (return reduces Accounts Payable)**  
  Example: Invoice `9,500.00`, Paid `4,000.00`, Remaining Payable `5,500.00`. Return approved for `2,000.00`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `2110` Accounts Payable | 2,000.00 | |
| `1130` Merchandise Inventory | | 2,000.00 |
| **Total** | **2,000.00** | **2,000.00** |

- **Case B: Return Exceeds Remaining Payable (creates Supplier Credit — NO Cash received yet)**  
  Example: Invoice `9,500.00`, Paid `9,500.00` (remaining `0.00`). Return approved for `2,000.00`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1140` Supplier Credits / Advances | 2,000.00 | |
| `1130` Merchandise Inventory | | 2,000.00 |
| **Total** | **2,000.00** | **2,000.00** |

- **Case C: Partial Payable Reduction + Excess Supplier Credit**  
  Example: Remaining Payable `1,200.00`, Return approved for `2,000.00`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `2110` Accounts Payable | 1,200.00 | |
| `1140` Supplier Credits / Advances | 800.00 | |
| `1130` Merchandise Inventory | | 2,000.00 |
| **Total** | **2,000.00** | **2,000.00** |

### 8.5 Purchasing — Supplier Refund (Separate Transaction)
Example: Supplier refunds `2,000.00` EGP via Vodafone Cash against Supplier Credit:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1112` Vodafone Cash | 2,000.00 | |
| `1140` Supplier Credits / Advances | | 2,000.00 |
| **Total** | **2,000.00** | **2,000.00** |

### 8.6 Purchasing — Supplier Credit Settlement (Applied to Open Invoice)
Example: Apply `800.00` EGP of Supplier Credit to settle a new approved Purchase Invoice:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `2110` Accounts Payable | 800.00 | |
| `1140` Supplier Credits / Advances | | 800.00 |
| **Total** | **800.00** | **800.00** |

### 8.7 Sales (Phase 8 — Approved Design) — Sales Invoice (Revenue + COGS)
Example: Gross selling subtotal `1,000.00`, Total Discount `100.00` (`LineDiscountTotal + InvoiceDiscountAmount` posted together to `4120` per **UQ-02**), Final Total `900.00`, Approved Cost of Goods Sold `550.00`:

| Entry | `PostingKey` | Account | Debit (EGP) | Credit (EGP) |
|---|---|---|---:|---:|
| Revenue | `InvoiceRevenue` | `1120` Accounts Receivable | 900.00 | |
| Revenue | `InvoiceRevenue` | `4120` Sales Discounts | 100.00 | |
| Revenue | `InvoiceRevenue` | `4100` Sales Revenue | | 1,000.00 |
| COGS | `InvoiceCogs` | `5100` Cost of Goods Sold | 550.00 | |
| COGS | `InvoiceCogs` | `1130` Merchandise Inventory | | 550.00 |

- **Walk-in Cash Sale:** Dr `1120` Accounts Receivable (`FinalTotal`) in `InvoiceRevenue`, then immediately Dr tender account (`1110`/`1111`/`1112`) / Cr `1120` Accounts Receivable in the separate `SalesPayment` (`PaymentPost`) JE inside the same atomic transaction, keeping AR net `0.00` and preserving uniform collection traceability.
- **Zero-Amount Rules (Approved):**
  - Omit any line whose amount is `0.00` (e.g., omit `4120` when `DiscountAmount == 0.00`; omit `1120` when `FinalTotal == 0.00`).
  - Skip any journal entry whose total debit/credit equals `0.00` (e.g., skip `InvoiceCogs` if total saved `CogsAmount == 0.00`; skip `InvoiceRevenue` if `Subtotal == 0.00`).
  - **100%-Discounted Invoice (`FinalTotal == 0.00`, `DiscountAmount == Subtotal > 0.00`):** `InvoiceRevenue` posts Dr `4120` / Cr `4100` (omitting `1120`), and `InvoiceCogs` **must still be generated** (Dr `5100` / Cr `1130`) whenever total saved `CogsAmount > 0.00`.
- **Single Discount Account (UQ-02):** Both `LineDiscountTotal` and `InvoiceDiscountAmount` are posted combined via `SalesInvoice.DiscountAmount` to `4120` (`SALES_DISCOUNTS`). No separate line/invoice discount accounts are required.

### 8.8 Sales (Phase 8 — Approved Design) — Customer Payment (Split Methods) & Void Reversal
Example: Customer pays `900.00` EGP using `400.00` Cash + `300.00` Bank Transfer + `200.00` Customer Credit (`PostingKey = "PaymentPost"`):

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1110` Cash on Hand | 400.00 | |
| `1111` Bank Account | 300.00 | |
| `2120` Customer Credit Liability | 200.00 | |
| `1120` Accounts Receivable | | 900.00 |
| **Total** | **900.00** | **900.00** |

- **Void Customer Payment (ACC-OQ-04, UQ-04):** Voiding posts a linked reversal JE via `ReverseAsync` dated on the **cancellation date** (`DateOnly.FromDateTime(timestampUtc.UtcDateTime)`) in an **open** accounting period, restoring `2120` Customer Credit Liability when `CustomerCredit` was used. When `IsSalesIntegrationActive == true`, if the original payment's posted JE is missing (e.g., pre-integration historical payment), voiding **must fail closed** with `OriginalJournalEntryNotFound` and roll back — never silently skipping the accounting reversal.

### 8.9 Sales (Phase 8 — Approved Design) — Complete Sales Return & Exchange Accounting

Preserves all approved `SALES-001` business rules (`UD-04` net discounted valuation, `UD-05` bidirectional exchange links, `UD-06` `CustomerCreditEntry`, `EC-01` Walk-in cash-only refund capped at amount actually paid — **no Customer Credit ever allowed for Walk-in customers**).

Operational settlement invariant (corrected per **C-01**):
- **`RefundOnly` returns (`ExchangeValueApplied = 0.00`):** `BalanceReductionAmount + CashRefundAmount + CustomerCreditAmount == TotalReturnAmount`.
- **`Exchange` returns (`ExchangeValueApplied = Min(TotalReturnAmount, ReplacementInvoice.FinalTotal)`):** `BalanceReductionAmount + CashRefundAmount + CustomerCreditAmount + ExchangeValueApplied == TotalReturnAmount`.

#### JE 1 — Revenue Reversal & Settlement (`PostingKey = "SalesReturnRevenue"`)
Posted atomically with `SalesReturn` approval (and `CustomerCreditEntry` creation when `CustomerCreditAmount > 0`). Zero-amount lines are omitted; skip JE only if `TotalReturnAmount == 0.00`.

| Account | Debit (EGP) | Credit (EGP) | Condition |
|---|---:|---:|---|
| `4110` Sales Returns & Allowances | `TotalReturnAmount` | | Always (if `> 0`) |
| `1120` Accounts Receivable | | `BalanceReductionAmount + ExchangeValueApplied` | `> 0`: unpaid AR reduction on original invoice and/or **Exchange offset (`C-01`)** applied to the linked replacement invoice (separate or combined AR line; no fake payment or `CustomerCreditEntry` created) |
| `1110` Cash on Hand *(V1 fixed per **UQ-01**)* | | `CashRefundAmount` | Cash refund paid (`> 0`; capped at refundable net paid amount). Always credits `1110` (`CASH_ON_HAND`) in V1 |
| `2120` Customer Credit Liability | | `CustomerCreditAmount` | **Registered customers only (`CustomerId != null`)** (`> 0`); **strictly prohibited for Walk-in (`EC-01`)** |

- **Example A — Registered Customer (Combined `RefundOnly` Settlement):** Net return `600.00` EGP on partially paid invoice (`200.00` reduces unpaid AR, `250.00` cash refund, `150.00` Customer Credit):
  - Dr `4110` `600.00` / Cr `1120` `200.00` / Cr `1110` `250.00` / Cr `2120` `150.00`.
- **Example B — Walk-in Customer (`RefundOnly` per `EC-01`):** Net return `300.00` EGP (fully paid in cash):
  - Dr `4110` `300.00` / Cr `1110` `300.00`. `CustomerCreditAmount` MUST be `0.00`; zero `CustomerCreditEntry` rows created.
- **Example C — Exchange Cheaper Replacement (`C-01`, Walk-in or Registered):** Original paid sale returned for `600.00`, replacement invoice `400.00` (`ExchangeValueApplied = 400.00`), excess `200.00` refunded in cash (or Customer Credit for registered customer only):
  - Return JE 1 (`SalesReturnRevenue`): Dr `4110` `600.00` / Cr `1120` `400.00` *(exchange offset)* / Cr `1110` `200.00` *(cash refund — or `2120` for registered customer)*.
  - Replacement Invoice JE (`InvoiceRevenue`): Dr `1120` `400.00` / Cr `4100` `400.00`.
  - Net AR (`1120`) effect: `-400.00 + 400.00 = 0.00` (zero fake payment or `CustomerCreditEntry` created for the offset).
- **Example D — Exchange More Expensive Replacement (`C-01`):** Return `600.00`, replacement invoice `800.00` (`ExchangeValueApplied = 600.00`, `DifferenceDue = 200.00` paid in cash):
  - Return JE 1 (`SalesReturnRevenue`): Dr `4110` `600.00` / Cr `1120` `600.00` *(exchange offset)*.
  - Replacement Invoice JE (`InvoiceRevenue`): Dr `1120` `800.00` / Cr `4100` `800.00`.
  - Difference Payment JE (`PaymentPost`): Dr `1110` `200.00` / Cr `1120` `200.00`.
  - Net AR (`1120`) effect: `-600.00 + 800.00 - 200.00 = 0.00` (or `+200.00` if unpaid credit balance for registered customer).

#### JE 2 — Inventory Restoration & COGS Reversal (`PostingKey = "SalesReturnCogsReversal"`)
Posted atomically in Phase 8 using the **original sale's saved `ReversedCogsAmount`** (derived from `SalesInvoiceLine.CogsAmount` via `SalesInvoiceLineId`; final return of line absorbs penny residual so cumulative reversed COGS equals original `CogsAmount`; **blocks cleanly with `OriginalCostUnavailable`** if missing — **no current MWAC substitution**). Skip JE only if total `ReversedCogsAmount == 0.00`:

| Account | Debit (EGP) | Credit (EGP) |
|---|---:|---:|
| `1130` Merchandise Inventory | `ReversedCogsAmount` | |
| `5100` Cost of Goods Sold | | `ReversedCogsAmount` |

- **Exchanges (`UD-05`, `EC-01`, `C-01`):** Execute **both** the return JEs (`SalesReturnRevenue` + `SalesReturnCogsReversal`) and the linked replacement `SalesInvoice` JEs (`InvoiceRevenue` + `InvoiceCogs` + optional `PaymentPost` for difference collection) inside the **same atomic SQL Server transaction**.
- **Atomicity & Idempotency:** Operational updates (`SalesReturn`, replacement `SalesInvoice`, `StockMovement`, `CustomerCreditEntry`) and GL JEs succeed or roll back together; duplicate postings are blocked by `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` unique index. All Sales `PostingKey` values stay `<= 41` characters (`InvoiceRevenue`, `InvoiceCogs`, `PaymentPost`, `SalesReturnRevenue`, `SalesReturnCogsReversal`).

### 8.10 Complete V1 Inventory Movement Cost-Valuation Policy & Accounting Matrix

Every `StockMovementType` and `StockMovementSource` verified in `ClothingStoreERP.Domain.Inventory.InventoryEnums` is covered below. **No movement that changes `QuantityOnHand` may bypass updating `RemainingValue` (`decimal(18,2)`) or posting its required GL entry once Inventory accounting integration is active.**

| `StockMovementType` | `StockMovementSource` | Direction | Classification | Cost Basis & MWAC Rule | GL Posting (Atomic with Movement) | Current Codebase Gap (Verified) |
|---|---|---|---|---|---|---|
| `OpeningBalance` (1) | `OpeningBalance` (1) | Increase | **V1 Active** (`INV-001`) | **Primary user input: `TotalValue` (`decimal(18,2)`, `>= 0`)** per **ACC-OQ-10**; system calculates implied unit cost internally (`TotalValue / Quantity`) to eliminate rounding drift against GL `1130`. Reject if missing when integration active. Initializes `RemainingValue = TotalValue` and `MWAC = RemainingValue / QuantityOnHand`. Existing rule preserved: **at most one `OpeningBalance` per SKU per warehouse**. | Dr `1130` Inventory / Cr `3900` Opening Balance Equity | `OpeningBalanceBatch` currently stores quantities only (no cost/value fields). |
| `ManualAdjustment` (2) | `ManualAdjustment` (2) | **Increase** | **V1 Active** (`INV-001`) | **Primary user input: `TotalValue` (`decimal(18,2)`, `>= 0`)** per **ACC-OQ-10** (**no silent fallback** to current MWAC or `0.00`); system calculates implied unit cost internally. If missing when integration active, reject with `CostBasisRequired`. Blends into pool: `NewQty = Qty + AddQty`, `NewValue = RemainingValue + TotalValue`, `NewMWAC = NewValue / NewQty`. Mandatory `Reason` preserved. | Dr `1130` Inventory / Cr `5220` Inventory Surplus / Gain | Currently captures `Quantity`, `Reason`, `Notes` only (no cost input). |
| `ManualAdjustment` (2) | `ManualAdjustment` (2) | **Decrease** *(incl. damaged/expired write-offs)* | **V1 Active** (`INV-001`) | **Current pooled MWAC:** `ValueOut = Round2(QtyOut × CurrentMWAC)`. **Zero-qty residual rule:** if `NewQty == 0`, set `ValueOut = CurrentRemainingValue` so `RemainingValue` clears to exactly **`0.00`**. Block if `QtyOut > QuantityOnHand` (`InsufficientStock`) or `CurrentRemainingValue <= 0` with `QuantityOnHand > 0` (`InvalidInventoryCostState`). Mandatory `Reason` preserved. Optional **`AdjustmentCategory`** (`Shortage` default → `5210`, `WriteOff` → `5200`) per **ACC-OQ-10**; **no separate Write-Off workflow**. | Dr `5210` Inventory Shortage *(default)* or `5200` Inventory Adjustments & Write-Offs (`WriteOff`) / Cr `1130` Inventory | Currently captures `Quantity`, `Reason`, `Notes` only (no cost snapshot or category). |
| `ManualAdjustment` (2) | `Stocktake` (3) | **Increase** *(Surplus variance)* | **V1 Active** (`INV-001`) | **(a) Existing pool (`SystemQty > 0` & `RemainingValue > 0`):** use **current pooled MWAC** (`ValueIn = Round2(VarianceQty × CurrentMWAC)`), leaving unit cost stable without altering historical purchase costs. **(b) Zero-stock discovery (`SystemQty == 0` / undefined MWAC):** require **`TotalValue` (`decimal(18,2)`, `>= 0`)** primary input from Admin per **ACC-OQ-10** (implied unit cost calculated internally); reject with `CostBasisRequired` if missing — never silently insert at `0.00` or arbitrary cost. | Dr `1130` Inventory / Cr `5220` Inventory Surplus / Gain | `StocktakeLine` stores quantities only (no cost/value snapshot). |
| `ManualAdjustment` (2) | `Stocktake` (3) | **Decrease** *(Shortage variance)* | **V1 Active** (`INV-001`) | **Current pooled MWAC:** `ValueOut = Round2(|VarianceQty| × CurrentMWAC)`. **Zero-qty residual rule:** if `PhysicalQty == 0`, set `ValueOut = CurrentRemainingValue` so `RemainingValue == 0.00`. Never alters historical purchase costs. | Dr `5210` Inventory Shortage / Cr `1130` Inventory | `StocktakeLine` stores quantities only (no cost/value snapshot). |
| `PurchaseReceipt` (3) | `PurchaseInvoice` (4) | Increase | **V1 Active** (`PUR-001`) | **Net discounted acquisition cost** (`FinalTotal` after Stage 1 Gross Recognition + Stage 2 Immediate 100% Allocation per `ACC-OQ-01` & `ACC-OQ-08`). Blended with **existing** `QuantityOnHand` & `RemainingValue` (`NewMWAC = NewValue / NewQty`). Multi-line invoice discount proration across received lines uses `Round2(DiscountAmount × LineTotal / Subtotal)` with the **last line absorbing any `0.01` residual** so `Sum(LineNetCost) == FinalTotal` exactly. | Stage 1: Dr `1130` `Subtotal` / Cr `2110` `FinalTotal` / Cr `5110` `Discount`; Stage 2: Dr `5110` / Cr `1130` `Discount` | `PurchaseInvoiceLine` has `UnitPurchasePrice` (gross); no MWAC ledger yet. |
| `PurchaseReturn` (4) | `PurchaseReturn` (5) | Decrease | **V1 Active** (`PUR-001`) | **Original net discounted invoice cost** via mandatory `PurchaseInvoiceLineId` (`ACC-OQ-09` — **never** current pooled MWAC, **zero PPV**). Subtracts `ReturnAmount` from `RemainingValue`; recalculates `MWAC = RemainingValue / RemainingQty`. Blocks if missing original cost, insufficient stock, excess returnable qty, `RemainingValue < 0`, or `RemainingQty == 0 && RemainingValue != 0`. | **JE A** (`Reversal`): Dr `2110`/`1140` net + Dr `5110` disc / Cr `1130` gross; **JE B** (`Allocation`): Dr `1130` / Cr `5110` disc | `PurchaseReturnLine` needs additive `GrossReturnAmount` & `ProratedDiscountAmount` (Phase 4). |
| `SalesIssue` (5) | `SalesInvoice` (6) | Decrease | **V1 Active** (`SALES-001`) | **Current pooled MWAC:** `CogsAmount = Round2(QtySold × CurrentMWAC)`. **Zero-qty residual rule:** if `NewQty == 0`, set `CogsAmount = CurrentRemainingValue` so `RemainingValue == 0.00`. Must snapshot `CogsAmount` (and unit cost reference) on the `SalesInvoiceLine` / movement cost record for exact reversal on Sales Returns. | Revenue JE + COGS JE: Dr `5100` COGS / Cr `1130` Inventory | `SalesInvoiceLine` has selling prices only (no cost snapshot yet). |
| `SalesReturn` (6) | `SalesReturn` (7) | Increase | **V1 Active** (`SALES-001`) | **Original sale's captured COGS cost** (resolved via `SalesInvoiceLineId`; final return of line absorbs residual so cumulative reversed COGS equals original `CogsAmount`). Blends restored qty & value back into MWAC pool. **Blocks cleanly (`OriginalCostUnavailable`)** if original sale has no captured cost (e.g., pre-costing historical sale) — **no silent fallback to current MWAC**. | Revenue reversal JE + Cost reversal JE: Dr `1130` Inventory / Cr `5100` COGS | `SalesReturnLine` has selling refund only (no cost snapshot yet). |
| *Warehouse Transfer* | *None* | — | **Out of Scope / Deferred** | Single warehouse only in V1 (`INV-001`). Future transfer moves qty & value at current MWAC with net `0.00` GL `1130` effect. | None | Not in V1. |
| *Goods Receipt (GRN)* | *None* | — | **Out of Scope / Deferred** | Deferred from `PUR-001`. | None | Not in V1. |

#### Cost-Valuation Invariants (Enforced Across Every Inventory Movement)
1. **Precision:** `QuantityOnHand` = `decimal(18,3)` (`QuantityValidation`); `RemainingValue` = `decimal(18,2)` (`MoneyValidation`); `MWAC = RemainingValue / QuantityOnHand` when `QuantityOnHand > 0` (computed at full decimal precision internally, never rounding `MWAC` prematurely before multiplying).
2. **Non-Negativity:** `QuantityOnHand >= 0` AND `RemainingValue >= 0` always (SQL `CHECK` constraints + domain guards).
3. **Zero-Quantity Invariant:** Whenever `QuantityOnHand == 0`, `RemainingValue` MUST equal exactly **`0.00`**.
4. **Deterministic Rounding & Residual Absorption:** Monetary amounts round with `MidpointRounding.AwayFromZero` to 2 decimals. On **decreases** at current MWAC (manual decrease, stocktake shortage, sales issue), the movement that takes `QuantityOnHand` to `0` absorbs the entire `RemainingValue`. On **multi-line invoice discount allocations** and **final purchase/sales returns**, the final line/return absorbs any `0.01` residual.
5. **No Silent Fallback:** Whenever a required cost basis is missing (Opening Balance, Manual Increase, zero-stock Stocktake Surplus, Purchase Return without valid source line, Sales Return without captured sale cost), the operation **must fail cleanly and roll back atomically** — never invent `0.00`, arbitrary cost, or silently fall back to current MWAC.
6. **Pre-Cutover Opening Stock:** `INV-001` Opening Balance batches posted **before** the Accounting Cutover Date carry quantities only; cutover values are established once via **Accounting Opening Balances** (§5.4) without backfilling historical movements.
7. **Atomicity, Idempotency & Reconciliation:** Quantity update + `RemainingValue` update + immutable `StockMovement` (with cost/value record) + GL posting commit or roll back inside a **single SQL Server transaction** under the lock hierarchy (`Document → Inventory Balance → Accounting Sequence`). Duplicate postings are prevented by unique idempotency keys (`SourceModule`, `SourceDocumentType`, `SourceDocumentId`, `PostingKey`). GL `1130 Merchandise Inventory` MUST equal `SUM(RemainingValue)` across all active `StockBalances` (`0.00` variance).

**Sample GL Entries for Inventory Adjustments & Opening Stock:**
- **Opening Stock (`120,000.00`):** Dr `1130` Inventory `120,000.00` / Cr `3900` Opening Balance Equity `120,000.00`
- **Stock Surplus / Positive Adjustment (`250.00`):** Dr `1130` Inventory `250.00` / Cr `5220` Inventory Surplus / Gain `250.00`
- **Stock Shortage / Negative Adjustment (`150.00`):** Dr `5210` Inventory Shortage `150.00` / Cr `1130` Inventory `150.00`
- **Inventory Write-Off / Damage (`400.00`):** Dr `5200` Inventory Adjustments & Write-Offs `400.00` / Cr `1130` Inventory `400.00`

### 8.11 Phase 9 — Inventory Accounting Integration Rules (`DEC-09-01`, `DEC-09-02`, `DEC-09-03` — Approved Design; Not Yet Implemented)

All Phase 9 postings route exclusively through `IAccountingPostingEngine` using logical `AccountMappings` (`INVENTORY`, `OPENING_BALANCE_EQUITY`, `INVENTORY_ADJUSTMENT`, `INVENTORY_SHORTAGE`, `INVENTORY_SURPLUS`) — zero hardcoded account codes — gated by `AccountingSettings.IsInventoryIntegrationActive` (which remains `false` until separately authorized). Entry dates derive from `DateOnly.FromDateTime(operationTimestampUtc.UtcDateTime)` (`TimeProvider`). Per `INV-001` §R1, `OpeningBalanceBatch`, `StockMovement`, and posted `StocktakeSession` are immutable with no reversal/void workflow; corrections use compensating `ManualAdjustment` movements.

- **Posting Identities (`SourceModule = "Inventory"`, all keys `<= 18` chars):**
  - `OpeningBalanceBatch` (`SourceDocumentId = batch.Id`, `SourceDocumentNumber = batch.BatchNumber`, `PostingKey = "OpeningBalancePost"`): contract retained in `InventoryPostingBuilder.BuildOpeningBalanceBatchRequest` (`Dr 1130 / Cr 3900`), **not** invoked on the pre-cutover operational-only path and **cannot** authorize post-cutover opening-balance posting (see **DEC-09-01** Option 1 below).
  - `ManualAdjustment` (`SourceDocumentId = movement.Id`, `SourceDocumentNumber = null`, `PostingKey = "ManualAdjustment"`): Increase (`Dr 1130 / Cr 5220`), Decrease `Shortage` default (`Dr 5210 / Cr 1130`), Decrease `WriteOff` (`Dr 5200 / Cr 1130`).
  - `StocktakeSession` (`SourceDocumentId = session.Id`, `SourceDocumentNumber = session.ReferenceNumber`): up to **two** distinct immutable JEs in the same atomic transaction — `PostingKey = "StocktakeSurplus"` (`Dr 1130 / Cr 5220` when `Sum(SurplusTotalCost) > 0`) and `PostingKey = "StocktakeShortage"` (`Dr 5210 / Cr 1130` when `Sum(ShortageTotalCost) > 0`). Zero-variance lines produce no movement and no GL entry; `CancelStocktakeAsync` affects Draft sessions only (zero GL impact). Any posting group whose total equals `0.00` is skipped; zero-value JEs are never created.

#### DEC-09-01 — Opening Balance Ownership & Double-Posting Prevention
- **Single Economic Ownership:** `AccountingStore.PostOpeningBalancesAsync` owns GL posting of accounting cutover opening balances (including `OpeningBalanceSubledgerType.Inventory`). `InventoryStore.ExecuteOpeningBalanceBatchAsync` remains responsible for creating operational inventory opening balances (`StockBalance` + `StockMovement`). The two workflows MUST NOT independently post the same economic opening inventory value to GL. Different `SourceDocumentId` values (`batch.Id` vs. `Guid.NewGuid()` in `AccountingStore`) and different `PostingKey` values (`"OpeningBalancePost"` vs. `"OpeningBalance:{yyyyMMdd}"`) do **not** make two opening balances economically distinct; `UX_JournalEntries_SourceIdempotency` alone cannot prevent this duplicate.
- **Scenario Ownership Matrix (Approved Option A + Option 1):**
  1. **Pre-cutover (`entryDate < CutoverDate`, or while `IsInventoryIntegrationActive == false`):** `InventoryStore` creates and commits operational inventory records (`OpeningBalanceBatch`, `StockBalance`, `StockMovement`) **without** calling `InventoryPostingBuilder` or `IAccountingPostingEngine.PostAsync` (zero GL entry). Absence of a GL journal entry on this path is intentional and complete. `AccountingStore.PostOpeningBalancesAsync` solely posts the cutover `Dr 1130 / Cr 3900` JE. Historical batches are never backfilled.
  2. **At cutover (`entryDate == CutoverDate`):** Cutover inventory GL value belongs exclusively to `AccountingStore.PostOpeningBalancesAsync` (`/Accounting/OpeningBalances`). `InventoryStore` rejects the batch before any operational write with `Conflict("OpeningBalanceOwnedByAccounting")`.
  3. **Post-cutover (`entryDate > CutoverDate`, Option 1 — Unconditional Rejection):** When `IsInventoryIntegrationActive == true`, `InventoryStore` **always** rejects `OpeningBalanceBatch` before any operational write with `Conflict("OpeningBalanceNotAllowedAfterCutover")`, even when no Accounting `Inventory` `OpeningBalanceRecord` or `JournalEntry` exists. All post-cutover stock additions MUST use `ManualAdjustment` Increase or `PurchaseInvoice`.
- **Verified Model Limitation (To Finalize in Task 9.0 Before Coding `9.1b`):**
  1. `OpeningBalanceRecord` (`SubledgerType = Inventory`) requires a non-null `ReferenceEntityId`, but enforces no FK or canonical meaning (`WarehouseId` vs. `OpeningBalanceBatchId` vs. `ProductVariantId`).
  2. `OpeningBalanceBatch` stores no GL link (`OpeningBalanceJournalEntryId`) and no explicit mode/intent distinguishing *cutover operational load (GL already posted by Accounting)* from *new post-cutover opening stock (requires GL posting)*.
  3. Neither store currently queries the other's posted opening balance entries before posting `Dr 1130 / Cr 3900`.
- **Approved Resolution — Option A + Option 1 (Zero-Migration Guard + Unconditional Post-Cutover Rejection; Task `9.0` Complete):**
  - Standardize `OpeningBalanceRecord.ReferenceEntityId` for `OpeningBalanceSubledgerType.Inventory` to mean **`WarehouseId`**.
  - `AccountingStore.PostOpeningBalancesAsync` exclusively owns GL posting for accounting cutover opening balances; `InventoryStore.ExecuteOpeningBalanceBatchAsync` owns operational inventory balance creation (allowed pre-cutover with zero GL posting).
  - When `IsInventoryIntegrationActive == true`, `InventoryStore` permits `entryDate < CutoverDate` (operational only, no GL), rejects `entryDate == CutoverDate` (`OpeningBalanceOwnedByAccounting`), and **always** rejects `entryDate > CutoverDate` (`OpeningBalanceNotAllowedAfterCutover`) before any operational write.
  - `AccountingStore.PostOpeningBalancesAsync` enforces symmetric checks: valid `WarehouseId` references for `Inventory` lines, failing closed (`OpeningBalanceOwnershipAmbiguous`) on any ambiguous/legacy record whose meaning cannot be safely established, rejecting cross-cutover duplicates for the same warehouse, rejecting any posted `Inventory / OpeningBalanceBatch` JE (`InventoryOpeningBalanceAlreadyPostedInGl`), and rejecting duplicate Accounting `OpeningBalance` JEs touching `INVENTORY`.
  - **Never** silently skip a required posting or assume an ambiguous/legacy record is safe.
  - Post-cutover stock additions MUST use `ManualAdjustment` Increase or `PurchaseInvoice`, not another opening balance workflow.
  - **No schema migration** is authorized for this design.

#### DEC-09-02 — Reject Zero-Cost Positive-Quantity Inventory (Option B)
- When `AccountingSettings.IsInventoryIntegrationActive == true`:
  - `OpeningBalanceBatch` lines with `Quantity > 0` MUST have `TotalValue > 0`.
  - `ManualAdjustment` with `Direction == Increase` MUST have `TotalValue > 0`.
  - `StocktakeLine` surplus (`VarianceQuantity > 0`) where `SystemQuantitySnapshot == 0` (i.e., `balance.QuantityOnHand == 0` at posting) MUST have `TotalValue > 0`.
  - Zero-value journal entries MUST NOT be created.
- **Always** (regardless of integration flag): negative `TotalValue` (`< 0`), scale `> 2`, and values `> MoneyValidation.MaxValue` are rejected.
- **Flag-off compatibility:** While `IsInventoryIntegrationActive == false`, existing `TotalValue == 0.00` behavior is preserved unchanged unless existing rules already prohibit it.
- **Zero-quantity cases:** Zero-variance `StocktakeLine` entries (including `PhysicalQuantity == 0` with `SystemQuantitySnapshot == 0` and null/`0.00` `TotalValue`) are retained without error and create no movement or GL entry.

#### DEC-09-03 — Stocktake Session-Level Application Lock
- **Verified Gap:** `StocktakeSession` has **no `RowVersion` column** (`StocktakeSessionConfiguration.cs`), and `CancelStocktakeAsync` currently does not open an explicit `IDbContextTransaction`.
- **Mandatory Lock Order (Global Deadlock-Free Hierarchy):**
  1. **Stocktake Session Lock:** `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` (`Exclusive`, `Transaction`, timeout `30000ms`) — acquired **before** loading/checking `session.Status`.
  2. **Inventory Balance Locks:** `ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`, deduplicated and sorted ascending by `Guid`.
  3. **Accounting Sequence Lock:** `ClothingStoreERP:Accounting:Sequence:{fiscalYear}`, acquired **last** inside `AccountingPostingEngine`.
- Applies to `ExecuteStocktakePostingAsync`, `CancelStocktakeAsync` (wrapped in explicit transaction), `SaveStocktakeCountsAsync`, and `RefreshStocktakeSnapshotsAsync`. `Draft` status is re-verified **after** lock acquisition; failures map via `InventoryStore.MapAppLockResult` (`LockTimeout`, `Cancelled`, `ConcurrencyConflict`, `LockFailed`) with rollback and `ChangeTracker.Clear()`.

---

## 9. Financial Reporting Principle & GL/Subledger Reconciliation Strategy

> **Mandatory Reporting Principle:** **Posted GL journal entries** are the sole authoritative financial data source for **all** financial reports — including **Purchase Discount Reports**, **Inventory Financial Valuation**, **COGS**, **Revenue & Expenses**, **Supplier & Customer Balances**, **Trial Balance**, **Income Statement**, **Balance Sheet**, and **Cash Flow**. Operational invoices and subledgers provide traceability and drill-down details only and must **not** be queried as alternative financial sources.
> - **Purchase Discount Reports** specifically sum posted GL **`DiscountRecognition`** lines (minus any posted **`DiscountReversal`** lines on returns) and **never** use the ending balance of `5110` or count `DiscountAllocation` entries as additional discounts.

Reconciliation compares **GL Control Account Balances** against **Operational Subledger Balances** as of a given `AsOfDate`:

| GL Control Account | Operational Subledger Source | Expected Variance |
|---|---|---|
| `1120` Accounts Receivable | Sum of approved `SalesInvoices` minus active `SalesPayments` minus approved `SalesReturns.BalanceReductionAmount` minus bidirectionally verified **`ExchangeOffsetApplied`** (**C-02**; full-history reconciliation per **UQ-03**) | `0.00` EGP |
| `2120` Customer Credit Liability | Sum of `CustomerCreditEntry` balances (`Credits - Debits`) across all registered customers | `0.00` EGP |
| `2110` Accounts Payable | Sum of Supplier unpaid `RemainingBalance` across approved `PurchaseInvoices` minus active `SupplierPayments` minus payable reductions from approved `PurchaseReturns` and credit settlements (post-cutover) | `0.00` EGP |
| `1140` Supplier Credits / Advances | Sum of Supplier credit ledger balances (`Issued - Settled - Refunded`) | `0.00` EGP |
| `1130` Merchandise Inventory | `SUM(StockBalance.RemainingValue)` across all active `StockBalances` (net MWAC valuation; Phase 7 prerequisite) | `0.00` EGP |

- Reconciliation views/queries are **read-only diagnostics** (never auto-adjust the GL).
- Any variance is flagged with the exact `GL Balance`, `Subledger Balance`, `Variance = GL - Subledger`, and drill-down link to identify unposted or manually adjusted entries.
- Manual journal entries posted directly to control accounts should display a warning indicator in the UI (or optionally be restricted/flagged by a setting) because direct manual postings break subledger agreement unless they are opening balance or intentional correction entries.

### 9.1 Known Reconciliation & Historical Data Limitations *(Must Review Before Enabling Operational Sales Integration)*

- **M-02 — Historical Reconciliation Drift for Voided Payments:** Under **ACC-OQ-04**, voiding a payment posts its reversal JE on the cancellation date (which may fall in a later period than `PaymentDate`). The full-history subledger query filters payments by current `Status == Active && PaymentDate <= asOfDate`. Therefore, current-date reconciliation (`asOfDate >= voidDate`) is exact (`0.00` variance), while a historical `asOfDate` between `PaymentDate` and `VoidDate` can display a temporary variance until void-effective-date filtering is redesigned (applies symmetrically to AP `2110` and AR `1120`).
- **M-03 — Pre-Integration Historical Data Safety:** Existing full-history reconciliation (**UQ-03**) does not filter out pre-cutover operational documents, and `CustomerCreditEntry` filters by `OccurredAtUtc < asOfEndExclusiveUtc` rather than a `DateOnly` business date. Additionally, once `IsSalesIntegrationActive == true`, attempting to void a pre-integration payment whose original posted JE does not exist will **strictly fail closed** with `OriginalJournalEntryNotFound` (**UQ-04**). Both **M-02** and **M-03** must be explicitly reviewed before activating `IsSalesIntegrationActive` in an operational environment; comprehensive cutover-based reconciliation redesign across AR, AP, and Inventory is deferred to a separate future task.

---

## 10. Integration & Atomicity Strategy

- **Single `ApplicationDbContext` & Single Transaction:** The operational store (`PurchasingStore`, and later `SalesStore`/`InventoryStore`) begins an explicit `IDbContextTransaction`, performs its business writes, and invokes `IAccountingPostingEngine.PostAsync(...)` **within the same ambient EF Core DbContext transaction**.
- **All-or-Nothing Commit:** If period validation fails, account mapping is missing, the journal is unbalanced, sequence lock times out, or duplicate idempotency key triggers, the **entire transaction rolls back** — neither the business document approval nor the journal entry is persisted.
- **Lock Ordering (Deadlock Prevention):** Consistent across all modules:
  1. Workflow-specific lock (`Customer` / `Supplier` / `Invoice` for Purchasing/Sales, or `Stocktake Session Lock` `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` for Inventory Stocktake operations).
  2. Inventory balance locks in ascending `ProductVariantId` order (`ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}`).
  3. Accounting period / JE sequence lock (`ClothingStoreERP:Accounting:Sequence:{fiscalYear}`).
- **Idempotency Dual Defense:**
  1. Application check inside the transaction for an existing posted entry matching `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)`.
  2. SQL Server filtered unique index `UX_JournalEntries_SourceIdempotency` on `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` where `[SourceDocumentId] IS NOT NULL AND [IsReversal] = 0`.
- **Feature Activation Flag:** An `AccountingSettings.IsPurchasingIntegrationActive` (and future `IsSalesIntegrationActive`, `IsInventoryIntegrationActive`) flag controls when an operational module's mandatory posting activates; once active, bypass is forbidden.

---

## 11. Foundation UI Screens, Authorization & Localization

All screens require `[Authorize(Policy = "AdminOnly")]`, global anti-forgery tokens, and full `ar-EG` (default, RTL) / `en-US` (LTR) localization via `SharedResource.resx` and `SharedResource.ar-EG.resx` with 1:1 key parity:

1. **Chart of Accounts** (`Accounting/Accounts`) — Hierarchical tree/table view, add/edit/deactivate eligible accounts, lock indicators on system accounts.
2. **Journal Entries List** (`Accounting/JournalEntries`) — Paginated list (default page size `25`), filter by date range, status (`Draft`, `Posted`, `Cancelled`), source module, entry number, source document number.
3. **Manual Journal Entry Creation** (`Accounting/CreateJournalEntry` / `EditJournalEntry`) — Multi-line Debit/Credit editor, live totals and balance difference check, Save Draft, Post, Cancel Draft.
4. **Journal Entry Details** (`Accounting/JournalEntryDetails`) — Header, lines, status, source document deep link, reversal link, **Reverse Entry** action (with mandatory reason and reversal date).
5. **Account Ledger** (`Accounting/AccountLedger`) — Select account + date range, opening balance brought forward, chronological debit/credit postings, running balance, link to JE details.
6. **Trial Balance** (`Accounting/TrialBalance`) — Date range / as-of date, account code/name/type, opening debit/credit, period debit/credit, closing debit/credit, grand total balance check.
7. **Accounting Periods** (`Accounting/Periods`) — Annual and monthly periods view, Open/Close/Reopen actions (Admin only, mandatory reopen reason), audit log history.
8. **Opening Balances** (`Accounting/OpeningBalances`) — Cutover date display/setup, GL + Customer + Supplier + Inventory opening balance entry and reconciliation summary.

**Sidebar Navigation (`SidebarNavigation.cs`):** Add Admin-only `"Accounting_Title"` group linking to the Foundation screens.

---

## 12. Resolved Decisions Log

All ten business, costing, and valuation decisions (`ACC-OQ-01`–`ACC-OQ-10`) are **Approved**. There are **zero remaining unresolved blockers** across `ACC-001`:

| ID | Topic | Final Approved Decision | Status |
|---|---|---|---|
| **ACC-OQ-01** | Purchase Discount Treatment & V1 Immediate Allocation | **Two-Stage Gross Recognition + Immediate 100% Allocation at Approval**: (1) Recognition JE: Dr `1130` (`Subtotal`), Cr `2110` (`FinalTotal`), Cr `5110` (`DiscountAmount`); (2) Immediate Allocation JE: Dr `5110`, Cr `1130` (`DiscountAmount`). Deferred post-sale allocation and multi-receipt pool-ratio allocation are **out of scope for V1**. Historical discount reports read GL `Recognition - Reversal` lines only. | **Approved** |
| **ACC-OQ-02** | Inventory Costing / Valuation Method | **Moving Weighted Average Cost (MWAC)** blended with **existing on-hand stock quantities & values** using **net discounted acquisition cost**. Must be implemented before Sales COGS (Phase 8) and Inventory Adjustment/Write-off postings (Phase 9). | **Approved** |
| **ACC-OQ-03** | Initial Payment on Purchase Invoice Approval | **Two separate journal entries** (Purchase Invoice JE + Supplier Payment JE) posted within the **same atomic database transaction**. | **Approved** |
| **ACC-OQ-04** | Voided Payment Reversal Date | Post reversing JE on the **cancellation (void) date** in an **open** accounting period, retaining `ReversalOfJournalEntryId` pointing to the original JE. | **Approved** |
| **ACC-OQ-05** | Fiscal Year Start Month | Calendar year: **January 1 – December 31**. | **Approved** |
| **ACC-OQ-06** | `PUR-001` Supplier Credit & Refund Entities | Add immutable `SupplierCreditEntry` ledger and separate `SupplierRefund` document in Phase 4. | **Approved** |
| **ACC-OQ-07** | Purchase Return Discount Proration | Prorate original invoice-level discount across returned quantities (`PurchaseReturnLine.ReturnAmount` and AP reduction are **net** discounted). Post two linked immutable JEs (**JE A** `ReturnApproval` / `DiscountPostingRole = Reversal`, **JE B** `ReturnDiscountAllocationReversal` / `DiscountPostingRole = Allocation`). Final return absorbs any penny residual. | **Approved** |
| **ACC-OQ-08** | Deferred Multi-Receipt Allocation | **Excluded from V1.** Always allocate 100% immediately at Purchase Invoice approval. No lot tracking or deferred allocation infrastructure in V1. | **Approved** |
| **ACC-OQ-09** | Purchase Return Cost Basis Under Mixed MWAC Pools | **Original Net Invoice Cost** (never current pooled MWAC; **zero Purchase Price Variance**). Subtract original net return cost from `1130` and remaining pool value, then recalculate MWAC from `RemainingValue / RemainingQty`. Block approval (no silent MWAC fallback) if original cost cannot be determined or remaining inventory value would turn negative / leave non-zero value at zero qty. | **Approved** |
| **ACC-OQ-10** | Cost Basis & Input UX for Non-Purchase Inventory Movements | **Complete V1 Policy (§8.10):** **`TotalValue` (`decimal(18,2)`)** is the **primary user input** for `OpeningBalance`, `ManualAdjustment` Increase, and zero-stock `Stocktake` Surplus (implied unit cost calculated internally to prevent rounding drift). `Stocktake` Surplus with `SystemQty > 0`, `ManualAdjustment` Decrease, `Stocktake` Shortage, & `SalesIssue` use current pooled MWAC with zero-qty residual clearing. `SalesReturn` uses original sale's captured `CogsAmount`. Optional **`AdjustmentCategory`** on `ManualAdjustment` Decrease distinguishes `Shortage` (`5210`, default) from `WriteOff` (`5200`) — **no separate Write-Off workflow**. No silent fallback to `0.00` or arbitrary cost. | **Approved** |

### 12.1 Phase 8 Approved Decisions (Sales Accounting Integration)

| ID | Topic | Final Approved Decision | Status |
|---|---|---|---|
| **C-01** | Exchange Accounting Offset | For `Exchange` returns, `SalesReturnRevenue` MUST credit `1120` (`ACCOUNTS_RECEIVABLE`) for `BalanceReductionAmount + ExchangeValueApplied`, offsetting the replacement invoice's receivable without creating a fake customer payment or `CustomerCreditEntry`. All exchange-related postings remain atomic in one transaction. | **Approved** |
| **C-02** | AR Reconciliation Exchange Offset | Fix `AccountingStore.GetSubledgerReconciliationAsync` for `1120` (`ACCOUNTS_RECEIVABLE`) to subtract bidirectionally verified `ExchangeOffsetApplied`, matching `SalesStore` customer debt calculations. | **Approved** |
| **UQ-01** | Sales Return Refund Tender Account | In V1, `SalesReturn.CashRefundAmount` always credits `1110` (`CASH_ON_HAND`). No additional refund payment methods, schema changes, or UI changes required. | **Approved** |
| **UQ-02** | Sales Discounts GL Account | Post both `LineDiscountTotal` and `InvoiceDiscountAmount` combined via `SalesInvoice.DiscountAmount` to `4120` (`SALES_DISCOUNTS`). No separate discount accounts required. | **Approved** |
| **UQ-03** | Historical Reconciliation Scope | Preserve full-history reconciliation behavior in Phase 8 while fixing Exchange Offset (`C-02`). Comprehensive cutover-based reconciliation redesign across AR, AP, and Inventory is deferred to a separate future task. | **Approved** |
| **UQ-04** | Pre-Integration Payment Voids | When `IsSalesIntegrationActive == true`, maintain strict blocking (`OriginalJournalEntryNotFound`) if a voided payment's original posted JE is missing; never silently skip accounting reversal. | **Approved** |

### 12.2 Phase 9 Approved Decisions (Inventory Accounting Integration)

| ID | Topic | Final Approved Decision | Status |
|---|---|---|---|
| **DEC-09-01** | Opening Balance Double-Posting Prevention (**Option A Approved**) | **Zero-migration opening balance guard (`Task 9.0` Approved):** Standardize `OpeningBalanceRecord.ReferenceEntityId` for `Inventory` to `WarehouseId`. `AccountingStore.PostOpeningBalancesAsync` exclusively owns GL posting of cutover opening balances; `InventoryStore.ExecuteOpeningBalanceBatchAsync` owns operational opening stock. Symmetric cross-workflow checks fail closed on any overlap, ambiguous ownership, or legacy record whose meaning cannot be safely established. Never silently skip. Post-cutover additions use `ManualAdjustment` Increase or `PurchaseInvoice`. No schema migration authorized. | **Approved (Option A)** |
| **DEC-09-02** | Zero-Cost Positive-Quantity Inventory (Option B) | When `IsInventoryIntegrationActive == true`, require `TotalValue > 0` for Opening Balance (`Qty > 0`), Manual Adjustment Increase, and zero-stock Stocktake Surplus (`SystemQuantitySnapshot == 0`). Reject negative `TotalValue` always; never create zero-value JEs; preserve flag-off behavior and zero-quantity/zero-variance Stocktake lines. | **Approved** |
| **DEC-09-03** | Stocktake Session-Level Application Lock | Acquire transaction-scoped `sp_getapplock` resource `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` **first** (before loading `Status` and before sorted `Inventory:Balance` locks and `Accounting:Sequence:{fiscalYear}` lock) across Stocktake posting, cancellation (explicit tx), count saving, and snapshot refresh. | **Approved** |

---

## 13. Acceptance Criteria

1. System-seeded hierarchical Chart of Accounts exists covering Assets, Liabilities, Equity, Revenue, and Expenses; essential system accounts are protected from deletion, deactivation, type change, or breaking edits.
2. Admin can add, edit, and deactivate eligible accounts; duplicate codes and hierarchy cycles are rejected; changes that invalidate historical postings are blocked.
3. Monthly and annual accounting periods are enforced; posting to any closed period (or before cutover date) is rejected; annual close fails if any monthly period is still open; only Admin can close/reopen periods; every close/reopen is audited.
4. Manual journal entries follow `Draft → Posted` (or `Draft → Cancelled`); automatic entries post directly as `Posted`.
5. Posted journal entries are completely immutable across Domain, Application, and `ApplicationDbContext`; corrections occur only via linked reversal entries (`Reverse` allowed once per posted entry).
6. Every posted journal entry satisfies `Total Debit = Total Credit > 0`, EGP only, max 2 decimal places (`MidpointRounding.AwayFromZero`).
7. Posted journal entries receive concurrency-safe annual sequential numbers (`JE-YYYY-NNNNNN`) with no duplicates and no gaps from cancelled drafts.
8. Duplicate automatic posting for the same source document and posting key is prevented at both application and SQL Server unique index levels.
9. Purchasing operations (once integration is activated) post atomically with operational state changes inside one SQL Server transaction — any failure rolls back both; Purchase Invoice uses **Gross Recognition + Immediate 100% Allocation** (`ACC-OQ-01`, `ACC-OQ-08`), Initial Payment posts as a **separate JE** in the same transaction (`ACC-OQ-03`), and Voided Payment reversals post on the **cancellation date** in an open period (`ACC-OQ-04`).
10. Purchase Returns value returned units at the **original net discounted invoice cost** via existing `PurchaseInvoiceLineId` (`ACC-OQ-07`, `ACC-OQ-09` — never current pooled MWAC, **zero PPV**), reducing AP/Supplier Credit and Inventory by the same net amount, recalculating remaining MWAC from `RemainingValue / RemainingQty`, posting linked immutable **JE A** (`ReturnApproval`, `Reversal`) and **JE B** (`ReturnDiscountAllocationReversal`, `Allocation`) keeping `5110 = 0.00` and GL discount reports accurate (`Recognition - Reversal`), blocking return approval cleanly if original cost is unavailable, stock is insufficient, returnable quantity is exceeded, or remaining inventory value would become negative / leave non-zero value at zero qty. No cash refund is assumed; Supplier Refund and Supplier Credit Settlement are separate auditable transactions.
11. Opening balances start from an explicit cutover date, prevent duplicates, reconcile with customer/supplier/inventory subledgers, and do not backfill historical transactions.
12. All 8 Accounting UI screens enforce `[Authorize(Policy = "AdminOnly")]` and have 1:1 `en-US` / `ar-EG` localization parity.
13. Existing `Catalog`, `Inventory`, `Purchasing`, `Sales`, and `Identity` behaviors and invariants remain preserved.
14. Once Phase 7/9 Inventory costing & integration are active, every V1 `StockMovementType` (`OpeningBalance`, `ManualAdjustment` Increase/Decrease, `Stocktake` Surplus/Shortage, `PurchaseReceipt`, `PurchaseReturn`, `SalesIssue`, `SalesReturn`) maintains `QuantityOnHand >= 0` (`decimal(18,3)`), `RemainingValue >= 0` (`decimal(18,2)`), and `RemainingValue == 0.00` whenever `QuantityOnHand == 0`; blocks cleanly when any required cost basis is unavailable; and keeps GL `1130 Merchandise Inventory` reconciled to `SUM(StockBalance.RemainingValue)` with `0.00` variance.
15. *(Phase 8 — Sales Integration)* When `IsSalesIntegrationActive == true`, all approved Sales operations (`CompletePosSaleAsync`, `ApproveInvoiceDraftAsync`, `RecordPaymentAsync`, `VoidPaymentAsync`, `CreateAndApproveReturnAsync` incl. Exchanges) post atomically via `IAccountingPostingEngine` with zero schema migrations: `DiscountAmount` posts combined to `4120` (**UQ-02**); `CashRefundAmount` credits `1110` (**UQ-01**); zero-amount lines are omitted and zero-total JEs are skipped; a 100%-discounted invoice still posts `InvoiceCogs` when `COGS > 0.00`; `SalesReturnCogsReversal` uses saved `ReversedCogsAmount` (no MWAC substitution); Exchange `SalesReturnRevenue` credits `1120` for `BalanceReductionAmount + ExchangeValueApplied` (**C-01**); missing original payment JEs strictly block voids with `OriginalJournalEntryNotFound` (**UQ-04**); `Draft` invoices have zero GL impact; duplicate postings are blocked; closed periods/missing mappings roll back atomically; and AR (`1120`) reconciliation subtracts verified `ExchangeOffsetApplied` (**C-02**) for `0.00` variance. All three integration flags remain `false` until explicitly authorized.
16. *(Phase 9 — Inventory Integration)* When `IsInventoryIntegrationActive == true`, `InventoryStore` posts atomically via `IAccountingPostingEngine` using logical `AccountMappings` (`1130`, `3900`, `5200`, `5210`, `5220`) for `OpeningBalanceBatch` (subject to **DEC-09-01** cross-workflow guard preventing duplicate `1130`/`3900` posting), `ManualAdjustment` Increase (`5220`) & Decrease (`Shortage` → `5210`, `WriteOff` → `5200`), and `StocktakeSession` (0, 1, or 2 immutable JEs via `StocktakeSurplus` / `StocktakeShortage`; zero-variance lines and Draft cancellations produce zero GL impact). Positive-quantity increases enforce `TotalValue > 0` (**DEC-09-02**) without altering flag-off behavior or rejecting zero-variance Stocktake lines, and zero-value JEs are never created. Stocktake posting, cancellation, count saving, and snapshot refresh acquire `ClothingStoreERP:Inventory:Stocktake:{sessionId:N}` **before** loading status, sorted variant balance locks, and `Accounting:Sequence:{fiscalYear}` (**DEC-09-03**). Legacy uncosted stock remains blocked (`InvalidInventoryCostState`), rollback invokes `ChangeTracker.Clear()`, GL `1130` incremental reconciliation variance equals `0.00` per workflow, and all three integration flags remain `false` until separately authorized.
17. *(Phase 11 — Accounting Integration Setup in `/seed` & Safety Hardening)* Only an authenticated active `Admin` holding a valid `/seed` token session may view or manage integration flags inside the `/seed` **Accounting Integration Setup** section (class-level `[AllowAnonymous]` removed from `InitialSetupController`; applied only to bootstrap actions; `POST /seed/accounting-integration` enforces `[Authorize(Policy = "AdminOnly")]`, Seed middleware session, antiforgery, and DB active-Admin verification recording exact `UpdatedByUserId`). Mixed flag states are rejected server-side (`all-OFF` or `all-ON` only); activation is blocked if `CutoverDate` is missing, cutover/current annual+monthly periods are not open, any required mapping (incl. `OPENING_BALANCE_EQUITY`) is missing/inactive/non-postable, or any pre-existing operational document exists; deactivation is blocked if posted integration JEs or post-cutover activity exist; Inventory cannot be disabled while Purchasing/Sales remain active. All changes are serialized with `sp_getapplock` (`ClothingStoreERP:ACC-001:AccountingSettings`) + `RowVersion` and append an immutable `AccountingIntegrationAuditLog` row in the same transaction (`20261223003633_AddAccountingIntegrationAuditLogs`). `AccountingStore.SetCutoverDateAsync` locks `CutoverDate` under the same app lock once any flag is active or posted integration JEs exist. `SalesStore.CreateAndApproveReturnAsync` fails closed with `OriginalJournalEntryNotFound` / `OriginalCostUnavailable` if the original sales invoice lacks its posted `InvoiceRevenue` / `InvoiceCogs` JE or captured `CogsAmount`.
