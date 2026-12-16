# Application Layout and Navigation Implementation Plan

**Feature ID:** APP-001  
**Status:** Approved  
**Specification:** [APP-001 specification](spec.md)

## 1. Objective

Replace the current top navbar in the normal application shell with a persistent sidebar plus top header, using the existing ASP.NET Core MVC layout, Bootstrap 5.3.3 assets, shared localization resources, and authorization behavior.

The plan keeps the existing minimal shell for Login and Initial setup and adds navigation only for implemented, available features (Home and the Admin-only Catalog pages).

## 2. Existing Architecture and Constraints

### 2.1 Relevant current files

| Area | Current state |
| --- | --- |
| `Views/Shared/_Layout.cshtml` | Sets `lang`, `dir`, Bootstrap RTL/LTR CSS link, page title, minimal-shell flag. Normal shell has a top navbar (brand, language switch, Home, Admin Catalog link, Login/Logout) and footer. Minimal shell has a corner language switch and full-width main area. |
| `Views/_ViewStart.cshtml` / `_ViewImports.cshtml` | All views use `_Layout`; `SharedResource` and `IStringLocalizer` are imported. |
| `wwwroot/css/site.css` | ERP color variables, base layout, auth/minimal-shell styles, focus-visible outline, reduced-motion rule. |
| `wwwroot/js/site.js` | Password toggle only. Reads localized strings from `data-*` attributes on the script tag. |
| `wwwroot/lib/bootstrap` | Local Bootstrap 5.3.3 CSS (LTR + RTL) and JS bundle, including offcanvas components. |
| `Resources/SharedResource.resx`, `.ar-EG.resx`, `SharedResource.cs` | Shared resource keys and static properties; completeness test exists. |
| `Controllers/*` | `HomeController.Index` (`[Authorize]`), `CatalogController` (`[Authorize(Policy = "AdminOnly")]`), `AccountController` (Login/Logout/AccessDenied), `CultureController` (`POST /Culture/Switch`), `InitialSetupController` (`/seed`). |
| `Program.cs` | Registers MVC with global antiforgery validation, localization/culture cookie, `AdminOnly` policy, Identity cookie events. **No change needed.** |

### 2.2 Boundaries

- Follow `.github/copilot-instructions.md`: simple, readable code; no business logic in controllers; no new packages or projects; do not modify unrelated files.
- Do not change Domain, Application, or Infrastructure projects.
- Do not change `Program.cs`, authentication/authorization settings, cookies, sessions, or middleware order.
- Do not change existing feature views (Catalog, Login, Initial setup, Access Denied, Home, Error, Privacy). The shell wraps them.
- Do not start a database, add migrations, or run SQL tests.
- Preserve existing UI test contracts:
  - Login response must not contain a navbar and must keep the minimal shell.
  - Normal-shell Catalog page must still contain the localized Catalog link.
  - Bootstrap CSS must load before `site.css`.

## 3. Implementation Approach

### 3.1 Shell structure (normal mode)

```
<body>
  skip link
  <div class="app-shell">                       (CSS grid/flex, direction-aware)
    <partial _AppSidebar />                     <aside> + <nav>, persistent on lg+, offcanvas below lg
    <div class="app-shell-main">                (inline-start offset via logical CSS)
      <partial _AppHeader />                    <header> with toggle, brand, language switch, user action
      <main id="main-content" tabindex="-1">@RenderBody()</main>
      <footer>existing footer markup</footer>
    </div>
  </div>
</body>
```

