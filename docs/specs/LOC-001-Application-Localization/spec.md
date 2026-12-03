# Application Localization Specification

**Feature ID:** LOC-001  
**Status:** Proposed — specification approval required  
**Module:** Web Application / Shared UI

## 1. Objective

Provide a consistent Arabic and English user interface for the Clothing Store ERP while preserving authentication, authorization, routing, and business data behavior.

The supported UI cultures are:

- `ar-EG` — Egyptian Arabic
- `en-US` — English (United States)

## 2. Scope

### In scope

- Application-wide language selection and persistence.
- Automatic document and layout direction for Arabic and English.
- Localization of all user-facing text.
- Shared resource files for labels, navigation, pages, forms, validation messages, notifications, and errors.
- Arabic first-time experience and accessible user-controlled switching.
- Compatibility with existing authentication and authorization behavior.
- Localization testing and accessibility expectations.

### Out of scope

- Automatic translation or modification of business data stored in the database.
- Translation of user-entered names, descriptions, SKUs, barcodes, prices, notes, or identifiers.
- Adding business languages beyond `ar-EG` and `en-US` in this feature.
- Changing authentication policies, authorization policies, routing, post-login destinations, or post-logout destinations.
- Transliteration or changing the written form of person names, product names, brands, or addresses.
- Multi-language database storage or localized copies of business records.

## 3. Confirmed language decisions

- `ar-EG` is the default culture for a first-time visitor who has no valid language preference cookie.
- The user's browser or `Accept-Language` preference does not override the approved first-time default.
- The application supports switching between exactly `ar-EG` and `en-US`.
- A user-controlled switch may be used while anonymous or authenticated.
- The selected culture is preserved through page navigation and across sessions by a cookie.
- If the cookie is missing, invalid, or refers to an unsupported culture, the application uses `ar-EG`.
- Switching languages changes the UI culture only and does not start or end an authentication session.
- Switching languages must not alter the URL's authorization behavior or invalidate the user's current login, permissions, or access.

## 4. Functional requirements

### FR-1: Culture selection

- The application must recognize only `ar-EG` and `en-US` as supported UI cultures.
- First-time visitors with no valid preference cookie must receive `ar-EG`.
- `CurrentUICulture` controls resource lookup and translated UI text only.
- `CurrentCulture` controls culture-sensitive formatting such as dates and numbers. It must not be used as a trigger to translate business data or change the application's currency.
- When English is active, UI resources and English text may use `en-US`, but business currency remains EGP. The application must not derive or switch the business currency to USD or any other currency.
- The active culture pair must determine translated resources, culture formatting, HTML language, and document direction.
- A direct request containing an unsupported culture must not change the user preference or fall back silently to an application language other than `ar-EG`.

### FR-2: User-controlled language switching

- A visible language switch must be available consistently across the application, including authentication and minimal-shell pages.
- The switch must clearly identify both choices, for example: `العربية` and `English`.
- The switch must expose the current selection and indicate the action in an accessible, keyboard-operable manner.
- Language preference changes must use a state-changing POST request and must be protected by the application's existing MVC antiforgery validation; a GET request must not change the preference.
- After a valid switch request, the application must return to the current page or a safe equivalent destination when possible, without changing authentication state or introducing open redirects.
- The return destination must be validated as a local URL using the existing MVC local-URL rules. External, protocol-relative, malformed, or otherwise untrusted destinations must be rejected and replaced by a safe local destination or the application's approved default page.
- The selected culture must take effect for the complete response immediately, including translated text, metadata, validation, and layout direction.

### FR-3: Cookie persistence

- The language preference must be stored in a dedicated language/culture cookie.
- The cookie must contain only a supported culture value: `ar-EG` or `en-US`.
- The server must validate the cookie value before accepting it. Missing, malformed, unsupported, or duplicate language preferences must resolve to `ar-EG` rather than any browser or request header culture.
- The preference must persist across browser sessions and page navigations until replaced or cleared, using an explicit persistent cookie lifetime/expiry.
- The language cookie must use `HttpOnly`, HTTPS-compatible `Secure` behavior, and an explicitly selected appropriate `SameSite` policy; `SameSite=Strict` is preferred, or `Lax` if same-site application navigation requires it.
- Clearing or deleting the language cookie must restore `ar-EG` for the next request.
- The language cookie must not be used as an authentication mechanism or authorization claim.
- Authentication cookies and language cookies must remain independent, with separate names and lifecycles.
- Client-side JavaScript must not read or write the language cookie; culture selection and persistence must be handled by the server and normal cookie/browser behavior.

### FR-4: Bootstrap RTL/LTR layout

