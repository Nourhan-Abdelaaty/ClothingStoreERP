# Application Layout and Navigation Implementation Tasks

**Feature ID:** APP-001  
**Status:** Approved — implementation in progress (T06 and T08 manual authenticated-shell checks pending)
**Source of truth:** [APP-001 specification](spec.md) and [APP-001 implementation plan](plan.md)

## Execution rule

Do not begin implementation until this specification, plan, and task breakdown are reviewed and approved. Work one task at a time in order. Mark a task complete only after its verification steps pass.

## Scope boundaries

- Web UI shell and navigation only.
- Do not modify controllers, `Program.cs`, Domain, Application, Infrastructure, feature views, existing specs, or database schema.
- Do not add packages, projects, icon libraries, or frameworks.
- Do not connect to or modify any database, and do not run SQL-backed tests.
- Preserve authentication, authorization, localization, antiforgery, and Catalog behavior.
- Keep the minimal shell for Login and Initial setup without sidebar or normal header.

## Ordered task checklist

- [x] APP-001-T01 — Add layout localization keys and resource properties
- [x] APP-001-T02 — Add sidebar navigation model with role filtering and active-state rules
- [x] APP-001-T03 — Create shared layout partials and preserve the minimal shell
- [x] APP-001-T04 — Build the normal application shell with sidebar, header, main, and footer
- [x] APP-001-T05 — Add shell styles with RTL/LTR and active navigation states
- [ ] APP-001-T06 — Add responsive off-canvas sidebar and accessibility behavior
- [x] APP-001-T07 — Add database-free unit and integration tests for layout and navigation
- [ ] APP-001-T08 — Run regression verification and manual accessibility/responsive review

### Implementation notes

- T01–T05 and T07 are implemented and verified. Added resource keys: `Layout_SkipToContent`, `Layout_CloseNavigation`, `Navigation_MainGroup`. Resource group label for Catalog uses `Catalog_Title`; the `/Catalog` entry keeps `Navigation_Catalog` to preserve the existing Catalog UI test contract.
- Verification passed: `dotnet build ClothingStoreERP.sln` (0 errors), unit tests 163 passed, database-free integration tests 67 passed and 3 existing SQL-gated Identity tests skipped. No SQL-backed test was executed and no database connection was made.
- T06 is implemented (sidebar markup, CSS, `site.js` `aria-expanded` sync, focus return, skip-link focus handler) and its markup is covered by tests. Manual drawer/keyboard checks for the authenticated shell remain pending because signing in needs a database.
- T08 automated regression checks passed. Browser checks without a database verified the minimal Login shell and anonymous normal shell (Arabic RTL and English LTR, desktop and 375px width, no horizontal overflow) and verified that activating the skip link moves focus to `main#main-content`. Manual visual and drawer/keyboard checks of the authenticated Admin shell remain pending for a later database-approved environment.

### Sidebar UX/UI Redesign & Bilingual Search (2026-12-22)

