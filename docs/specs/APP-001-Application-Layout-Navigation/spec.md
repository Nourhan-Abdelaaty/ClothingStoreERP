# Application Layout and Navigation Specification

**Feature ID:** APP-001  
**Status:** Approved  
**Module:** Web Application / Shared UI  
**Dependencies:** LOC-001 Application Localization (implemented), AUTH-003 Login and Logout UI, CAT-001 Product Catalog  
**Authority:** This specification defines the approved layout direction (sidebar plus top header) and the navigation rules for implemented features. It does not authorize implementation, source changes, package changes, migrations, or database actions.

## 1. Objective

Provide one consistent application shell for the Clothing Store ERP. The shell gives authenticated users a persistent sidebar for main navigation and a top header for application identity, language selection, and user actions.

The shell must:

- Group the existing implemented pages in a clear navigation structure.
- Show only links to implemented and available pages.
- Support Arabic (`ar-EG`, RTL) and English (`en-US`, LTR) with the sidebar on the right in Arabic and on the left in English.
- Work on desktop and small screens.
- Preserve all existing authentication, authorization, localization, routing, and page behavior.

## 2. Existing Application Inventory

This inventory comes from the current source code and existing specifications. A specification or plan alone does not make a feature available.

| Page or feature | Route / entry point | Current evidence | Classification | In navigation |
| --- | --- | --- | --- | --- |
| Login | `GET/POST /Account/Login` | `AccountController`, `Views/Account/Login.cshtml`, minimal shell; AUTH-003 T01–T03 and T05 completed | Implemented and ready | No sidebar. Existing header-less minimal shell stays. Existing anonymous header link stays. |
| Logout | `POST /Account/Logout` | `AccountController.Logout`; post-logout redirect to Login; AUTH-003 T04 and security verification tasks remain open in `AUTH-003/tasks.md` | Partially verified (implemented in code; formal AUTH-003 verification incomplete) | Keep the existing Logout action in the top header. Do not change its behavior. |
| Home | `GET /` (`Home/Index`) | `HomeController.Index` with `[Authorize]`, `Views/Home/Index.cshtml` | Implemented and ready | Yes — Main group, visible to authenticated users |
| Product Catalog search and product pages | `/Catalog`, `/Catalog/Details/{id}`, `/Catalog/CreateProduct`, `/Catalog/EditProduct/{id}` | `CatalogController`, `Views/Catalog/*`; CAT-001 Task 5 (MVC/UI) completed; CAT-001 Task 6 (database-backed acceptance) pending | MVC/UI implemented; CAT-001 acceptance not complete | Yes — Catalog group, Admin only. Inclusion covers the implemented MVC pages only and does not imply that CAT-001 is fully accepted. |
| Catalog Categories | `/Catalog/Categories` | `CatalogController.Categories`, `CreateCategory`, `RenameCategory`, `Views/Catalog/Categories.cshtml`; CAT-001 Task 5 completed; Task 6 pending | MVC/UI implemented; CAT-001 acceptance not complete | Yes — Catalog group, Admin only; same CAT-001 acceptance caveat applies. |
| Catalog Brands | `/Catalog/Brands` | `CatalogController.Brands`, `CreateBrand`, `Views/Catalog/Brands.cshtml`; CAT-001 Task 5 completed; Task 6 pending | MVC/UI implemented; CAT-001 acceptance not complete | Yes — Catalog group, Admin only; same CAT-001 acceptance caveat applies. |
| Variant maintenance | `/Catalog/AddVariant`, `/Catalog/EditVariant`, activate/deactivate variant POSTs | `CatalogController`, `Views/Catalog/AddVariant.cshtml`, `EditVariant.cshtml`; CAT-001 Task 5 completed; Task 6 pending | MVC/UI implemented; CAT-001 acceptance not complete | Reached from product details. No separate sidebar entry. |
| Access Denied | `/Account/AccessDenied` | `AccountController.AccessDenied`, `Views/Account/AccessDenied.cshtml`; HTTP 403 | Implemented and ready | No navigation entry. Status page. |
| Initial setup | `/seed` | `InitialSetupController`, session token middleware; AUTH-002 | Implemented and ready | No. AUTH-003 and AUTH-002 decisions forbid linking it from application navigation. |
| Error page | `/Home/Error` | `HomeController.Error`, `Views/Shared/Error.cshtml` | Implemented technical page | No. |
| Privacy | `/Home/Privacy` | `HomeController.Privacy` (`[AllowAnonymous]`), template placeholder text | Implemented placeholder, not an ERP module | No. Do not add it to navigation. Keep the route as-is. |
| Suppliers | Not present | Planned in `docs/PROJECT_REQUIREMENTS.md` only | Planned / not implemented | No |
| Purchasing | Not present | Planned in `docs/PROJECT_REQUIREMENTS.md` only | Planned / not implemented | No |
| Inventory | Not present | Planned in `docs/PROJECT_REQUIREMENTS.md` only | Planned / not implemented | No |
| Point of Sale | Not present | Planned in `docs/PROJECT_REQUIREMENTS.md` only | Planned / not implemented | No |
| Reports | Not present | Planned in `docs/PROJECT_REQUIREMENTS.md` only | Planned / not implemented | No |
| Users, roles, settings, audit, dashboard | Not present | No code, no spec | Planned or undefined | No |
| Attribute management | Not present | Explicitly out of scope in CAT-001 | Not planned for now | No |