- The project currently uses Bootstrap 5.3.3 and must continue using that version; implementation must support both directions without a Bootstrap upgrade or package change.
- `ar-EG` must set the document language to `ar-EG`, text direction to RTL, and use the existing Bootstrap 5.3.3 RTL stylesheet, including `bootstrap.rtl.css` or `bootstrap.rtl.min.css` as applicable.
- `en-US` must set the document language to `en-US`, text direction to LTR, and use the existing Bootstrap 5.3.3 LTR stylesheet.
- The existing Bootstrap JavaScript bundle may remain shared in both directions; RTL support must not require a separate JavaScript framework or unrelated package.
- Layout implementation must cover navigation, navbar collapse behavior, forms and input groups, tables, responsive grids, margins and padding, alignment, buttons, dropdowns, dialogs, icons, validation feedback, menus, and footer/layout spacing.
- Bootstrap logical spacing and alignment utilities (start/end and equivalent directional behavior) must be preferred over physical left/right overrides where available. Remaining custom CSS overrides must be direction-aware and must not leave mirrored layout elements visually incorrect.
- Icons, chevrons, directional controls, and status indicators must be mirrored or remapped where directionally meaningful. Icons that represent fixed symbols or brand marks must remain unchanged.
- Direction changes must not reverse business values, identifiers, prices, SKUs, barcodes, or quantities whose reading direction must remain unambiguous.
- The layout must not require a page reload outside normal language-switch navigation.

### FR-5: Complete UI localization

- All user-facing text must be sourced from shared resources, including but not limited to:
  - Authentication pages, login, logout, access denied, initial setup, and setup success/error notices.
  - Navigation, page titles, headings, labels, button text, links, tooltips, hints, placeholders, status messages, and footers.
  - Form field names and server-side and client-side validation messages.
  - Authentication failures and authorization errors.
  - Application errors and status pages.
  - Accessible names, descriptions, aria-labels, live-region text, and validation announcements.
  - JavaScript-visible user messages and confirmation prompts.
- Brand and product names may remain unchanged only when a separate approved brand-name policy does not require translation.
- Resource keys must be shared and named consistently by UI concept rather than by a single view or page when the same text is used repeatedly.
- Missing translations must not leak hard-coded UI text or display an English default to Arabic users except as an explicitly approved fallback during implementation. The final approved implementation must have complete Arabic and English coverage for in-scope UI.

### FR-6: Validation and errors

- Data annotation display names and validation messages must come from resources for both cultures.
- MVC model-state validation, authentication failure feedback, authorization denial, setup errors, and exception/error pages must be localized.
- The existing jQuery Validation and jQuery Unobtrusive Validation scripts must participate in localized client-side validation; validation messages and generated unobtrusive rules must agree with the active culture.
- The existing `_ValidationScriptsPartial` validation assets must remain usable in both directions and languages. Client-side validation must not replace or weaken server-side MVC validation.
- Client-side and server-side validation must provide equivalent Arabic and English messages for the same rule without exposing credentials or sensitive account details.
- Validation messages must preserve field associations and accessible announcements in both directions.
- Security-sensitive errors must remain generic and must not expose account existence, password correctness, account status, role membership, credentials, secrets, or internal exception details. Localization must not weaken these protections.

### FR-7: Business data integrity

- Business data must remain exactly as entered by the user and stored in the database.
- Switching languages must never translate, rewrite, transliterate, normalize, capitalize, or otherwise modify stored business data.
- Examples include, but are not limited to, product names, descriptions, SKU values, barcodes, colors, sizes, user names, addresses, notes, and prices.
- Culture-specific formatting may control presentation of dates, numbers, currency, and localized labels, but it must never mutate or rewrite persisted values. A displayed formatted value is presentation only and must return to the same stored value for later use and submission.
- EGP is the application's business currency in both `ar-EG` and `en-US`. UI language switching must not change currency to USD or any other currency, and monetary display must consistently identify or use EGP where currency is shown.
- A UI label or menu name in one language must not be stored as or substituted for a business-data value.
- ASP.NET `CurrentCulture` formatting must not be implemented as a path for automatic translation, currency substitution, or persisted-content rewriting.

### FR-8: Authentication and authorization compatibility

- The localization feature must not change ASP.NET Core Identity policies, password rules, lockout behavior, cookie settings, session timeout, active-account enforcement, role behavior, or antiforgery validation.
- Language-switch requests must not create authentication sessions or bypass protected routes.
- Existing protected endpoints must continue to enforce authentication and `AdminOnly` authorization server-side.
- Authentication and authorization messages must use the active culture while retaining generic and safe wording already required by AUTH-003.
- An inactive or unauthorized account must receive the localized equivalent of the existing denial behavior; localization must not change status codes or redirect rules.
- Existing post-login and post-logout destinations remain unchanged.