- Use Bootstrap 5.3.3 responsive offcanvas for the sidebar:
  - One element with `class="offcanvas-lg offcanvas-start app-sidebar"` (Bootstrap's `offcanvas-start` maps to the inline-start side in both LTR and RTL builds).
  - Above `lg`, CSS makes it a static persistent column; below `lg`, Bootstrap offcanvas behavior handles the drawer, backdrop, and `Escape` (`data-bs-toggle="offcanvas"`, `data-bs-target="#app-sidebar"`).
  - The toggle markup sets `aria-expanded="false"` initially. Do not assume Bootstrap 5.3.3 updates `aria-expanded` on the trigger button. A small, dependency-free handler in `site.js` listens to the sidebar's Bootstrap Offcanvas lifecycle events (`show.bs.offcanvas` / `hidden.bs.offcanvas`, or equivalent) and sets the trigger's `aria-expanded` to `"true"` on open and `"false"` on close. This covers every close path: toggle, close button, backdrop, and `Escape`.
  - A close `<button type="button" data-bs-dismiss="offcanvas">` is shown below `lg` and hidden on desktop.
  - Verify focus moves into the drawer on open and returns to the toggle on close. If Bootstrap's behavior leaves focus elsewhere on any close path, add a minimal focus-return step in the same handler.
- Skip link focus:
  - The skip link targets `#main-content`.
  - The `<main>` element has `id="main-content"` and `tabindex="-1"` so it can receive programmatic focus.
  - Activating the skip link must move keyboard focus to the main element. If native fragment navigation does not reliably do this, add a minimal dependency-free click handler in `site.js` that calls `focus()` on the main element.
- Split markup into small partials to keep `_Layout.cshtml` readable:
  - `Views/Shared/_AppHeader.cshtml`
  - `Views/Shared/_AppSidebar.cshtml`
  - `Views/Shared/_LanguageSwitch.cshtml` (shared between normal and minimal shells; preserves the POST form, hidden `returnUrl`, `aria-current`, and existing resource keys)
- Keep the `MinimalShell` branch in `_Layout.cshtml` almost unchanged. Only the duplicated language-switch markup may be replaced with `_LanguageSwitch` partial if it renders the same form. Do not add a header/navbar/sidebar to the minimal shell.

### 3.2 Navigation model

Create one small, plain C# helper (no DI service, no generic abstraction) to keep role filtering and active-state rules out of Razor markup:

- `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs`
  - Simple records: `SidebarNavigationGroup` (label resource key, items) and `SidebarNavigationItem` (label resource key, controller, action, active match rule).
  - Static method that returns the visible groups for a `ClaimsPrincipal`:
    - Main: Home (all authenticated users).
    - Catalog: Products, Categories, Brands (only when `principal.IsInRole("Admin")`).
  - Static method that decides if an item is active from the current controller/action:
    - Home: `Home/Index`.
    - Products: `Catalog` with `Index`, `Details`, `CreateProduct`, `EditProduct`, `AddVariant`, `EditVariant`.
    - Categories: `Catalog/Categories`.
    - Brands: `Catalog/Brands`.
  - Store resource keys (strings) in the model, not English labels. The Razor partial calls `Localizer[key]`.

Using a plain helper keeps the item list testable in the existing unit test project without adding infrastructure.

Dependency check: `tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj` already has a `ProjectReference` to `src/ClothingStoreERP.Web/ClothingStoreERP.Web.csproj` (and existing unit tests, such as `SharedResourceTests`, already use Web types). The proposed unit test location is valid. Do not add or change any project reference.

### 3.3 Styling

All new shell styles go in `src/ClothingStoreERP.Web/wwwroot/css/site.css` because `_Layout.cshtml.css` is scoped and does not apply to partials or views.

- Use existing CSS variables (`--erp-navy`, `--erp-navy-soft`, `--erp-terracotta`, `--erp-ink`, `--erp-muted`, `--erp-canvas`, `--erp-line`).
- Layout uses CSS grid or flex with logical properties:
  - Desktop: sidebar width around `15rem`–`16rem`; `.app-shell` uses `grid-template-columns` with an inline-start column, or the main column gets `margin-inline-start`.
  - All spacing and dividers use `margin-inline`, `padding-inline`, `border-inline-end`.
  - Do not add physical `left`/`right` layout rules. Verify visual placement is right in RTL and left in LTR under `bootstrap.rtl.min.css` and `bootstrap.min.css`.
- Sidebar surface: navy background with light text and a soft active/hover item background that meets WCAG AA contrast; active item also has an inline-start accent bar and bold weight. Alternative light sidebar is allowed only if contrast and active state stay clear; pick one treatment in implementation and keep it consistent.
- Header: white surface, bottom border, sticky at top, flex row with brand, spacer, language switch, and user action; wraps cleanly at narrow widths.
- Preserve/generalize existing focus-visible outline rules to new shell controls.
- Keep existing `.container py-4`-based page content working inside the main region; do not change feature view markup. If the main region supplies width/padding, keep page content readable without double horizontal scrolling.
- Keep the existing `prefers-reduced-motion` rule effective for any new transitions.

### 3.4 Header actions and language switch

- Brand link: monogram + `Layout_Footer` text linking to Home (or `/` for anonymous).
- Mobile toggle: `<button type="button" class="btn ... d-lg-none" data-bs-toggle="offcanvas" data-bs-target="#app-sidebar" aria-controls="app-sidebar" aria-expanded="false" aria-label="@Localizer["Layout_ToggleNavigation"]">` (reuse existing key; add a dedicated key only if the wording needs to be clearer). The attribute starts as `"false"` and is updated by the lifecycle handler in section 3.6.
- Language switch: reuse existing resources and behavior. Do not change `CultureController`.
- Authenticated user: existing Logout POST form to `Account/Logout` with `Navigation_Logout`.
- Anonymous user: Login link to `Account/Login` with `Navigation_Login`.
- Keep antiforgery tokens on every POST form (global filter already applies).

### 3.5 Localization resources

Add only the needed keys to both resx files and `SharedResource.cs`:

- `Layout_SkipToContent` — e.g. English "Skip to main content", Arabic "انتقل إلى المحتوى الرئيسي".
- `Layout_CloseNavigation` — e.g. English "Close navigation", Arabic "إغلاق التنقل".
- Any additional toggle/accessibility label added during implementation must be added in both files with a property on `SharedResource`.

Reuse existing keys for Home, Catalog group/sub-items, language switch, login, logout, brand, main navigation label, and toggle. Do not rename existing keys.

### 3.6 JavaScript

- Prefer Bootstrap data attributes for drawer open/close.
- Add small, dependency-free code to `site.js` for the behaviors Bootstrap 5.3.3 does not guarantee:
  1. Keep the header toggle's `aria-expanded` in sync with the sidebar Offcanvas state. It starts at `"false"` in markup, becomes `"true"` when the drawer opens, and returns to `"false"` when the drawer closes by any path (including `Escape`, backdrop, and the close button).
  2. Ensure activating the skip link moves keyboard focus to `<main id="main-content" tabindex="-1">`. Use native anchor focus if it works reliably; otherwise add a minimal click handler that focuses the main element.
  3. Return focus to the toggle after the drawer closes if Bootstrap does not do so on every close path.
- Keep the existing `site.js` password-toggle behavior unchanged.
- Follow the existing localized `data-*` attribute pattern for any new JS text. Prefer no new resource keys if the handler needs no visible text.
- Do not add a JavaScript framework, package, or large script.

## 4. Files to Change

### Create

- `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs` — navigation groups, visibility, active-state matching.
- `src/ClothingStoreERP.Web/Views/Shared/_AppHeader.cshtml` — top header partial.
- `src/ClothingStoreERP.Web/Views/Shared/_AppSidebar.cshtml` — sidebar/offcanvas partial.
- `src/ClothingStoreERP.Web/Views/Shared/_LanguageSwitch.cshtml` — shared language switch form.
- `tests/ClothingStoreERP.UnitTests/Layout/SidebarNavigationTests.cs` — visibility and active-state unit tests (project already references Web; no project reference change).
- `tests/ClothingStoreERP.IntegrationTests/Layout/ApplicationLayoutIntegrationTests.cs` — database-free layout integration tests using the existing test-host conventions plus fake Catalog dependencies and a database-access guard.

### Modify

- `src/ClothingStoreERP.Web/Views/Shared/_Layout.cshtml` — normal-shell structure; minimal-shell untouched apart from optional language-switch partial reuse.
- `src/ClothingStoreERP.Web/wwwroot/css/site.css` — app shell, sidebar, header, active state, responsive styles.
- `src/ClothingStoreERP.Web/wwwroot/js/site.js` — small dependency-free `aria-expanded` sync, skip-link focus handling if needed, and focus return if needed.
- `src/ClothingStoreERP.Web/Resources/SharedResource.resx` — new neutral English keys.
- `src/ClothingStoreERP.Web/Resources/SharedResource.ar-EG.resx` — matching Arabic keys.
- `src/ClothingStoreERP.Web/Resources/SharedResource.cs` — matching properties.
- `docs/specs/APP-001-Application-Layout-Navigation/tasks.md` — mark tasks complete only after verified implementation.

### Not changed

- `Program.cs`, controllers, Domain/Application/Infrastructure, feature views, `CatalogViewModels.cs`, existing specs, vendor Bootstrap assets, and all project files (no project reference changes).

## 5. Implementation Phases

### Phase 1: Navigation model and resources

- Add `SidebarNavigation` helper with role-filtered groups and active-state matching.
- Add new localized keys to both resource files and `SharedResource.cs`.
- Add unit tests under `ClothingStoreERP.UnitTests/Layout/` using the existing reference to `ClothingStoreERP.Web`; do not change project files.
- Rely on the existing resource completeness test.

**Verification:** build Web and unit-test projects; run focused unit tests and `SharedResourceTests`.

### Phase 2: Shell partials and markup integration

- Add `_LanguageSwitch.cshtml` and use it in both normal and minimal shells with identical form behavior.
- Add `_AppHeader.cshtml` and `_AppSidebar.cshtml`.
- Rebuild the normal-shell section of `_Layout.cshtml` with the app shell wrapper, skip link, header, sidebar, main target, and existing footer.
- Keep `MinimalShell` output free of navbar/header/sidebar.

**Verification:** build; render normal pages and Login/Initial setup in a database-free test host; check HTML landmarks and links.

### Phase 3: Styles, RTL/LTR, and responsive behavior

- Add shell CSS to `site.css` using logical properties and existing tokens.
- Apply desktop persistent sidebar, active state styling, sticky header, and responsive off-canvas behavior.
- Add the small `site.js` enhancement for `aria-expanded` sync and skip-link focus handling if needed.
- Check both cultures and small/medium/large widths.

**Verification:** manual responsive/RTL/LTR review in the running Web app; no database needed for static shell checks, and existing database-free integration tests must stay green. Verify `aria-expanded` changes on open/close, focus moves into and out of the drawer, focus returns to the toggle, and the skip link moves focus to main in both RTL and LTR.

### Phase 4: Integration tests and regression

**Test-host isolation (no database access):**

- Follow the existing `CatalogUiWebApplicationFactory` conventions: an in-memory configuration with a dead connection string, ephemeral data protection, and a fake header authentication scheme with role header.
- Replace `ICatalogUseCases` with an in-memory fake (the existing `RecordingCatalogUseCases` pattern). Catalog pages render from fake data and never call EF Core or SQL Server. Tests assert which fake methods were called and with what criteria when relevant.
- A dead connection string is not proof that no database access occurred. Remove or replace the default `ApplicationDbContext` registration with a test registration for the same context that has a recording EF Core interceptor (`DbConnectionInterceptor` / `DbCommandInterceptor`) attached. The interceptor records every connection open and command execution and throws immediately if one is attempted. Each test asserts that the recorded attempt count is zero.
- Do not use `IAuthenticationWorkflow` POST actions or any SQL-fixture service in these tests. Identity cookie validation is bypassed by the fake authentication scheme; no Identity user query runs.
- Keep SQL-backed integration suites excluded by test filter with `--no-build` and unset the SQL connection environment variables. These tests must not run or write SQL fixtures.

**Coverage:**

- Anonymous user sees Login and no sidebar.
- Non-Admin authenticated user sees Home only; no Catalog group.
- Admin sees Home plus Products, Categories, Brands.
- No links to `/Home/Privacy`, `/seed`, `/Home/Error`, or unimplemented module paths.
- Active item and `aria-current="page"` on Home, Products, Categories, Brands (including product detail/edit actions under Products).
- Language switch and Logout/Login forms preserve POST/antiforgery behavior.
- Arabic renders `lang="ar-EG" dir="rtl"` with the sidebar markup; English renders `lang="en-US" dir="ltr"`.
- Skip link, `main` with `id="main-content"` and `tabindex="-1"`, toggle `aria-controls`, initial `aria-expanded="false"`, sidebar navigation landmark, and close button exist with localized accessible names.
- Minimal shell (Login) has no sidebar/header and keeps the language switch.
- After each test, assert zero database access attempts from the recording interceptor and expected fake use-case calls only.

- Run solution build, unit tests, and database-free integration tests. Do not run SQL-backed tests.
- Perform manual keyboard, responsive, and RTL/LTR checks on the running app without touching a database: `aria-expanded` sync, focus entering and leaving the drawer, focus returning to the toggle, skip-link focus, keyboard operation in both directions, and visual checks at desktop and mobile widths.

## 6. Verification Commands

- `dotnet build ClothingStoreERP.sln`
- Unit tests: `dotnet test tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj --no-build --nologo`
- Database-free integration tests: run `tests/ClothingStoreERP.IntegrationTests/ClothingStoreERP.IntegrationTests.csproj` with the SQL-backed suites excluded and connection-string environment variables unset (same approach used for CAT-001 verification).
- Do not run `CatalogPersistenceSqlTests`, `AuthenticationWorkflowSecuritySqlTests`, `AuthenticationWorkflowTests`, or `InitialAdminProvisioningTests` without explicit database-target approval.

## 7. Risks and Mitigations

| Risk | Mitigation |
| --- | --- |
| Offcanvas `offcanvas-start` appears on the wrong side in RTL | Verify with the RTL Bootstrap CSS; rely on logical classes and test rendered markup/visuals in both cultures. |
| Sticky header or fixed sidebar breaks page width or causes double scrollbars | Use a simple grid/flex shell; test with existing Catalog tables and forms at multiple widths. |
| Existing Catalog/Auth UI tests assert specific markup | Keep existing link text, Bootstrap-before-site.css order, and minimal-shell absence of navbar. Run those suites. |
| Active-state logic misses a Catalog action | Cover the explicit product action list in unit tests and integration tests. |
| Duplicate language switch markup drifts | Extract one partial used by both shells; keep existing resource keys and hidden fields. |
| New Arabic key missing | Add keys to both resx files and rely on `SharedResourceTests` completeness check. |
| Toggle `aria-expanded` stays `false` or stale when Bootstrap does not update it | Set `aria-expanded="false"` in markup; sync it from Bootstrap Offcanvas lifecycle events in `site.js`; verify in tests and manual checks for every close path. |
| Skip link only scrolls and does not move focus | Give `<main>` `tabindex="-1"`; add a minimal `site.js` focus handler if native behavior is unreliable; verify keyboard focus moves to main. |
| Dead connection string hides accidental database use | Replace Catalog dependencies with in-memory fakes; attach a recording DB interceptor that throws on any attempt and assert zero attempts. |