Note: The Catalog MVC pages are implemented and routed, so this feature includes them in navigation. CAT-001 is not fully accepted until CAT-001 Task 6 (database-backed acceptance) is completed and approved. APP-001 navigation inclusion does not change, approve, or close any CAT-001 task.

## 3. Scope

### 3.1 In scope

- Replace the current top navigation bar in the normal shell with a sidebar plus top header layout.
- Keep the existing minimal shell for Login and Initial setup pages.
- Add a navigation structure for the implemented features in section 2.
- Highlight the active navigation entry.
- Provide Arabic RTL and English LTR layout behavior.
- Provide responsive sidebar behavior for smaller screens.
- Localize all new user-facing text in `ar-EG` and `en-US`.
- Keep `AdminOnly` and authentication behavior unchanged.
- Add automated tests for the new shell and navigation behavior.

### 3.2 Out of scope

- New business features, modules, pages, or placeholder "coming soon" screens.
- Navigation links to unfinished features listed in `docs/PROJECT_REQUIREMENTS.md`.
- Visual redesign of individual feature pages such as Catalog, Login, Access Denied, or Initial setup.
- Changes to authentication, identity, cookie, session, lockout, antiforgery, or authorization policy behavior.
- New permission policies or roles. Reuse the existing `AdminOnly` policy and `Admin` role checks.
- A new CSS framework, icon library, JavaScript framework, UI library, project, or NuGet package.
- A user profile menu, notifications, global search, breadcrumbs, dashboard widgets, theme switching, or dark mode.
- Changing business data, controllers, Domain/Application/Infrastructure code, or database schema.
- Changing localized resource keys that existing pages already use.

## 4. Layout Requirements

### 4.1 Normal application shell

The normal shell applies to all pages that do not set `ViewData["MinimalShell"] = true`.

It has four regions:

1. **Top header** across the top of the viewport.
2. **Sidebar** for main application navigation, at the inline-start side of the screen.
3. **Main content area** that renders the page body.
4. **Footer** with the existing localized application name and copyright year.

Layout rules:

- On desktop, the sidebar is persistent and the top header stays visible while the page scrolls or at the top of the viewport.
- The main region keeps a consistent content width, padding, and readable line length.
- Existing `.container` usage inside feature pages must not break or cause nested horizontal scrolling.
- The shell uses the existing ERP visual tokens in `wwwroot/css/site.css` (`--erp-navy`, `--erp-navy-soft`, `--erp-terracotta`, `--erp-ink`, `--erp-muted`, `--erp-canvas`, `--erp-line`).
- The existing typography stack and focus-visible outline style remain in force.

### 4.2 Minimal shell

Login and Initial setup pages set `MinimalShell = true`. They must continue to render without the sidebar, top header, or normal footer:

- The existing corner language switch remains available.
- No successful login or setup page markup changes are required.
- The existing authentication UI test that asserts the Login response does not contain `navbar` must continue to pass.

## 5. Navigation Structure and Grouping