## 5. Accessibility and usability requirements

- The active document must expose `lang` and `dir` values matching the active culture.
- The language switch must have an accessible name and expose the current selection.
- All controls and translated text must remain keyboard operable and readable at supported desktop and mobile widths.
- RTL and LTR layouts must preserve logical reading and tab order, visible focus, label associations, and usable form alignment.
- Icons and visual indicators must not communicate meaning using direction or color alone.
- Validation and status messages must be announced to assistive technology and not conveyed by color alone.
- Both Arabic and English pages must meet WCAG 2.2 Level AA, including text contrast, text resizing, keyboard access, and responsive behavior.
- Arabic text must use readable fonts and line-height suitable for right-to-left rendering.
- Mixed Arabic/English text must remain understandable; numbers and LTR identifiers must not be arbitrarily reversed in the DOM or visual presentation.
- The language switch must not move focus unexpectedly or leave keyboard focus off-screen after navigation.

## 6. Resource and implementation expectations

- Culture-specific resources must be organized by culture and must use stable resource keys.
- Shared UI strings must use a single consistent resource-based mechanism across Razor views, view models, controllers, JavaScript, and MVC validation.
- Resource keys must not encode culture-specific wording or rely on ad hoc conditional language strings in application code.
- The application must define `ar-EG` and `en-US` explicitly and use a deterministic provider order for culture resolution.
- The language preference cookie is the highest-priority valid user selection. A missing or invalid selection resolves to `ar-EG`.
- Culture resolution must run early enough for Razor rendering, model validation, resource lookup, HTML language/direction, and layout selection.
- `CurrentUICulture` must control only resource/UI language and `CurrentCulture` must control presentation formatting. Neither may change stored business values or the EGP currency rule.
- jQuery Validation and jQuery Unobtrusive Validation must receive localized rules/messages for the active culture. Server-side validation remains the authoritative result and source of truth.
- Culture formatting must use the active culture for UI presentation without changing business data or substituting USD for EGP.

## 7. Testing requirements

### Unit and resource scenarios

- Verify that culture resolution selects `ar-EG` for a first-time visitor without a valid preference.
- Verify that only `ar-EG` and `en-US` are accepted and persisted.
- Verify that an invalid or unsupported cookie value resolves to `ar-EG`.
- Verify that switching from one supported culture to the other updates the request culture and persisted preference.
- Verify that `CurrentUICulture` controls resource selection independently from `CurrentCulture` formatting.
- Verify that switching languages does not change authentication identity, authorization role checks, or business-data values.
- Verify that English UI display formatting never changes the business currency from EGP to USD or another currency.
- Verify that resource keys resolve to complete Arabic and English values for all in-scope UI text.
- Verify that jQuery Validation and jQuery Unobtrusive Validation produce localized client-side messages and remain consistent with server-side MVC rules.
- Verify that missing resource-key behavior does not expose source placeholders or hard-coded bilingual branching in application UI.

### MVC integration scenarios

- Visit the application with no language cookie and verify the initial response uses Arabic, `dir="rtl"`, and `lang="ar-EG"`.
- Switch to English by an antiforgery-protected POST and verify the cookie is set, English resources render, `dir="ltr"`, and `lang="en-US"` are applied.
- Revisit the application in a later request/session and verify the English preference remains selected.
- Switch back to Arabic and verify persistence and RTL rendering.
- Verify the language cookie is persistent, HTTPS-compatible, HttpOnly, server-validated, independent of authentication cookies, and has an explicitly appropriate SameSite policy.
- Verify that client-side JavaScript cannot read or write the language cookie and that language changes do not depend on JavaScript cookie access.
- Verify that a language preference change POST rejects missing/invalid antiforgery tokens and that a GET does not change the preference.
- Submit external, protocol-relative, malformed, or otherwise invalid return destinations during language switching and verify that no external redirect occurs.
- Load Login, logout, Access Denied, initial setup, navigation, and error UI in both cultures.
- Submit missing and invalid forms in both cultures and verify localized field and summary validation messages from both MVC server validation and jQuery/jQuery Unobtrusive Validation.
- Exercise safe and generic authentication failures in both cultures and verify no sensitive information is disclosed.
- Exercise protected-route challenges and Access Denied behavior in both cultures and verify existing status codes and redirects remain unchanged.
- Verify logout remains antiforgery-protected and language switching does not log the user out.
- Verify browser and server behavior with an invalid cookie or unsupported culture value falls back to Arabic.

### Business-data integrity scenarios