- [x] Redesigned `SidebarNavigation` hierarchy based on retail clothing-store daily workflows: direct **Home** link → **Sales & POS** (Transactions + Master Data) → **Inventory** (Daily Operations + Setup) → **Purchasing** (Transactions + Master Data) → **Product Catalog** → **Accounting** (Daily Operations + Financial Reports + Setup & Structure). All 27 implemented screens appear exactly once with zero duplicate routes.
- [x] Rebuilt `_AppSidebar.cshtml` and sidebar CSS tokens (`--erp-sidebar-width: 16rem`, `--erp-sidebar-width-collapsed: 4.25rem`, `--erp-header-height: 3.75rem`) with compact collapsible module accordions (only the current page's parent module expands by default; others stay collapsed), tree guide lines, subordinate child icons, active terracotta accents, inline section labels, and full RTL/LTR logical CSS mirroring.
- [x] Added compact bilingual (`en-US` / `ar-EG`) sidebar search powered directly by the authorized rendered DOM nodes (no separate hardcoded list; restricted screens are never exposed to non-Admin users), with Arabic character normalization (diacritics, tatweel, Alef/Ya/Ta-Marbuta/Hamza forms), relevance ranking, safe DOM `<mark>` highlighting, parent module + section context, empty state, clear button, `Ctrl+K` / `/` shortcuts, `ArrowUp`/`ArrowDown`/`Enter`/`Escape` keyboard navigation, ARIA combobox/listbox + `aria-live` status, and collapsed-rail search trigger button.
- [x] Added 14 matching `en-US` / `ar-EG` localization keys in `SharedResource.resx`, `SharedResource.ar-EG.resx`, and `SharedResource.cs` plus `SharedResource.GetLocalizedString(string, CultureInfo)` for cross-language search metadata.
- [x] Aligned `_AccountingTabs.cshtml` tab order with the same Accounting workflow (Daily Operations | Financial Reports | Setup & Structure) with subtle separators (`.erp-module-tab-sep`).
- [x] Updated and expanded `SidebarNavigationTests` (hierarchy, 27 unique screens, active state, icons, Arabic normalization, cross-language search, relevance ranking, module-name search, empty results, authorization filtering) and `ApplicationLayoutIntegrationTests` (search markup, single expanded module, bilingual metadata, non-Admin DOM exclusion, zero DB access).
- [x] Verified Release build (`dotnet build ClothingStoreERP.sln -c Release --no-restore --nologo -m:1 -p:UseSharedCompilation=false` → 0 warnings, 0 errors), unit tests (`SidebarNavigationTests` + `SharedResourceTests`: 83/83 passed; note: 16 `InitialSetupWebWorkflowTests` fail only under the sandbox due to `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys` write denial), and database-free integration tests (53/53 passed: Layout, Catalog UI, Auth UI, Language Switch).
- [x] Visual inspection via headless Edge screenshots of real database-free rendered Razor output across Desktop (`1440×900`), Tablet (`820×900`), Mobile drawer (`520×844` / `scrollW === innerW === 492`), Arabic RTL, English LTR, expanded Accounting & Catalog modules, collapsed icon-only rail, Arabic-normalized search (`الارصده` → highlights `الأرصدة`), cross-language search (`نقطة البيع` in EN UI → `Point of Sale` ranked first), and empty state. Caught and fixed two CSS bugs during visual inspection: (1) `.app-sidebar-nav[hidden]` (and panel/empty/clear `[hidden]`) explicit `display: none !important` so Bootstrap `d-flex` cannot keep the tree visible behind active search results; (2) replaced `direction: ltr` on `.app-sidebar-search-kbd` with `unicode-bidi: isolate` + RTL `left: 0.45rem; right: auto;` so `Ctrl K` never overlaps the Arabic placeholder/search icon; plus `max-width: min(var(--erp-sidebar-width), 88vw)` on mobile drawers.

---

## APP-001-T01 — Add layout localization keys and resource properties

**Objective**  
Add the minimal new shared resource strings needed for the app shell in both cultures, without changing existing keys.

**Dependencies**  
Approved APP-001 specification and plan.

**Scope**  
Localization resources only. No view changes.

**Expected files affected**  
- `src/ClothingStoreERP.Web/Resources/SharedResource.resx` (modify)
- `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx` (modify)
- `src/ClothingStoreERP.Web/Resources/SharedResource.cs` (modify)

**Implementation requirements**  
1. Reuse existing keys where meaning matches: `Layout_Footer`, `Layout_MainNavigation`, `Layout_ToggleNavigation`, `Navigation_Home`, `Navigation_Catalog`, `Navigation_Login`, `Navigation_Logout`, `Language_SwitchLabel`, `Language_Arabic`, `Language_English`, `Catalog_Title`, `Catalog_ProductsTitle`, `Catalog_CategoriesTitle`, `Catalog_BrandsTitle`.
2. Add new keys needed by the shell, at minimum:
   - `Layout_SkipToContent`
   - `Layout_CloseNavigation`
   - `Navigation_MainGroup` (Main group label; Catalog group label reuses `Catalog_Title`)
3. Add the same keys to both resx files with non-empty, natural Arabic and English values.
4. Add matching static properties on `SharedResource` following the existing pattern.
5. Do not rename, remove, or change existing resource keys or values.

**Verification steps**  
- Build Web and unit-test projects.
- Run `SharedResourceTests` (completeness and representative lookups).
- Confirm the number of new keys matches between both resource files.

**Completion criteria**  
- Both cultures contain every new key with non-empty text.
- `SharedResourceTests` passes.
- No existing key changed.

---

## APP-001-T02 — Add sidebar navigation model with role filtering and active-state rules

**Objective**  
Create a small plain helper that returns visible navigation groups for a principal and decides the active navigation entry from the current controller and action.

**Dependencies**  
APP-001-T01.

**Scope**  
Navigation model and unit tests only. No Razor or CSS changes.

**Expected files affected**  
- `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs` (create)
- `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs` (create)

**Dependency note**  
`ClothingStoreERP.UnitTests` already references `ClothingStoreERP.Web` in its project file, and existing unit tests use Web types. Do not add or change any project reference.

**Implementation requirements**  
1. Keep the model simple: records/classes for a navigation group and a navigation item with a resource key, controller, action, and active match rule. No DI service, interfaces, or generic abstractions.
2. Return:
   - Main group with Home for authenticated users.
   - Catalog group with Products, Categories, Brands only when `principal.IsInRole("Admin")`.
   - No groups when the principal is not authenticated.
3. Store resource keys, not English labels.
4. Active-state rules:
   - Home active on `Home` / `Index`.
   - Products active on `Catalog` actions: `Index`, `Details`, `CreateProduct`, `EditProduct`, `AddVariant`, `EditVariant`.
   - Categories active on `Catalog` / `Categories`.
   - Brands active on `Catalog` / `Brands`.
   - No other controller/action is marked active.
5. Keep comparison simple and culture-independent.

**Verification steps**  
- Build Web and unit-test projects.
- Run focused unit tests for:
  - anonymous principal → no groups;
  - authenticated non-Admin → Main with Home only;
  - Admin → Main plus Catalog with three entries;
  - active state for each listed action and an inactive case;
  - only one item active per current route.

**Completion criteria**  
- Helper returns correct groups and active state for all tested principals and routes.
- No controller, `Program.cs`, or view file is modified.

---

## APP-001-T03 — Create shared layout partials and preserve the minimal shell

**Objective**  
Extract reusable partials for the language switch and create header and sidebar partials ready for layout integration, without changing minimal-shell output.

**Dependencies**  
APP-001-T01, APP-001-T02.

**Scope**  
Razor partials and small `_Layout.cshtml` adjustment for the minimal-shell language switch only.

**Expected files affected**  
- `src/ClothingStoreERP.Web/Views/Shared/_LanguageSwitch.cshtml` (create)
- `src/ClothingStoreERP.Web/Views/Shared/_AppHeader.cshtml` (create)
- `src/ClothingStoreERP.Web/Views/Shared/_AppSidebar.cshtml` (create)
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` (modify)

**Implementation requirements**  
1. `_LanguageSwitch.cshtml` renders the existing language-switch POST form to `Culture/Switch` with the hidden local `returnUrl`, `ar-EG` and `en-US` submit buttons, active state `aria-current`, existing resource keys, and optional CSS class variation for normal vs minimal placement. Behavior must stay identical.
2. Replace the duplicated language-switch markup in minimal shell with the partial only if the rendered form and attributes match current behavior.
3. Minimal-shell pages (Login, Initial setup) must still render without `<header>`, sidebar `<nav>`, or the normal footer. Do not add `navbar` markup to them.
4. `_AppSidebar.cshtml` renders the sidebar landmark with:
   - the Catalog/Home groups from the navigation helper;
   - localized labels from `SharedResource`;
   - Bootstrap responsive offcanvas classes (`offcanvas-lg offcanvas-start`) and an id (`app-sidebar`);
   - a close button for the drawer using `Layout_CloseNavigation`;
   - `aria-current="page"` on the active entry;
   - no links to Privacy, `/seed`, Error, Access Denied, or unimplemented modules.
5. `_AppHeader.cshtml` renders:
   - mobile toggle button (`d-lg-none`) using `data-bs-toggle="offcanvas"`, `data-bs-target="#app-sidebar"`, `aria-controls="app-sidebar"`, initial `aria-expanded="false"`, localized `Layout_ToggleNavigation`;
   - brand link to Home (or `/` for anonymous);
   - `_LanguageSwitch`;
   - Logout POST form for authenticated users, Login link for anonymous users.
6. Use MVC tag helpers or the navigation helper for links; do not hard-code `/Catalog` paths manually unless no helper applies to the navigation item definition.
7. Do not add `aria-expanded` synchronization JavaScript in this task. T06 adds it. Do not assume Bootstrap updates the trigger attribute.

**Verification steps**  
- Build Web project.
- Render Login page in a database-free host and verify minimal-shell markup is unchanged (no header/sidebar/navbar, language switch present).
- Render a normal-shell page and verify header, sidebar groups, localized labels, close button, and role-based links.

**Completion criteria**  
- Partials exist and compile.
- Minimal shell remains free of normal navigation.
- Normal shell partials show only implemented entries and correct role filtering.

---

## APP-001-T04 — Build the normal application shell with sidebar, header, main, and footer

**Objective**  
Replace the normal-shell top navbar with the agreed sidebar plus top header shell structure, keeping main content and footer intact.

**Dependencies**  
APP-001-T03.

**Scope**  
`Views/Shared/_Layout.cshtml` normal-shell structure only.

**Expected files affected**  
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` (modify)

**Implementation requirements**  
1. Render a localized skip link as the first focusable element pointing to the main content id (`#main-content`).
2. Render the normal shell with:
   - `_AppSidebar` as the inline-start navigation region;
   - a main column containing `_AppHeader`, `<main id="main-content" tabindex="-1">` with `@RenderBody()`, and the existing footer markup. `tabindex="-1"` makes the main element programmatically focusable for the skip link.
3. Keep `<title>`, meta tags, CSS link order (Bootstrap then site.css then scoped styles), `lang`/`dir` values, and script loading unchanged.
4. Show the sidebar only for authenticated users. For anonymous visitors on normal-shell pages, render the header with brand, language switch, and Login link, without a sidebar.
5. Do not render the old `.navbar` markup in normal shell.
6. Keep the minimal-shell branch separate and unchanged except for the language-switch partial reuse from T03.
7. Keep the footer copyright year and `Layout_Footer` text as-is.

**Verification steps**  
- Build Web project.
- Inspect rendered HTML for normal and minimal shells.
- Confirm existing Catalog and Auth UI integration tests still pass after markup change.

**Completion criteria**  
- Normal shell shows sidebar, header, main content target, and footer.
- Login/Initial setup keep the minimal shell.
- Existing layout-related integration tests pass.

---

## APP-001-T05 — Add shell styles with RTL/LTR and active navigation states

**Objective**  
Style the sidebar, header, active states, and content offsets using the existing ERP tokens and logical CSS properties for both directions.

**Dependencies**  
APP-001-T04.

**Scope**  
CSS only. No view logic changes.

**Expected files affected**  
- `src/ClothingStoreERP.Web/wwwroot/css/site.css` (modify)

**Implementation requirements**  
1. Add app shell styles using existing `--erp-*` variables. Do not introduce a new color system or font stack.
2. Use logical properties (`margin-inline-start`, `padding-inline`, `border-inline-end`, `inset-inline-start`) for the sidebar offset, spacing, and dividers. Do not hard-code physical left/right layout rules.
3. Desktop (`lg` and wider):
   - sidebar is a persistent column with a fixed readable width (about 15–16rem) on the inline-start side;
   - sidebar sits on the right in Arabic RTL and on the left in English LTR;
   - header is a sticky white bar with bottom border and consistent padding;
   - main region is offset from the sidebar and keeps consistent padding.
4. Sidebar visual style: navy surface with light text; hover and active states are distinct. Active item has an inline-start accent bar, background, and bold weight, and keeps AA contrast.
5. Header layout handles brand, language switch, and user action on one row on desktop, and wraps without clipping on small screens.
6. Extend focus-visible outline rules to new shell controls if needed.
7. Preserve existing page layout inside main (`.container py-4` content must not double-scroll or clip).
8. Do not modify vendor Bootstrap files.

**Verification steps**  
- Build Web project.
- Run app locally without a database (login page and public shell checks; use test host for normal-shell markup if needed).
- Manually check Arabic and English at desktop width: sidebar side (right vs left), active state, sticky header, contrast, no horizontal scroll.
- Check the Login page still looks unchanged.

**Completion criteria**  
- Sidebar placement switches correctly by direction.
- Active state is visible and not color-only.
- Normal-shell pages render without clipped content or horizontal shell overflow.
- No new tokens, packages, or vendor edits.

---

## APP-001-T06 — Add responsive off-canvas sidebar and accessibility behavior

**Objective**  
Make the sidebar work as an accessible drawer below the desktop breakpoint with correct `aria-expanded` state, skip-link focus movement, keyboard support, and focus return.

**Dependencies**  
APP-001-T05.

**Scope**  
Responsive CSS, markup attributes, and small dependency-free JavaScript in `site.js` for behaviors Bootstrap 5.3.3 does not guarantee.

**Expected files affected**  
- `src/ClothingStoreERP.Web/wwwroot/css/site.css` (modify)
- `src/ClothingStoreERP.Web/Views/Shared/_AppSidebar.cshtml` (modify if attribute adjustments are needed)
- `src/ClothingStoreERP.Web/Views/Shared/_AppHeader.cshtml` (modify if toggle attributes need adjustment)
- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` (modify only if skip-link/main focus markup needs adjustment)
- `src/ClothingStoreERP.Web/wwwroot/js/site.js` (modify; keep existing password toggle unchanged and follow the existing localized `data-*` pattern)

**Implementation requirements**  
1. Below `lg` (992px), the sidebar opens as an off-canvas drawer from the inline-start side using Bootstrap's responsive offcanvas behavior.
2. Show the header toggle only below `lg`; hide the sidebar close button at `lg` and above.
3. Do not assume Bootstrap 5.3.3 updates `aria-expanded` on the toggle button. Implement explicit synchronization in `site.js`:
   - markup starts with `aria-expanded="false"`;
   - set `aria-expanded="true"` when the sidebar opens (`show.bs.offcanvas` / `shown.bs.offcanvas`);
   - set `aria-expanded="false"` when it closes (`hide.bs.offcanvas` / `hidden.bs.offcanvas`);
   - this must work for every close path: toggle, close button, backdrop click, and `Escape`.
4. Verify and, if needed, add a minimal handler so focus moves into the drawer when it opens and returns to the toggle button after it closes by any path. Keep the change small and dependency-free.
5. Verify `Escape`, backdrop click, and close button click close the drawer and keep `aria-expanded` in sync.
6. Ensure the sidebar `<nav>` has the localized accessible name, the toggle exposes `aria-controls="app-sidebar"`, and the current page keeps `aria-current="page"`.
7. Skip link focus: the skip link becomes visible on keyboard focus and, when activated, moves keyboard focus to `<main id="main-content" tabindex="-1">`. Add a minimal focus handler in `site.js` if native fragment focus is not reliable in the verified browsers.
8. Content remains usable down to 320px width; header actions wrap or move without clipping.
9. Keep `prefers-reduced-motion` effective for any new transitions.

**Verification steps**  
- Build Web project.
- Automated markup checks: toggle has `aria-controls="app-sidebar"` and initial `aria-expanded="false"`; `<main id="main-content" tabindex="-1">` exists; skip link targets `#main-content`; close button and drawer have localized accessible names.
- Manual drawer checks below `lg` in Arabic (RTL) and English (LTR):
  - drawer opens from the correct inline-start side;
  - `aria-expanded` is `"false"` before opening, `"true"` while open, and `"false"` after closing by each close path (toggle, close button, backdrop, `Escape`);
  - focus enters the drawer when it opens and returns to the toggle button after it closes;
  - keyboard-only operation works with visible focus.
- Manual keyboard check at desktop width in both RTL and LTR: skip link is visible on focus, activating it moves focus to the main content, and all sidebar links, header controls, language switch, and login/logout remain operable.
- Visual check at desktop and mobile widths: sidebar side, spacing, wrapping header actions, active state, no horizontal page scroll, no clipped controls.

**Completion criteria**  
- Drawer opens and closes from the inline-start side in both directions.
- `aria-expanded` stays in sync with the actual drawer state on every open and close path.
- Focus enters the drawer on open, returns to the toggle after close, and moves to main when the skip link is activated.
- Keyboard behavior works in both RTL and LTR, and visual checks pass at desktop and mobile widths.
- Any new JavaScript is small, dependency-free, and documented.

---

## APP-001-T07 — Add database-free unit and integration tests for layout and navigation

**Objective**  
Add automated coverage for visibility, active state, localization, minimal-shell isolation, and accessibility markup without any database connection.

**Dependencies**  
APP-001-T06.

**Scope**  
Test projects only. No production code changes unless a test reveals a defect.

**Expected files affected**  
- `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs` (verify/extend from T02)
- `tests/ClothingStoreERP.IntegrationTests/Layout/ApplicationLayoutIntegrationTests.cs` (create)

**Implementation requirements**  
1. Unit tests cover all T02 rules (anonymous, non-Admin, Admin, active action list, one active item). They live in `ClothingStoreERP.UnitTests`, which already references Web; do not change project files.
2. Add a database-free integration test host following `CatalogUiWebApplicationFactory`:
   - dead connection string on `127.0.0.1`;
   - ephemeral data protection;
   - fake header authentication scheme and role header;
   - in-memory fake `ICatalogUseCases` (same pattern as `RecordingCatalogUseCases`) so Catalog pages never call the application/database layer;
   - replace or configure `ApplicationDbContext` in the test host with a recording EF Core interceptor that logs every connection open and command execution and throws immediately. A dead connection string alone does not prove that no database access was attempted.
   - after each test, assert zero recorded database access attempts and only expected fake use-case calls.
3. Integration tests cover:
   - normal shell for Admin: `header`, sidebar `<nav>` with accessible name, Home and Catalog group with Products/Categories/Brands links, language switch POST form, Logout POST form, skip link targeting `#main-content`, `<main id="main-content" tabindex="-1">`, mobile toggle with `aria-controls="app-sidebar"` and initial `aria-expanded="false"`, close button.
   - non-Admin authenticated user: Home only, no Catalog group/links.
   - anonymous visitor on a normal-shell page: Login link, no sidebar, no Catalog/Home sidebar links.
   - active state and `aria-current="page"` for Home, Products (Index and a product detail/edit action), Categories, and Brands; exactly one active entry.
   - absence of links to `/Home/Privacy`, `/seed`, `/Home/Error`, and unimplemented module paths (for example `/Suppliers`, `/POS`, `/Inventory`, `/Reports`, `/Purchasing`).
   - Arabic response: `lang="ar-EG" dir="rtl"`, Arabic sidebar labels; English cookie request: `lang="en-US" dir="ltr"`, English sidebar labels.
   - minimal shell Login page: no sidebar/header/navbar, language switch still present, existing Login assertions still valid.
   - bootstrap stylesheet link remains before `site.css`.
4. Use HTML decoding for assertions on localized text, as existing tests do.
5. Do not add test packages.
6. Do not call SQL-backed fixture services or Identity POST actions in these tests. Use the fake authentication scheme and fake Catalog use cases only.

**Verification steps**  
- Build solution.
- Run unit tests.
- Run integration tests with SQL-backed suites excluded and connection environment variables unset.
- Confirm each test asserts zero database-access attempts from the recording interceptor, and that the run does not execute any SQL-backed test.

**Completion criteria**  
- All new tests pass.
- Every layout integration test proves zero database access attempts and uses only fake Catalog dependencies.
- Existing Catalog, Auth UI, and Localization integration tests that do not need SQL still pass.
- No SQL-backed test is executed.

---

## APP-001-T08 — Run regression verification and manual accessibility/responsive review

**Objective**  
Verify the full change set against the specification, existing tests, and manual checks, and update only this feature's task list.

**Dependencies**  
APP-001-T07.

**Scope**  
Verification and documentation update only. Fix defects only within approved APP-001 files if found.

**Expected files affected**  
- `docs/specs/APP-001-Application-Layout-Navigation/tasks.md` (modify checkboxes and notes only)

**Implementation requirements**  
1. Run the full solution build.
2. Run all unit tests.
3. Run database-free integration tests with SQL-gated suites excluded.
4. Manual review without a database at desktop and mobile widths in Arabic RTL and English LTR:
   - **Visual:** sidebar side (right in Arabic, left in English), active state, sticky header, spacing, wrapped header actions, no horizontal scroll, contrast for header/sidebar text and active state, Login and Initial setup minimal shell unchanged.
   - **Drawer accessibility:** open the drawer below `lg`; confirm `aria-expanded` is `"false"` initially, `"true"` when open, and `"false"` after closing by the close button, backdrop, `Escape`, and the toggle; confirm focus enters the drawer on open and returns to the toggle button after close.
   - **Skip link:** tab to the skip link, confirm it becomes visible, press Enter, and confirm keyboard focus moves to the `<main>` element.
   - **Keyboard-only pass in both RTL and LTR:** skip link, toggle, all sidebar links, language switch, login/logout, close button, with visible focus and logical order.
5. Update this `tasks.md` only with completed, verified tasks and record verification results.

**Verification steps / completion criteria**  
- Build and all applicable non-SQL tests pass; no SQL tests were run; the new layout integration tests assert zero database access attempts.
- Manual checklist has no blocking defects.
- `aria-expanded` sync, drawer focus enter/leave/return, skip-link focus movement, keyboard operation in RTL and LTR, and desktop/mobile visual checks are all verified.
- Only APP-001 files and this `tasks.md` are changed.
- Remaining risks or items that could not be verified are reported.