The navigation includes only implemented features from section 2.

### 5.1 Groups and entries

**Main group**

- Home → `/` (`Home/Index`), visible to authenticated users.

**Catalog group** (visible only to authenticated users in the `Admin` role)

- Products (Catalog) → `/Catalog` (`Catalog/Index`). Keep the existing `Navigation_Catalog` label for this entry so the existing Catalog navigation test stays valid.
- Categories → `/Catalog/Categories` (`Catalog/Categories`)
- Brands → `/Catalog/Brands` (`Catalog/Brands`)

The group label is localized (for example "Catalog" / "الكتالوج"). Group labels are not links.

### 5.2 Entry rules

- Sidebar entries use MVC tag helpers or equivalent route generation. Do not hard-code paths where tag helpers apply.
- Use the existing application name resource (`Layout_Footer`) for the brand label. Do not rename the product.
- Do not add entries for Privacy, `/seed`, Error, Access Denied, or any planned module.
- Do not show disabled or placeholder entries for future modules.
- Do not add a sub-entry for each product action (Details, Edit, Add Variant). Those pages belong to the Products entry for active-state purposes.
- If no visible group or entry exists for the current user, the sidebar still shows the Main group for authenticated users. Anonymous visitors on normal-shell pages do not see a sidebar.

## 6. Sidebar Behavior and Organization

- The sidebar appears only in the normal shell and only for authenticated users.
- It displays groups in a clear order: Main first, then Catalog.
- Each entry shows a localized text label. If an icon is shown, it is decorative (`aria-hidden="true"`), has no text substitute requirement, and uses inline SVG or text. No icon package is added.
- The sidebar is a `<nav>` landmark with an accessible name from the existing `Layout_MainNavigation` resource.
- On desktop, the sidebar is full height below or beside the header, uses the navy or light surface treatment defined in the plan, and shows a visible active state.
- The sidebar does not scroll independently unless content exceeds the viewport height. If it does, it scrolls without hiding the header or blocking keyboard focus.

## 7. Top Header Responsibilities

The top header appears in the normal shell only. It contains:

1. **Mobile navigation toggle** — shown only on small screens for authenticated users. It opens and closes the sidebar drawer. It has a localized accessible name, `aria-controls` pointing to the sidebar, and an `aria-expanded` value that matches the actual drawer state.
   - The markup sets `aria-expanded="false"` initially.
   - `aria-expanded` becomes `"true"` when the sidebar opens and returns to `"false"` when it closes, by any close path (toggle, close button, backdrop, or `Escape`).
   - Do not assume Bootstrap 5.3.3 updates `aria-expanded` on the trigger button. Keep it synchronized with Bootstrap Offcanvas lifecycle events (`show`/`shown` and `hide`/`hidden`) with a small, dependency-free JavaScript enhancement in `site.js` if needed.
2. **Application identity** — the brand label and monogram style consistent with the existing login brand, linking to `Home/Index`. The link has a clear accessible name.
3. **Language switch** — the existing `Culture/Switch` POST form with the existing `returnUrl`, `culture` values, `aria-current`, and resource keys. It must be available in both the normal and minimal shells. Extract it to one shared partial if this avoids duplicated markup, with no behavior change.
4. **User actions**:
   - Authenticated user: the existing Logout POST form (`Account/Logout`) with localized label and antiforgery protection.
   - Anonymous user: the existing Login link (`Account/Login`) with localized label.

The header does not show account details, a profile menu, notifications, or global search. The current layout does not show the signed-in user name; keep it that way unless a separate approved requirement adds it.

## 8. Active Navigation State

- The active entry matches the current controller and action, not only the URL string.
- **Home** is active on `Home/Index`.
- **Products** is active on `Catalog/Index`, `Catalog/Details`, `Catalog/CreateProduct`, `Catalog/EditProduct`, `Catalog/AddVariant`, and `Catalog/EditVariant`.
- **Categories** is active on `Catalog/Categories`.
- **Brands** is active on `Catalog/Brands`.
- When a Catalog page is open, the Catalog group also shows a visually distinct current/expanded state.
- The active entry has a visual indicator that does not rely on color alone (for example a border, background, and bold weight) and sets `aria-current="page"`.
- Only one entry has `aria-current="page"`.
- An active entry remains visibly readable in normal, hover, focus-visible, and active states in both directions.