- Enter representative business values while one culture is active, switch cultures, and verify the stored and displayed underlying values remain unchanged.
- Verify that UI labels and validation strings change while product/account/identifier data remains exactly as entered.
- Verify culture-specific display formatting does not persist localized numbers or prices and does not rewrite SKUs, barcodes, names, or descriptions.
- Verify that a monetary value entered and stored under one UI culture remains the same stored value under both cultures and is always presented according to EGP rather than USD.

### Accessibility and responsive scenarios

- Verify semantic labels, accessible names, direction metadata, validation associations, live regions, focus order, and keyboard operability in Arabic and English.
- Verify RTL and LTR layouts at representative mobile and desktop widths with no clipped controls or unintended horizontal scrolling.
- Verify Bootstrap navigation, forms, input groups, tables, grids, spacing, alignment, dialogs, dropdowns, icons, and validation feedback in both directions.
- Verify readable contrast and WCAG 2.2 Level AA conformance in both languages.
- Verify mixed text and LTR identifiers remain readable and are not visibly reversed or misaligned.

## 8. Acceptance criteria

- Both `ar-EG` and `en-US` are supported throughout the in-scope UI.
- A first-time visitor without a valid preference receives Arabic by default.
- A visible language switch changes culture immediately and persists the choice in a language cookie.
- The application sets matching `lang` and `dir` document attributes for the active culture.
- Arabic renders in RTL and English renders in LTR across authentication, navigation, forms, status pages, and application pages.
- Authentication, navigation, setup, validation, access denial, and error UI text is translated using shared resources.
- Missing UI translations do not leave partial or inconsistent in-scope screens in production.
- `CurrentUICulture` and `CurrentCulture` responsibilities are separated; UI language switching does not alter stored business values or formatting source rules.
- Business data remains byte-for-byte or semantically unchanged at storage and switching boundaries; only presentation formatting and UI labels may vary.
- EGP remains the business currency in both Arabic and English; no UI culture switch can change it to USD or any other currency.
- The language cookie is persistent, HTTPS-compatible, HttpOnly, server-validated, independent of authentication cookies, and protected by an explicit appropriate SameSite policy.
- Language changes use antiforgery-protected POST requests, preserve only safe local destinations, and cannot produce open redirects or change authentication state.
- Existing Bootstrap 5.3.3 assets provide both RTL and LTR layouts without an upgrade or package change.
- jQuery Validation and jQuery Unobtrusive Validation are localized consistently with server-side MVC validation in both cultures.
- Existing Identity, cookie, lockout, active-account, antiforgery, and `AdminOnly` behavior remains unchanged.
- Login/logout destinations and HTTP authorization outcomes remain consistent between languages.
- Both languages pass applicable WCAG 2.2 Level AA checks and responsive usability expectations.
- Unit and integration tests cover culture selection, cookie persistence, RTL/LTR rendering, resource completeness, business-data integrity, accessibility, and security compatibility.

## 9. Conflict and dependency review

### AUTH-003 conflict

AUTH-003 currently states that the current-release UI is English and that the Login, Access Denied, navigation, validation, and authentication user-facing content remain English. Those statements conflict with the new `ar-EG` default and bilingual UI requirement.

Required existing-specification changes after LOC-001 approval:

- Replace the English-only decision in `docs/specs/AUTH-003-Login-Logout/spec.md` with a reference to LOC-001 and require Arabic/English localization without changing AUTH-003 security behavior.
- Update AUTH-003 unit and integration scenarios that require English-only UI to require resources and layout behavior in both supported cultures.
- Update AUTH-003 acceptance criteria that require all current-release UI to be English.
- Update `docs/specs/AUTH-003-Login-Logout/plan.md` and `tasks.md` if implementation/review criteria contain English-only language or English-only evidence requirements.
- Preserve all existing authentication and authorization requirements: generic login failures, `AdminOnly`, active-account checks, cookie behavior, lockout, open redirects, logout, and HTTP status outcomes.

AUTH-003's security behavior is compatible with LOC-001 and remains authoritative where it conflicts with localization implementation details. This spec does not authorize changing AUTH-003 yet.

### Other dependencies

- AUTH-001 and AUTH-002 establish authentication, Identity, account activation, and provisioning behavior that must remain unchanged.
- Existing Identity and active-account checks must run independently of culture resolution.
- The shared layout and authentication views are in scope because they provide navigation and user-facing authentication text.

## 10. Unresolved product decisions

- No language preference should be stored by account rather than cookie in this feature. The approved persistence mechanism is a cookie.
- The exact cookie name and lifetime are implementation details for the approved plan and must not introduce account-level persistence or security behavior.
- The exact visual placement and presentation of the language switch are implementation details, provided both languages and keyboard/accessibility requirements are met.
- The exact resource organization and key names are implementation details, provided all strings are consistently resource-based and complete in both cultures.

These items do not block specification approval because they do not change the confirmed requirements or business rules.
