# NourERP Dashboard Specification

**Feature ID:** DASH-001  
**Status:** Approved for implementation  
**Module:** Dashboard / Overview (`Home/Index`)  
**Dependencies:** AUTH-003 (Login/Logout), APP-001 (Application Layout & Sidebar), LOC-001 (Localization), CAT-001 (Catalog), INV-001 (Inventory), PUR-001 (Purchasing), SALES-001 (Sales & POS), ACC-001 (Accounting)

## 1. Objective

Transform the authenticated landing page (`GET /`, `HomeController.Index`) from a placeholder into the main executive overview Dashboard for **NourERP**. The Dashboard enables store administrators to assess current business health, cash/receivable/payable exposure, stock readiness, recent activity, and pending actions within seconds—strictly using verified, read-only data from existing modules.

## 2. Confirmed Business & Technical Constraints

- Single-branch clothing store ERP; default currency is **EGP**.
- Read-only access only: zero writes, zero schema changes, zero migrations, zero seed operations.
- Reuse existing domain rules and GL/subledger calculation logic (no invented metrics or duplicate formulas).
- Respect existing authorization boundaries:
  - `HomeController.Index` remains `[Authorize]`.
  - Operational and financial ERP modules (`Sales`, `Purchasing`, `Inventory`, `Catalog`, `Accounting`) are restricted to `AdminOnly`.
  - Non-admin authenticated users see a clean welcome view without ERP metrics, admin module links, or database queries.
- Full `ar-EG` (RTL) and `en-US` (LTR) localization via `SharedResource` with 1:1 key parity.
- Self-contained frontend: no external CDNs (SVG chart + lightweight local JavaScript).

## 3. Data Accuracy & Known Limitations

- **Low-stock threshold does not exist in the current schema.** `ProductVariant` and `StockBalance` store `QuantityOnHand` and `RemainingValue`, without a reorder/minimum-stock level. Accordingly, the Dashboard reports **Out-of-Stock Active Variants** (`QuantityOnHand == 0` or missing `StockBalance`) rather than fabricating an arbitrary low-stock threshold.
- **GL integration is flag-gated.** `AccountingSettings` tracks `IsSalesIntegrationActive`, `IsPurchasingIntegrationActive`, and `IsInventoryIntegrationActive`. The Financial Snapshot card clearly displays GL figures sourced from `IAccountingStore.GetIncomeStatementAsync` and dynamically mapped cash accounts (`AccountMappings` + `FinancialReportBuilder.ResolveCashScopeAccountIds`), along with a transparent status indicator when any integration flag is inactive or no posted journal entries exist.
- **Subledger AR and AP match `AccountingStore.GetSubledgerReconciliationAsync`.**
  - **AR**: Approved `SalesInvoices.FinalTotal` − Active `SalesPayments.TotalAmount` − Approved `SalesReturns.BalanceReductionAmount` − Verified Exchange Offsets (`AccountingStore.ComputeVerifiedExchangeOffsetTotal`).
  - **AP**: Approved `PurchaseInvoices.FinalTotal` − Active `SupplierPayments.Amount` − `InvoiceSettlement` `SupplierCreditEntries` − Approved `PurchaseReturns.TotalReturnAmount` + `ReturnOverpaymentCredit` `SupplierCreditEntries`.
- **Inventory carrying value** uses `Sum(StockBalance.RemainingValue)` (MWAC subledger).
- **Uncosted positive-stock warning** surfaces active variants where `QuantityOnHand > 0 && RemainingValue <= 0`, because MWAC costing blocks sales issues on uncosted stock.

## 4. Dashboard Layout & Sections

1. **Page Header & Period Filter Bar**:
   - Title, concise subtitle with selected date range and currency (`EGP`), and primary terracotta `+ Point of Sale` quick action.
   - Period presets: `Today`, `Last 7 Days`, `Last 30 Days`, `This Month` (default), `This Year`, plus custom `FromDate`/`ToDate` inputs.
2. **Primary KPI Strip (4 equal cards)**:
   - **Net Sales** (period): Approved `SalesInvoices.FinalTotal` − Approved `SalesReturns.TotalReturnAmount`, invoice count, and average order value.
   - **Net Purchases** (period): Approved `PurchaseInvoices.FinalTotal` − Approved `PurchaseReturns.TotalReturnAmount`, invoice count.
   - **Customer Receivables (AR)** (current): Exact subledger balance, count of customers with positive balance, link to `/Sales/Customers`.
   - **Supplier Payables (AP)** (current): Exact subledger balance, count of suppliers with positive balance, link to `/Purchasing/Suppliers`.
3. **Trend & Attention Row (8 / 4 columns on desktop)**:
   - **Sales vs. Purchases Trend Chart** (responsive inline SVG column chart with interactive tooltips, automatic daily/weekly/monthly bucketing, Navy `#172536` and Terracotta `#bd7658`, RTL/LTR safe, zero/empty state).
   - **Needs Your Attention** actionable queue with direct links to filtered screens: Draft Sales Invoices, Draft Purchase Invoices, Draft Purchase Returns, Draft Stocktake Sessions, Draft Journal Entries, Out-of-Stock Active Variants, and Uncosted Stock (only when > 0).
4. **Operational & Financial Summary Row (4 / 4 / 4 columns on xl)**:
   - **Inventory & Stock Health**: MWAC carrying value, total units on hand, active products/variants counts, and in-stock vs. out-of-stock segmented health bar.
   - **Collections by Payment Method (Period)**: Active `SalesPaymentMethodLines` grouped by `Cash`, `BankTransfer`, `VodafoneCash`, `CustomerCredit` with % share, plus Total Collected vs. Supplier Payments Out footer.
   - **Financial Snapshot (GL)**: Cash & Bank balance (mapped accounts), Gross Profit, Operating Expenses, and Net Income (period) with integration status indicator and links to Accounting reports.
5. **Activity & Watchlist Row (7 / 5 columns on desktop)**:
   - **Recent Transactions**: Top 8 most recent entries across Sales Invoices, Sales Returns, Sales Payments, Purchase Invoices, Purchase Returns, Supplier Payments, and Manual Journal Entries with document link, party, date, status pill, and EGP amount.
   - **Out-of-Stock Active Items**: Top 6 active variants with `0` on hand, linking to `/Inventory/Product/{id}` and full list `/Inventory?StockState=OutOfStock`.

## 5. Non-Functional Requirements

- Responsive across Desktop, Tablet, and Mobile with zero horizontal overflow.
- Consistent with NourERP brand palette: Navy `#172536`, Terracotta `#bd7658`, Canvas `#f5f3ef`.
- All queries use `AsNoTracking()`, SQL-side grouping/aggregation, bounded `.Take(...)`, and zero N+1 patterns.
- Sequential execution on the scoped `ApplicationDbContext` (no concurrent `DbContext` calls).