## 9. Arabic RTL and English LTR Behavior

- The existing culture resolution stays unchanged: `ar-EG` is the default, `en-US` is the other supported culture, and the language cookie controls the culture.
- `<html lang>` and `<html dir>` continue to be `ar-EG` / `rtl` or `en-US` / `ltr`.
- The sidebar is on the **right** in Arabic RTL mode and on the **left** in English LTR mode. Use CSS logical properties and the existing Bootstrap RTL/LTR stylesheet selection instead of separate hard-coded left/right rules.
- Margins, padding, borders, and borders between the sidebar and content use logical properties (`margin-inline-start`, `padding-inline`, `border-inline-end`, `inset-inline-start`) where supported.
- Direction-sensitive controls (for example a drawer close icon or arrow) mirror correctly in RTL. Fixed symbols such as the brand monogram stay unchanged.
- Business values such as SKUs, barcodes, prices, and EGP currency labels keep their existing rendering behavior. Do not reverse or reorder identifiers.
- All shell labels, accessible names, and toggle labels come from `SharedResource` in both cultures.
- The existing Bootstrap 5.3.3 files are used as-is. No Bootstrap upgrade or new assets are added.

## 10. Responsive Behavior

- Use the existing Bootstrap 5.3.3 responsive utilities and JavaScript bundle. No new JavaScript framework is added.
- **Desktop (992px and wider, Bootstrap `lg`):** the sidebar is persistent and visible; the mobile toggle is hidden; content is offset from the inline-start edge.
- **Below 992px:** the sidebar is hidden by default and opens as an off-canvas drawer from the inline-start side. The header shows the mobile toggle.
- The drawer has:
  - a localized close control,
  - a backdrop that closes the drawer when clicked,
  - `Escape` key support to close it,
  - focus that moves into the drawer when it opens and returns to the toggle button when it closes by any path,
  - `aria-expanded` on the toggle kept in sync with the actual drawer state (section 7),
  - a visible accessible name for navigation.
- Bootstrap handles the basic off-canvas show/hide behavior. The `aria-expanded` sync on the trigger is required behavior even if Bootstrap does not provide it, and is added with minimal dependency-free JavaScript in `site.js`.
- Content must remain usable at small widths (down to 320px) with no horizontal page scrolling caused by the shell. Tables inside feature pages continue to use their existing `.table-responsive` wrappers.
- The header actions (language switch and user action) stay usable at small widths. They may wrap or move to a second header row if needed, but must not be clipped or hidden without an accessible alternative.

## 11. Authentication and Role-Based Visibility

- The shell must not change authentication or authorization behavior:
  - `HomeController.Index` and `CatalogController` keep their existing authorization attributes and `AdminOnly` policy.
  - Login and Logout behavior, redirect URLs, HTTP status codes, antiforgery protection, cookie settings, and active-account checks stay unchanged.
- Sidebar and navigation visibility:
  - Anonymous visitor: no sidebar. The header shows Login.
  - Authenticated user without the `Admin` role: Main group only (Home). Header shows Logout.
  - Authenticated user in the `Admin` role: Main group and Catalog group. Header shows Logout.
- Navigation visibility is a display convenience only. Server-side authorization on each endpoint remains the source of truth. Hiding a link must not be used as an access-control mechanism.
- Role checks in the view use the same `User.IsInRole("Admin")` convention as the current `_Layout.cshtml`.
- The minimal-shell Login and Initial setup pages must not show application navigation.

## 12. Accessibility Requirements

