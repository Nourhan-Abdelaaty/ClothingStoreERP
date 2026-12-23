# Shared Pagination UI — Tasks

**Feature ID:** MVP-01  
**Folder:** `docs/specs/MVP-01-shared-pagination/`  
**Status:** Closed — Verified (Unit, HTTP HTML, & Bilingual Browser QA)  
**Execution Order:** 1 of 5 (**`MVP-01`** → `MVP-03` → `MVP-04` → `MVP-02` → `MVP-05`)

---

## Ordered Implementation Tasks

### [x] MVP-01-T01 — Add Shared Pagination Resource Keys
- **Files:** `src/ClothingStoreERP.Web/Resources/SharedResource.resx`, `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx`
- **Action:** Add `Common_PaginationAriaLabel`, `Common_PaginationPrevious`, `Common_PaginationNext`, `Common_PaginationSummary`, and `Common_PaginationPageLabel` in both EN and AR.
- **Acceptance Criteria:**
  - Exact 1:1 key parity between `SharedResource.resx` and `SharedResource.ar-EG.resx`.
  - All values non-empty and natural in Egyptian/business Arabic.
  - Existing `SharedResourceTests` pass.

### [x] MVP-01-T02 — Create `PaginationViewModel`
- **Files:** `src/ClothingStoreERP.Web/Models/PaginationViewModel.cs`
- **Action:** Implement `PaginationViewModel`, `Create(...)` factory, `FormatDate(DateOnly?)`, `GetVisiblePageNumbers(int windowRadius = 2)`, and `BuildRouteValues(int targetPage)`.
- **Acceptance Criteria:**
  - Zero divide-by-zero or out-of-range exceptions when `TotalCount == 0`, `PageSize <= 0`, `PageNumber < 1`, or `PageNumber > TotalPages`.
  - Windowed page list contains no duplicates and stays bounded for large `TotalPages`.
  - `DateOnly` values formatted as invariant `yyyy-MM-dd`.
  - Null/whitespace filter entries omitted from generated route dictionary.

### [x] MVP-01-T03 — Create Shared `_Pagination.cshtml` Partial
- **Files:** `src/ClothingStoreERP.Web/Views/Shared/_Pagination.cshtml`
- **Action:** Implement reusable Bootstrap `card-footer` pagination partial with summary line, accessible `<nav aria-label="...">`, `Previous`/`Next`, windowed numeric links, `...` separators, and `aria-current="page"`.
- **Acceptance Criteria:**
  - Renders nothing when `Model.TotalCount == 0`.
  - Renders summary only when `Model.TotalPages == 1`.
  - Renders full Prev/Next + windowed links when `Model.TotalPages > 1`.
  - Works in both `en-US` (LTR) and `ar-EG` (RTL) with `dir="ltr"` on numeric ranges.

### [x] MVP-01-T04 — Wire `_Pagination` Into All Six Target Views
- **Files:**
  - `src/ClothingStoreERP.Web/Views/Sales/Customers.cshtml`
  - `src/ClothingStoreERP.Web/Views/Sales/Invoices.cshtml`
  - `src/ClothingStoreERP.Web/Views/Purchasing/Suppliers.cshtml`
  - `src/ClothingStoreERP.Web/Views/Purchasing/Invoices.cshtml`
  - `src/ClothingStoreERP.Web/Views/Purchasing/Payments.cshtml`
  - `src/ClothingStoreERP.Web/Views/Purchasing/Returns.cshtml`
- **Action:** Append `<partial name="_Pagination" model="..." />` inside each view's main `.card.erp-card`, guarded by `Model.Results is not null && Model.Results.TotalCount > 0`, passing every filter property from §2.2 of `spec.md`.
- **Acceptance Criteria:**
  - All 6 views preserve all active filter parameters across page changes.
  - Submitting a new search resets `PageNumber` to `1`.
  - `Sales/Invoices` preserves `Status` if present in query string without altering filter inputs.
  - Existing `SalesController` / `PurchasingController` bounds checks verified for `PageNumber < 1` and `PageSize <= 0`.

### [x] MVP-01-T05 — Write Unit & View Rendering Tests
- **Files:** `tests/ClothingStoreERP.UnitTests/Web/PaginationViewModelTests.cs`, MVC rendering test(s) under `tests/ClothingStoreERP.IntegrationTests/Web/` (or unit test host without DB dependency)
- **Action:** Cover all edge cases in `spec.md` §5 and assert rendered `href` query strings for all 6 views in both `en-US` and `ar-EG`.
- **Acceptance Criteria:**
  - All new unit/rendering tests pass.
  - All 6 screens verified to preserve filters and omit empty keys.
  - No `en-US`/`ar-EG` formatting regressions on `DateOnly` query values.

### [x] MVP-01-T06 — Build & Regression Verification
- **Action:** Run Release solution build and full non-baseline unit tests (including `SharedResourceTests`).
- **Acceptance Criteria:**
  - `0 Warning(s) / 0 Error(s)` in Release build.
  - Full unit test suite green with zero regressions.
