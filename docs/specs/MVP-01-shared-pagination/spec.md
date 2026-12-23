# Shared Pagination UI — Specification

**Feature ID:** MVP-01  
**Folder:** `docs/specs/MVP-01-shared-pagination/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 1 of 5 (**`MVP-01`** → `MVP-03` → `MVP-04` → `MVP-02` → `MVP-05`)  
**Scope:** Single-shop retail MVP (`en-US` LTR / `ar-EG` RTL). Reusable pagination partial view and lightweight ViewModel wired into the six list screens currently missing pagination controls.  
**References:** `docs/specs/SALES-001/`, `docs/specs/PUR-001/`, `docs/specs/ACC-001-accounting/`, `docs/specs/LOC-001-Application-Localization/`

---

## 1. Objective

Add a single, consistent, accessible, RTL/LTR-aware shared pagination component across the six operational list screens whose backend queries already return `PagedResult<T>` (default page size `25`, max `100`) but whose Razor views currently render no page navigation.

Without pagination UI, any shop exceeding 25 customers, sales invoices, suppliers, purchase invoices, supplier payments, or purchase returns cannot browse beyond page 1 without manually editing the URL query string.

---

## 2. Current Implementation Findings

### 2.1 Existing Screens With Pagination (Reference Patterns)
- `Accounting/JournalEntries.cshtml` (lines 153–178) and `Accounting/AccountLedger.cshtml` — best current pattern: renders `card-footer` with `Accounting_PaginationSummary` (`Page {0} of {1} ({2} items)`) and `Previous` / `Next` links preserving all filter query parameters.
- `Inventory/Index.cshtml`, `Inventory/Movements.cshtml`, `Inventory/OpeningBalances.cshtml`, `Inventory/Stocktakes.cshtml` — module-specific pagination blocks.
- `Sales/Payments.cshtml` and `Sales/Returns.cshtml` — naive `1..totalPages` numeric loop (scales poorly for large datasets; harmonizing these existing views is **out of scope** for MVP-01 unless approved later).

### 2.2 Six Target Screens Currently Missing Pagination UI
All six controllers already accept `PageNumber` / `PageSize` and bind `PagedResult<T>`:

| # | Screen | ViewModel | Active Filter / Route Parameters to Preserve | Default / Max PageSize |
|---|--------|-----------|---------------------------------------------|------------------------|
| 1 | `Sales/Customers` | `CustomerSearchViewModel` (`SalesViewModels.cs:11–18`) | `Name`, `IsActive`, `PageSize` | `SalesDefaults.DefaultPageSize` (25) / `MaxPageSize` (100) |
| 2 | `Sales/Invoices` | `SalesInvoiceSearchViewModel` (`SalesViewModels.cs:125–135`) | `InvoiceNumber`, `CustomerName`, `FromDate`, `ToDate`, `Status`, `PageSize` | `25` / `100` |
| 3 | `Purchasing/Suppliers` | `SupplierSearchViewModel` (`PurchasingViewModels.cs:11–18`) | `Name`, `IsActive`, `PageSize` | `PurchasingDefaults.DefaultPageSize` (25) / `MaxPageSize` (100) |
| 4 | `Purchasing/Invoices` | `PurchaseInvoiceSearchViewModel` (`PurchasingViewModels.cs:46–58`) | `SupplierId`, `Status`, `InvoiceNumber`, `SupplierInvoiceNumber`, `FromDate`, `ToDate`, `PageSize` | `25` / `100` |
| 5 | `Purchasing/Payments` | `SupplierPaymentSearchViewModel` (`PurchasingViewModels.cs:116–128`) | `SupplierId`, `PurchaseInvoiceId`, `PaymentMethod`, `Status`, `FromDate`, `ToDate`, `PageSize` | `25` / `100` |
| 6 | `Purchasing/Returns` | `PurchaseReturnSearchViewModel` (`PurchasingViewModels.cs:192–204`) | `SupplierId`, `PurchaseInvoiceId`, `Status`, `ReturnNumber`, `FromDate`, `ToDate`, `PageSize` | `25` / `100` |

> **Verified note:** `Sales/Invoices.cshtml` (lines 21–42) currently has no `Status` filter input in its form, though `SalesInvoiceSearchViewModel` includes `Status`. Passing `Status` in `RouteValues` preserves it when present via query string without modifying filter UX in MVP-01.

> **Verified note:** `PagedResult<T>` exists in `ClothingStoreERP.Application.Inventory` and is reused by `Sales` and `Purchasing` (`PurchasingViewModels.cs:2`, `SalesViewModels.cs:2`). No backend or Application contract changes are needed.

---

## 3. Functional Requirements

### FR-01: Reusable Pagination ViewModel
Create `PaginationViewModel` in `src/ClothingStoreERP.Web/Models/PaginationViewModel.cs` containing:
- `Controller` (`string`) — target MVC controller name.
- `Action` (`string`) — target MVC action name.
- `PageNumber` (`int`) — current 1-based page number.
- `PageSize` (`int`) — active page size.
- `TotalCount` (`int`) — total matching records.
- `RouteValues` (`IReadOnlyDictionary<string, string?>`) — active filters preserved on every link (keys omitted when null or whitespace to keep URLs clean).
- `AriaLabel` (`string?`) — localized landmark label (defaults to shared `Common_PaginationAriaLabel`).
- Computed properties:
  - `TotalPages`: `PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0`.
  - `HasPreviousPage`: `PageNumber > 1`.
  - `HasNextPage`: `PageNumber < TotalPages`.
  - `StartItem`: `TotalCount == 0 ? 0 : ((PageNumber - 1) * PageSize) + 1`.
  - `EndItem`: `TotalCount == 0 ? 0 : Math.Min(PageNumber * PageSize, TotalCount)`.
  - `GetVisiblePageNumbers(int windowRadius = 2)`: windowed list producing `1`, ellipsis marker (`null`), `[PageNumber - r .. PageNumber + r]`, ellipsis marker (`null`), `TotalPages` (no duplicate page numbers, bounded link count even for 10,000+ records).

### FR-02: Shared Razor Partial (`Views/Shared/_Pagination.cshtml`)
- Renders inside `<div class="card-footer ...">` (or consistent wrapper matching `Accounting/JournalEntries.cshtml:155`).
- Visibility rule:
  - When `TotalCount == 0`: render nothing.
  - When `TotalPages == 1`: render only the summary line (e.g., `Showing 1–12 of 12`) without disabled Previous/Next buttons. (Alternative: hide controls cleanly while preserving total count visibility — recommended so users always know how many records matched.)
  - When `TotalPages > 1`: render summary line + `<nav aria-label="...">` with `<ul class="pagination pagination-sm mb-0">`:
    - `Previous` button (`disabled` span when `!HasPreviousPage`).
    - First page, optional `...` (`aria-hidden="true"`), windowed pages, optional `...`, last page.
    - Current page marked with `active` and `aria-current="page"`.
    - `Next` button (`disabled` span when `!HasNextPage`).
- Uses `asp-controller`, `asp-action`, and `asp-all-route-data` with exact filter keys plus `PageNumber` and `PageSize`.
- All filter search `<form method="get">` actions continue resetting `PageNumber` to `1` naturally on submit (since no hidden `PageNumber` input is placed inside the search form).

### FR-03: Screen Integration
Wire `<partial name="_Pagination" model="..." />` into the bottom of the card container on all six screens listed in §2.2.

### FR-04: Non-Goals / Out of Scope
- Do **not** alter `PagedResult<T>`, repository queries, default page sizes, or sorting rules.
- Do **not** add a dynamic page-size dropdown unless requested later (URL `PageSize` parameter is still preserved when supplied).
- Do **not** refactor `Accounting`, `Inventory`, `Sales/Payments`, or `Sales/Returns` pagination in this sprint.
- Do **not** alter `Sales/Invoices` filter fields or add new filters.

---

## 4. Authorization, Validation & Localization

- **Authorization:** All six target controllers already enforce `[Authorize(Policy = "AdminOnly")]`. `_Pagination.cshtml` only renders navigation links to the same authorized action.
- **Validation / Bounds:**
  - Verify each controller clamps `PageNumber < 1` to `1` and `PageSize <= 0` to `DefaultPageSize` (and backend clamps `PageSize > MaxPageSize` to `MaxPageSize`).
  - Handle out-of-range `PageNumber > TotalPages` gracefully: display current page empty state or clamp link targets so `Previous` navigates back to `TotalPages` when `PageNumber > TotalPages` (ensure `GetVisiblePageNumbers` handles `PageNumber > TotalPages` safely without negative ranges or exceptions).
  - Format `DateOnly` route values with `yyyy-MM-dd` (`CultureInfo.InvariantCulture`) so links work identically in `en-US` and `ar-EG`.
- **Localization (`en-US` / `ar-EG`):**
  - Add shared keys to both `SharedResource.resx` and `SharedResource.ar-EG.resx` (maintaining 1:1 parity per `SharedResourceTests`):
    - `Common_PaginationAriaLabel` — `"Pagination"` / `"ترقيم الصفحات"`
    - `Common_PaginationPrevious` — `"Previous"` / `"السابق"`
    - `Common_PaginationNext` — `"Next"` / `"التالي"`
    - `Common_PaginationSummary` — `"Showing {0}–{1} of {2} (Page {3} of {4})"` / `"عرض {0}–{1} من {2} (صفحة {3} من {4})"`
    - `Common_PaginationPageLabel` — `"Page {0}"` / `"صفحة {0}"`
  - **RTL/LTR Behavior:**
    - Use Bootstrap logical utilities (`ms-*` / `me-*`, `justify-content-between`, `flex-wrap`).
    - Page numbers and numeric summary ranges wrapped in `dir="ltr"` where needed so `1–25` does not flip unexpectedly in Arabic.
    - Pagination `Previous` / `Next` border radii follow Bootstrap's RTL stylesheet automatically (`bootstrap.rtl.min.css`).
    - No arrow glyph hardcoding that would point the wrong direction in RTL.

---

## 5. Edge Cases & Failure Handling

| Case | Expected Behavior |
|------|-------------------|
| `TotalCount == 0` | No pagination bar rendered (existing empty-state table row remains). |
| `TotalCount <= PageSize` (`TotalPages == 1`) | Summary line shown (`Showing 1–N of N`), no Prev/Next controls. |
| `TotalPages == 2..7` | All page numbers shown without unnecessary ellipsis. |
| `TotalPages == 50` at page `1`, `25`, `50` | Windowed links bounded (max ~7–9 buttons + Prev/Next), no duplicate `1` or `50`. |
| `PageNumber > TotalPages` (e.g., user edited URL to `?PageNumber=999`) | No crash; `Previous` targets `TotalPages` (clamped) or page `1` link works; `EndItem` never exceeds `TotalCount`; `StartItem` clamped safely or summary falls back cleanly to page indicator. |
| `PageSize == 0` or negative | `TotalPages == 0`; no divide-by-zero exception. |
| Filters with Arabic text / spaces / `DateOnly` | Properly URL-encoded via ASP.NET Core `asp-all-route-data` with `yyyy-MM-dd` invariant date formatting. |
| `Model.Results == null` (e.g., backend error) | View passes pagination partial only when `Model.Results is not null && Model.Results.TotalCount > 0`. |

---

## 6. Dependencies & Risks

- **Dependencies:** None. MVP-01 can be executed first and independently of MVP-02 through MVP-05.
- **Note with MVP-02:** When MVP-02 adds Supplier Refunds history on `SupplierDetails`, it can directly reuse `_Pagination.cshtml` with zero duplication.
- **Risks (Low):**
  - Parameter name mismatch in `RouteValues` dropping an active filter on page 2. Mitigated by unit/UI tests inspecting generated `href` query strings for each of the six views.
  - `DateOnly` culture-dependent formatting producing invalid query parameters under `ar-EG`. Mitigated by explicit `ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)` helper on `PaginationViewModel`.