- Use semantic landmarks: `<header>`, `<nav>` with an accessible name, `<main>` with an id target and `tabindex="-1"`, and `<footer>`.
- Add a localized "Skip to main content" link as the first focusable element in the normal shell. It points to the main content id and is visible on keyboard focus.
- Activating the skip link must move keyboard focus to the `<main>` element itself, not only scroll the page. The main element is programmatically focusable (`tabindex="-1"`). If native fragment navigation does not reliably move focus in the supported browsers, add a minimal dependency-free handler to focus the main element.
- The sidebar toggle and close controls are real `<button type="button">` elements with localized accessible names. The toggle starts with `aria-expanded="false"`, exposes `aria-controls`, and updates `aria-expanded` to `"true"` when the drawer opens and back to `"false"` when it closes.
- Active navigation uses `aria-current="page"` and does not rely on color alone.
- All links, buttons, the language switch, and the logout form are reachable and operable by keyboard in a logical tab order in both RTL and LTR.
- Existing focus-visible outlines stay visible on all new controls; do not remove outlines.
- Decorative icons are hidden from assistive technology. Meaningful icons have localized accessible names.
- The layout must meet WCAG 2.2 Level AA color contrast for text, links, active items, and controls in both cultures.
- Respect the existing `prefers-reduced-motion` rule; any new transition must be short and non-essential.
- Heading hierarchy and page titles of existing views stay unchanged unless the layout integration requires a wrapper. Do not add extra visible headings to feature pages.

## 13. Localization Requirements

- All new shell text uses the existing shared resources: `SharedResource.resx`, `SharedResource.ar-EG.resx`, and properties on `SharedResource.cs`.
- Reuse existing keys where the meaning matches: `Layout_Footer`, `Layout_MainNavigation`, `Layout_ToggleNavigation`, `Navigation_Home`, `Navigation_Catalog`, `Navigation_Login`, `Navigation_Logout`, `Language_SwitchLabel`, `Language_Arabic`, `Language_English`, `Catalog_Title`, `Catalog_ProductsTitle`, `Catalog_CategoriesTitle`, `Catalog_BrandsTitle`, and `Common_CurrencyEGP`.
- New keys are needed at least for the skip link and the sidebar close control, with any other new accessible labels added in both resource files.
- Every new English key must have a matching Arabic key with a non-empty value. The existing `SharedResourceTests` completeness test must pass.
- No hard-coded user-facing text is added to Razor views or JavaScript.
- Existing resource keys and values are not renamed or changed unless a missing translation blocks this feature.
- Arabic labels must render correctly in RTL and must not be truncated in the sidebar at desktop width.

## 14. Existing Conventions and Constraints

- **Stack:** ASP.NET Core MVC, Razor views, Bootstrap 5.3.3 files under `wwwroot/lib/bootstrap`, jQuery, jQuery Validation, and local `site.css` / `site.js`. No CDN references.
- **Layout:** One shared `_Layout.cshtml` with `_ViewStart.cshtml` setting `_Layout` and `_ViewImports.cshtml` importing `SharedResource`. `MinimalShell` is driven by `ViewData["MinimalShell"]`.
- **Styles:** `site.css` holds `--erp-*` variables, auth styles, and focus-visible styles; `_Layout.cshtml.css` holds small scoped layout rules. New shell styles belong in `site.css` because partials and views are not covered by scoped CSS rules from the layout file.
- **JavaScript:** `site.js` contains small, dependency-free progressive enhancement code and reads localized strings from `data-*` attributes on the script tag. Prefer Bootstrap data attributes for the drawer. Add only small, dependency-free enhancements where Bootstrap does not provide required behavior: `aria-expanded` synchronization with Offcanvas lifecycle events, and skip-link focus movement if native behavior is not reliable.
- **Localization:** `IStringLocalizer<SharedResource>` is injected in views; culture resolution uses the language cookie provider and defaults to `ar-EG`; Bootstrap RTL/LTR stylesheet selection already exists in `_Layout.cshtml`.
- **Authorization:** `AdminOnly` policy requires authentication and the `Admin` role. `CatalogController` has `[Authorize(Policy = "AdminOnly")]`. `HomeController.Index` has `[Authorize]`.
- **Antiforgery:** Global `AutoValidateAntiforgeryTokenAttribute` is registered. Logout and language switch forms already rely on it; keep the forms as POST forms with tokens.
- **Catalog group visibility:** Catalog routes are Admin-only. Non-Admin accounts cannot sign in under current AUTH-003 rules, but navigation still filters by the `Admin` role.
- **Existing UI tests:** `CatalogUiIntegrationTests` asserts the Catalog navigation link is present with localized text (`>الكتالوج</a>` / `>Catalog</a>`); `AuthenticationWorkflowUiTests` asserts the Login page has no `navbar` and that `bootstrap` CSS loads before `site.css`; `LanguageSwitchIntegrationTests` expects the language switch POST form and token. The new shell must keep these tests passing.
- **No database:** This feature is UI-only and must not use or change database state. Tests use database-free hosts following `CatalogUiWebApplicationFactory`: a dead connection string, ephemeral data protection, a fake header authentication scheme, and a fake `ICatalogUseCases` for Catalog pages. A dead connection string alone is not proof that no database access occurred. The test host must also record and block database access attempts, and tests must assert that zero attempts occurred.

