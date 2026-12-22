# NourERP Dashboard Tasks

**Feature ID:** DASH-001  
**Spec:** [spec.md](./spec.md)  
**Plan:** [plan.md](./plan.md)

- [x] T01 — Analyze existing modules, entities, calculations, layout, localization, and test constraints.
- [x] T02 — Create DASH-001 SDD documentation (`spec.md`, `plan.md`, `tasks.md`).
- [x] T03 — Add Application Dashboard contracts, pure calculation helpers, and use cases.
- [x] T04 — Implement read-only `DashboardStore` and register services in DI.
- [x] T05 — Add complete `en-US` and `ar-EG` `SharedResource` keys with 1:1 parity.
- [x] T06 — Implement `DashboardViewModel`, update `HomeController`, build `Views/Home/Index.cshtml`, `dash-*` CSS, and `dashboard.js` chart interactivity.
- [x] T07 — Add unit tests and integration tests; update `ApplicationLayoutWebApplicationFactory` with no-DB fake.
- [x] T08 — Complete Final Verification & Readiness Review:
  - Browser visual QA across EN LTR, AR RTL, desktop (`1440×900`), tablet (`768×1024`), mobile (`390×844`), chart tooltip interaction, and empty states.
  - Fixed 4 defects found during QA: Arabic GL query-link `%E2%80%8F` RTL marks, desktop `Recent Activity` table horizontal clipping & RTL bidi punctuation, low-contrast Sales dot inside dark chart tooltip, and `Partial GL` / `Manual GL Only` inactive-module clarity + `(as of yyyy-MM-dd)` label.
  - Verified read-only `DashboardStore` EF Core queries against `ClothingStoreERP_Test` (exact match with independent `sqlcmd` SELECT queries; zero writes/migrations/seed).
  - Final Release build: `0 warnings, 0 errors`.
  - Regression tests: `97/97` unit tests passed; `48/48` integration tests passed (including `Dashboard`, `ApplicationLayout`, `LanguageSwitch`, `LanguageCookie`).
- [x] T09 — Update `tasks.md` with final verification status and present readiness report. **Status: Ready to Close.**
