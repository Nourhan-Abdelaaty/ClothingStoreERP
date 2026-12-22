# NourERP Dashboard Implementation Plan

**Feature ID:** DASH-001  
**Spec:** [spec.md](./spec.md)

## Architecture & Changes by Layer

### 1. Application Layer (`src/ClothingStoreERP.Application/Dashboard/`)
- `DashboardContracts.cs`: Read-only DTOs, `DashboardPeriodPreset`, `DashboardCriteria`, `DashboardOutcome`, `DashboardResult<T>`, `IDashboardStore`, and `IDashboardUseCases`.
- `DashboardCalculations.cs`: Pure, persistence-independent helpers:
  - `ResolveDateRange(preset, today, customFrom, customTo)`
  - `CalculateAverageOrderValue(netSales, invoiceCount)`
  - `CalculatePaymentMethodBreakdown(totals)`
  - `BuildTrendBuckets(fromDate, toDate, salesInvoices, salesReturns, purchaseInvoices, purchaseReturns)`
- `DashboardUseCases.cs`: Thin orchestration delegating to `IDashboardStore` with date-range normalization.

### 2. Infrastructure Layer (`src/ClothingStoreERP.Infrastructure/Dashboard/`)
- `DashboardStore.cs`: Read-only EF Core implementation (`AsNoTracking()` everywhere, zero `SaveChanges`, sequential awaits):
  - Period aggregates for Sales/Purchases Invoices & Returns (SQL `GroupBy` by date).
  - Current AR/AP subledger balances matching `AccountingStore.GetSubledgerReconciliationAsync`, reusing `AccountingStore.ComputeVerifiedExchangeOffsetTotal`.
  - Customers/Suppliers with positive balance via grouped SQL projections (no N+1).
  - Payment method breakdown (`SalesPaymentMethodLines` joined to active `SalesPayments`).
  - Inventory health (MWAC value, units, active products/variants, in-stock vs out-of-stock, uncosted positive stock) and top 6 out-of-stock active variants.
  - Pending draft counts across Sales Invoices, Purchase Invoices, Purchase Returns, Stocktakes, and Journal Entries.
  - Financial snapshot reusing `IAccountingStore.GetIncomeStatementAsync` + dynamic cash account mapping via `FinancialReportBuilder.ResolveCashScopeAccountIds`.
  - Recent activity merging bounded top-8 snapshots across 7 entity types.
- `DependencyInjection.cs`: Register `IDashboardStore` and `IDashboardUseCases`.

### 3. Web Layer (`src/ClothingStoreERP.Web/`)
- `Models/DashboardViewModel.cs`: View model carrying role flag, filter state, localized-ready summary, and error flag.
- `Controllers/HomeController.cs`:
  - Returns non-admin welcome state immediately with zero DB access when `!User.IsInRole("Admin")`.
  - Loads read-only dashboard summary for Admin users using `TimeProvider` and `IDashboardUseCases`.
- `Views/Home/Index.cshtml`: NourERP Dashboard with existing `erp-*` components plus `dash-*` layout classes.
- `wwwroot/css/site.css`: Scoped `dash-*` styling aligned with Navy `#172536`, Terracotta `#bd7658`, Canvas `#f5f3ef`, RTL/LTR logical properties, and responsive breakpoints.
- `wwwroot/js/dashboard.js`: Zero-dependency accessible tooltip handler for the inline SVG trend chart.
- `Resources/SharedResource.resx` and `Resources/SharedResource.ar-EG.resx`: Full 1:1 localized strings for all Dashboard headings, KPIs, labels, statuses, tooltips, and empty states.

### 4. Tests (`tests/`)
- `ClothingStoreERP.UnitTests/Dashboard/DashboardCalculationsTests.cs`
- `ClothingStoreERP.IntegrationTests/Dashboard/DashboardIntegrationTests.cs`
- Update `ApplicationLayoutWebApplicationFactory` in `ApplicationLayoutIntegrationTests.cs` to supply a fake `IDashboardUseCases` preserving the APP-001 `DatabaseAccessGuard` invariant.

## Verification Strategy
1. Run `dotnet build ClothingStoreERP.sln -c Release`.
2. Run unit and integration tests for Dashboard, Localization, and Layout (`dotnet test -c Release`).
3. Inspect the rendered Dashboard in both `en-US` (LTR) and `ar-EG` (RTL) if the configured environment supports rendering.