## 15. Non-Goals and Explicit Boundaries

- No new business modules, pages, or routes.
- No changes to feature page content, forms, or business logic.
- No new packages, projects, build steps, or asset pipelines.
- No changes to `Program.cs`, Identity configuration, cookie events, middleware order, rate limits, or the `AdminOnly` policy.
- No changes to Login, Initial setup, Access Denied, or Privacy behavior or markup beyond what the shared layout partial extraction requires.
- No changes to CAT-001, AUTH-*, or LOC-001 specifications.
- No database migrations or database connections.
- No client-side persistence of sidebar open/collapsed state.

## 16. Acceptance Criteria

The feature is accepted when:

- Normal-shell pages render a top header, a persistent sidebar on desktop, a main content region, and the existing footer.
- Login and Initial setup pages keep the minimal shell without sidebar or normal header.
- The sidebar shows Home under Main for authenticated users, and Products, Categories, and Brands under Catalog only for Admin users.
- No navigation entry exists for Privacy, `/seed`, Error, Access Denied, or unimplemented modules.
- Exactly one navigation entry is marked active with `aria-current="page"` on Home and each Catalog page, following the rules in section 8.
- In Arabic (`ar-EG`, RTL), the sidebar is on the right; in English (`en-US`, LTR), it is on the left.
- Below the desktop breakpoint, the sidebar opens as an accessible off-canvas drawer from the inline-start side via the header toggle and closes with its close control, backdrop, or `Escape`.
- The top header contains the brand link, language switch (existing behavior and cookie), and Login link for anonymous visitors or Logout POST for authenticated users.
- The mobile toggle starts with `aria-expanded="false"`; it becomes `"true"` when the drawer opens and returns to `"false"` when the drawer closes by any path.
- A keyboard user can activate the skip link and move focus to the `<main>` element, reach and operate all navigation and header controls, and see visible focus.
- Opening the drawer moves focus into it; closing the drawer returns focus to the toggle button.
- All new text has complete Arabic and English resources; the resource completeness test passes.
- Existing authentication, authorization, localization, antiforgery, and Catalog behavior do not change. Catalog navigation inclusion does not mark CAT-001 Task 6 complete.
- The solution builds, existing unit and database-free integration tests pass, and new unit/integration tests cover navigation visibility, active state, localized RTL/LTR shell rendering, minimal-shell isolation, responsive drawer markup, `aria-expanded` attributes, and skip-link target focusability.
- Integration tests replace Catalog application dependencies with in-memory fakes and prove that no database connection or command was attempted.
- No application source code outside the approved implementation files is changed, and no database or migration work is performed.

## 17. Assumptions and Open Questions

### Assumptions

- The agreed layout direction (sidebar plus top header) is the visual target. Exact spacing, sidebar width, and colors are implementation details that use the existing `--erp-*` tokens.
- The desktop breakpoint is Bootstrap's `lg` breakpoint (992px), matching the current `navbar-expand-lg` convention.
- The Catalog group uses three sub-entries (Products, Categories, Brands) because all three pages are implemented, routed, and Admin-only.
- The language switch markup may be moved into a shared partial to avoid duplication between the normal and minimal shells, provided its POST form, hidden `returnUrl`, `aria-current`, and resource keys stay the same.
- Existing layouts must not expose new data such as a user name or account details.
- `ClothingStoreERP.UnitTests` already references `ClothingStoreERP.Web`. Unit tests for `SidebarNavigation` can use that existing reference; no project reference change is needed.

### Open questions

None blocking. Any later request to add navigation entries for new modules must come with an implemented and routed page and a separate approved change to this specification.
