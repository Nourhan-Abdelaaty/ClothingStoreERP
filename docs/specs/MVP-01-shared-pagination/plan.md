# Shared Pagination UI — Implementation Plan

**Feature ID:** MVP-01  
**Folder:** `docs/specs/MVP-01-shared-pagination/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 1 of 5 (**`MVP-01`** → `MVP-03` → `MVP-04` → `MVP-02` → `MVP-05`)

---

## 1. Files Expected to Change

### New Files
1. `src/ClothingStoreERP.Web/Models/PaginationViewModel.cs`
   - Defines `PaginationViewModel` with computed page math, `GetVisiblePageNumbers(int windowRadius = 2)`, `BuildRouteValues(int targetPage)`, and static helper `FormatDate(DateOnly? date)` using `CultureInfo.InvariantCulture` (`"yyyy-MM-dd"`).
   - Helper factory method `PaginationViewModel.Create(string controller, string action, int pageNumber, int pageSize, int totalCount, IEnumerable<KeyValuePair<string, string?>> routeValues, string? ariaLabel = null)` that drops null/empty values and prevents callers from accidentally overwriting `PageNumber`/`PageSize`.
2. `src/ClothingStoreERP.Web/Views/Shared/_Pagination.cshtml`
   - Reusable Razor partial rendering Bootstrap `pagination-sm` bar + localized summary + accessible `aria-label` / `aria-current="page"`.
3. `tests/ClothingStoreERP.UnitTests/Web/PaginationViewModelTests.cs`
   - Exhaustive unit tests for page calculation, windowing, ellipsis rules, out-of-range page clamping, zero/negative guards, and filter route-value preservation.

### Modified Files
4. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` — add 5 `Common_Pagination*` keys.
5. `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx` — add matching 5 Arabic keys (1:1 parity).
6. `src/ClothingStoreERP.Web/Views/Sales/Customers.cshtml` — add `_Pagination` partial inside card container.
7. `src/ClothingStoreERP.Web/Views/Sales/Invoices.cshtml` — add `_Pagination` partial inside card container.
8. `src/ClothingStoreERP.Web/Views/Purchasing/Suppliers.cshtml` — add `_Pagination` partial inside card container.
9. `src/ClothingStoreERP.Web/Views/Purchasing/Invoices.cshtml` — add `_Pagination` partial inside card container.
10. `src/ClothingStoreERP.Web/Views/Purchasing/Payments.cshtml` — add `_Pagination` partial inside card container.
11. `src/ClothingStoreERP.Web/Views/Purchasing/Returns.cshtml` — add `_Pagination` partial inside card container.

### Optionally Modified (Only If Needed During Test Verification)
- `src/ClothingStoreERP.Web/Controllers/SalesController.cs` — verify `Customers` and `Invoices` normalize `PageNumber < 1` and `PageSize <= 0` consistently with `PurchasingController`.
- `src/ClothingStoreERP.Web/Controllers/PurchasingController.cs` — verify `Suppliers`, `Invoices`, `Payments`, `Returns` normalize `PageNumber < 1` and `PageSize <= 0` (already confirmed on `Suppliers` lines 41–42).

### Test Files
12. `tests/ClothingStoreERP.UnitTests/Web/PaginationViewModelTests.cs` (new)
13. Existing `SharedResourceTests` (run unchanged to enforce 1:1 EN/AR resource parity).
14. `tests/ClothingStoreERP.IntegrationTests/Web/` (new or existing MVC rendering test class) — verify all 6 list endpoints render page links, preserve query filters (including Arabic text and `yyyy-MM-dd` dates), and behave properly in both `en-US` and `ar-EG`.

---

## 2. Architecture & Design Decisions

1. **No backend changes:** Reuse existing `PagedResult<T>` on all six search ViewModels.
2. **Single partial for all views:** Keep `PaginationViewModel` free of domain dependencies (`ClothingStoreERP.Web.Models` only) so any module (including MVP-02's Supplier Refunds list) can reuse it cleanly.
3. **Clean URLs:** Omit null/empty filter keys from `RouteValues`; omit `PageSize` only? No — keep `PageSize` explicitly so custom `?PageSize=50` stays sticky across page changes.
4. **Windowed links:** Avoid rendering 100+ page links when tables grow large; default `windowRadius = 2` (shows at most 7 numeric slots: `1`, `...`, `p-2`, `p-1`, `p`, `p+1`, `p+2`, `...`, `last`).
5. **Defensive `BuildRouteValues`:** Copy base filter dictionary, remove any pre-existing `PageNumber`/`PageSize` keys (case-insensitive), then set exact `PageNumber` and `PageSize`.

---

## 3. Verification Strategy

1. **Unit Tests:**
   - `TotalCount = 0`, `TotalCount = 1`, `TotalCount = 25` (`TotalPages = 1`), `TotalCount = 26` (`TotalPages = 2`).
   - Windowing on `TotalPages = 5`, `7`, `8`, `50` at pages `1`, `2`, `4`, `25`, `48`, `50`.
   - `PageNumber < 1`, `PageNumber > TotalPages`, `PageSize <= 0`.
   - `RouteValues` omits null/whitespace values, formats `DateOnly` as `yyyy-MM-dd`, preserves Arabic query strings, overrides stale `PageNumber`/`PageSize`.
2. **Localization Verification:**
   - Run `SharedResourceTests` (ensures exact EN/AR parity and non-empty values).
3. **UI / Integration Verification:**
   - Using isolated test host (in-memory or approved test DB), seed >25 records or mock `ISalesUseCases` / `IPurchasingUseCases` in WebApplicationFactory test.
   - Confirm each of the 6 views renders `_Pagination`, page 2 link contains active filter parameters, and `ar-EG` renders RTL Arabic labels with `dir="ltr"` numeric ranges.
4. **Build Check:**
   - Release solution build with `0` warnings / `0` errors.
