# Product Catalog Tasks

**Feature ID:** CAT-001  
**Status:** Approved — Tasks 1–5 implemented; migration reviewed but not applied; Task 6 pending
**Specification:** `docs/specs/CAT-001-Product-Catalog/spec.md`
**Plan:** `docs/specs/CAT-001-Product-Catalog/plan.md`

## Execution Rules

- Do not begin implementation until these tasks have been reviewed and approved.
- Execute one task at a time, in dependency order. Do not start a dependent task until its prerequisite acceptance criteria are met.
- The approved CAT-001 specification and plan are authoritative. Do not infer business policy from implementation convenience.
- Open Business Decisions remain open unless the Product Owner approves a decision. For any behavior this delivery depends on, record the decision through the specification review process before implementing it. Otherwise, explicitly defer the behavior and do not implement an unapproved default.
- Preserve the approved invariants: Product creation includes its initial Variant in the same business creation flow; no standalone Product may be persisted; exactly one required Category and zero-or-one Brand per Product; required nonblank Category and Brand Names; per-parent unique Category Names (among non-deleted categories) and all-Brand unique Brand Names in separate scopes with trimmed, case-insensitive comparison; every Variant has exactly one non-negative two-decimal Selling Price; every Variant has a catalog-wide unique SKU with the approved comparison/non-reuse rules; identical Size/Color combinations are allowed; and each Variant has zero or one globally unique Barcode that may be replaced or removed.
- Implement independent Product/Variant statuses, deactivation and record retention, Admin-only catalog management, no approval workflow, and default-active search with `Include Inactive` and approved matching rules.
- Do not add a Generic Repository, generic `IUnitOfWork`, speculative abstraction, project, package, provider, or Multi-Tenant infrastructure.
- Do not add inventory, stock movements, purchasing, POS/sales, transaction-history, inventory valuation, accounting-cost, or serial-number tracking behavior.
- Do not run database operations, migrations, Seed, or SQL-backed tests without the separate approvals and safeguards specified in ARC-001 and the approved CAT-001 plan.

## Task 1 — Confirm Delivery Scope and Resolve Required Business-Decision Gates

**Status:** Complete

**Task type:** Business decision and scope confirmation

### Work

- Confirm the finalized OBD-1 through OBD-12 scope against the approved CAT-001 specification.
- Identify only the remaining deferred Category hierarchy lifecycle, Brand rename/deactivation lifecycle, and Barcode-format/Selling-Price technical details listed in the specification.
- Exclude dynamic attributes, custom fields, Attribute Management, hard deletion, unresolved Barcode format/reuse, and additional Selling Price rounding/precision from implementation scope.
- Confirm which approved fixed-field Product/Variant behavior can proceed independently of deferred details.
- Record any task-impact exclusions for later review without changing approved requirements.

### Acceptance

- A concise scope record confirms OBD-1 through OBD-12 and identifies only the genuinely deferred Category hierarchy lifecycle, Brand rename/deactivation lifecycle, Barcode-format/Selling-Price-rounding details.
- No open detail is silently converted into a business rule or technical default.
- Deferred behavior is excluded from subsequent implementation tasks.
- The fixed-field scope, minimum-one-Variant, required Category, zero-or-one Brand, required nonblank Category/Brand Names, separate per-parent Category and catalog-wide Brand Name uniqueness, catalog-wide SKU/non-reuse, globally unique optional Barcode, two-decimal non-negative price, independent statuses, hard-deletion prohibition, and approved search/role rules remain unchanged.

**Depends on:** Approved CAT-001 specification

## Task 2 — Implement Product Catalog Domain Entities and Invariants

**Status:** Complete

**Task type:** Domain implementation and unit tests

### Work

- Add all four Domain entities: Product, ProductVariant, Category, and Brand, with their approved fields and relationships.
- Represent Category's approved Parent/Child relationship and require exactly one Category association per Product. Give Category a required Name that rejects null, empty, and whitespace-only values and uses trimmed, case-insensitive comparison only for its resolved Name comparison key; do not assume hierarchy depth, moving, or lifecycle behavior.
- Represent Brand as a distinct entity; support zero or one Brand per Product and one Brand associated with multiple Products. Give Brand a required Name that rejects null, empty, and whitespace-only values and uses trimmed, case-insensitive comparison only for its resolved Name comparison key; do not assume Brand rename or deactivation policy.
- Keep per-parent Category and catalog-wide Brand Name uniqueness in Application/Infrastructure; Domain may enforce only local invariants and must not claim global uniqueness.
- Add the fixed Product fields Name/Description and fixed ProductVariant fields SKU, Selling Price, optional Barcode, Size, and Color.
- Make Product creation include at least one initial Variant in the same domain/business creation flow; do not allow a standalone Product catalog record.
- Require exactly one non-negative Selling Price with two-decimal-place support when any Variant is created. Do not define an unpriced or draft Variant lifecycle.
- Validate SKU values and global-comparison rules only to the aggregate boundary; keep catalog-wide uniqueness validation in Application and persistence. Use case-insensitive comparison after trimming leading/trailing whitespace and never reuse a retained/deactivated SKU.
- Allow identical Size/Color combinations on different Variants; distinguish them by SKU.
- Model zero-or-one globally unique Barcode per Variant and Barcode replacement/removal; do not implement deferred Barcode format/normalization/case/reuse behavior.
- Model independent Product/ProductVariant activation and deactivation/record-retention behavior. Do not model hard deletion.
- Keep only unresolved Category hierarchy depth/moving/lifecycle details, unresolved Brand rename/deactivation lifecycle details, and other explicitly deferred decisions outside implementation. Keep Domain free of EF Core, SQL Server, Identity, Web, and persistence dependencies.
- Add focused xUnit unit tests for the four entities, their approved relationships, implemented business invariants, and invalid operations.

### Acceptance

- Domain tests demonstrate that Product creation requires and includes at least one initial Variant, and no standalone Product can be created as a catalog record.
- Domain tests demonstrate that every Variant creation requires exactly one current selling price and a valid SKU; any uniqueness checks in Domain are limited to what can be guaranteed within the relevant aggregate.
- Domain does not enforce catalog-wide SKU uniqueness across Products and Variants. Application performs that validation, and Infrastructure/database enforces the approved catalog-wide constraint using the OBD-6 comparison policy in the corresponding tasks.
- Tests demonstrate that two Variants with identical Size/Color values are allowed when each has its own unique SKU.
- Tests demonstrate fixed optional Size/Color fields; a distinct Category entity with the approved Parent/Child relationship and required nonblank, trimmed Name validation; exactly one Category association per Product; a distinct Brand entity with a required nonblank, trimmed Name, zero-or-one Brand per Product and one Brand associated with multiple Products; independent statuses; deactivation/retention; and optional Barcode cardinality.
- Domain tests do not enforce per-parent Category or catalog-wide Brand Name uniqueness. Category/Brand relationship tests do not assert unresolved hierarchy depth or deactivation lifecycle rules, or Brand rename/deactivation policy. Moving/reparenting a category after creation is not supported. No tests assert deferred Barcode format/reuse or additional price rounding. Generated SKU tests use only the approved `SKU-{GUID}` format and do not invent another format or sequence. Domain has no EF Core or Infrastructure dependency.

**Depends on:** Task 1

## Task 3 — Implement Application Use Cases and Validation

**Status:** Complete

**Task type:** Application implementation and unit tests

### Work

- Add focused application operations and input/output contracts for Product creation with one or more initial Variants in one business operation, fixed Product/Variant viewing and maintenance, approved Category (create, list, Name edit) and Brand (create, list) operations, independent activation/deactivation, and catalog queries.
- Validate required fixed fields, exactly-one Category, zero-or-one Brand, required nonblank Category and Brand Names, per-parent Category Name and catalog-wide Brand Name uniqueness in separate scopes, exactly one non-negative two-decimal Selling Price, catalog-wide unique SKU and globally unique Barcode, and independent statuses.
- Implement approved search: active records by default, `Include Inactive`, partial Name/Description/Size/Color matching, exact SKU (trimmed leading/trailing whitespace)/Barcode matching, selected Category/Brand filtering, and explicit store failure representation.
- Do not add dynamic attributes or custom-field behavior.
- Coordinate Product and initial Variant writes as one use case with Infrastructure so a failure cannot report success or leave a persisted standalone Product, while preserving store conflict, validation, not-found, failure, and cancellation outcomes.
- Keep Application dependent on Domain only. Use materialized/focused query contracts; do not expose general `IQueryable` to Web.
- Propagate cancellation and failures using existing conventions. Do not introduce generic persistence abstractions or new permissions.
- Add focused xUnit unit tests for application validation and operation outcomes.

### Acceptance

- Unit tests cover successful Product creation with at least one initial Variant and required Variant price, Product/Variant retrieval by ID, Product/Variant updates, and invalid input/failure outcomes without success-shaped responses.
- Unit tests cover Category/Brand name validation, Category parent assignment and Name editing, Category/Brand listing, separate Category/Brand uniqueness scopes, SKU/Barcode conflict handling, permitted identical Size/Color combinations, non-negative two-decimal prices, independent statuses, optional Barcode replacement/removal, persistence outcome preservation, and approved search result shapes and failure handling.
- Application does not reference Infrastructure or EF Core and does not expose `IQueryable` as a general Web contract.
- Unresolved business rules remain deferred and are not represented by silent defaults.

**Depends on:** Task 2; Task 1 decisions for each behavior included

## Task 4 — Add Infrastructure Persistence and Approved Schema Mapping

**Status:** Complete — migration generated and reviewed (not applied)

- **Completed:** Infrastructure implementation, EF model configuration, cancellation handling, normalized-key consistency, and passing database-free tests.
- **Migration reviewed (not applied):** `20261216150732_CatalogFoundation` adds `Brands`, `Categories`, `Products`, and `ProductVariants` with the approved constraints, indexes, and collations. It preserves the Identity schema. No database was updated.
- **Pending separate approval:** Applying the migration to an approved test database and executing gated SQL Server integration tests.
- **Deferred policy:** OBD-7 remains deferred (Barcode format, normalization, case-sensitivity, and reuse remain unimplemented; `IX_ProductVariants_Barcode` and Barcode equality queries currently inherit the SQL Server database collation as a temporary unresolved behavior).

**Task type:** Infrastructure implementation; migration/database actions separately gated

### Work

- Extend the existing `ApplicationDbContext` and Infrastructure-owned EF Core configurations for the approved catalog Domain model.
- Map constraints supported by approved decisions: catalog-wide case-insensitive SKU uniqueness with leading/trailing whitespace trimming; per-parent case-insensitive Category Name uniqueness (among non-deleted categories) and separate all-Brand case-insensitive Brand Name uniqueness, both with leading/trailing whitespace trimming and no internal whitespace normalization; no Size/Color-combination uniqueness; zero-or-one globally unique Barcode per Variant; and non-negative two-decimal Selling Price support.
- Implement the approved `SKU-{GUID}` automatic SKU format and keep internal SKU whitespace unspecified. Store application-computed invariant comparison keys (`NormalizedName`, `NormalizedSku`) on `Categories`, `Brands`, and `ProductVariants` with `Latin1_General_100_BIN2` collation so SQL Server uniqueness constraints and lookup queries match Domain/Application `Trim().ToUpperInvariant()` comparison instead of relying on T-SQL `UPPER(LTRIM(RTRIM(...)))` or the database default collation. Keep Barcode format/normalization/case/reuse and additional price rounding/precision deferred (OBD-7 remains deferred; `IX_ProductVariants_Barcode` and Barcode equality queries currently inherit the SQL Server database collation as a temporary unresolved behavior).
- Persist Product and its initial Variant(s) atomically using the existing context and an explicit transaction when required by the multi-step operation, and clear `ChangeTracker` on cancellation or persistence failure. Preserve Identity behavior and migration history.
- Register any justified feature-specific persistence services through the existing Infrastructure DI extension; do not add a Generic Repository or generic Unit of Work.
- If schema changes are required, generate and review an additive migration only under the separately approved migration task/action. Do not apply a migration or access a database as part of this task unless the exact action and target have separate approval.
- Add or update integration tests for EF model configuration, SQL Server constraints, query behavior, and transaction rollback only where provider behavior requires them. Preserve the existing isolated SQL Server test-target safeguards.

### Acceptance

- EF model/configuration reflects only approved catalog rules and preserves the existing Identity model and migration baseline.
- Tests or reviewed model evidence confirm case-insensitive catalog-wide SKU uniqueness, separate case-insensitive per-parent Category and catalog-wide Brand Name uniqueness with trimmed leading/trailing whitespace, no Size/Color-combination uniqueness, globally unique zero-or-one Barcodes, non-negative two-decimal Selling Prices, and no hard-deletion mapping.
- Atomic Product/initial-Variant persistence is verified; SQL Server-dependent behavior is verified only against an explicitly approved isolated test target.
- Any migration is additive, reviewed with its designer and model snapshot, and kept unapplied unless exact database target and application action are separately approved.
- No automatic migration, `EnsureCreated`, Seed, or database-mutating test-host startup is introduced.

**Depends on:** Task 3; approved schema-impact decisions from Task 1; ARC-001 persistence conventions

## Task 5 — Implement MVC Catalog Workflows and Search

**Status:** Complete

- **Completed:** MVC `CatalogController` actions, dedicated view models, Razor views, Arabic/English resources, Admin-only authorization, and database-free unit and integration UI tests. Product creation includes its initial Variant; Category and Brand pages use the existing Application use cases.
- **Verification:** Solution build succeeded; 150 unit tests and 59 database-free integration tests passed; 3 SQL-gated Identity tests skipped. No database was accessed.

**Task type:** Web implementation and MVC verification

### Work

- Add MVC controllers, dedicated view models, and views for Product creation with its initial Variant in the same business flow; fixed Product/Variant fields; Category and approved Brand management; Selling Price entry; optional Barcode entry/replacement/removal; independent activation/deactivation; and Product/Variant search.
- Delegate business behavior and validation to Application. Restrict catalog management to Admin users and require no catalog-change approval workflow.
- Display Product-to-Variant relationships, SKU, fixed Size/Color fields, current Selling Price, and status.
- Implement active-by-default search, `Include Inactive`, partial Name/Description/Size/Color matching, exact SKU/Barcode matching, and selected Category/Brand filtering.
- Do not implement dynamic attributes or Attribute Management.
- Localize user-facing UI and validation using existing application conventions and supported cultures. Do not translate, normalize, or rewrite stored catalog values due to UI culture.
- Keep inventory quantity, purchasing cost, POS, accounting, and serial tracking outside the catalog screens and workflows.
- Add focused MVC/integration coverage using existing test projects and conventions.

### Acceptance

- MVC workflows create Products only together with at least one initial Variant, and every created Variant has exactly one current selling price and unique SKU.
- Validation errors are presented clearly; duplicate Size/Color combinations remain accepted.
- Optional Barcode behavior and lookup comply with the approved global uniqueness and replacement/removal decisions; deferred format/normalization/case/reuse behavior is not invented.
- Authorization restricts catalog management to Admin users; antiforgery and localization preserve existing application behavior; localized presentation does not modify catalog data.
- Search and result presentation match approved decisions, and no excluded module behavior is introduced.

**Depends on:** Task 3; Task 4 persistence contracts; Task 1 decisions for the delivered UI/search/authorization behavior

## Task 6 — Verify End-to-End Acceptance and Report Readiness

**Status:** Pending — database-backed acceptance not run

- **Done so far:** Solution build and database-free unit and integration verification passed.
- **Pending:** Applying the reviewed migration to an approved isolated test database and running gated SQL Server integration and acceptance scenarios.

**Task type:** Integrated verification and acceptance

### Work

- Verify the implemented Product Catalog against every applicable CAT-001 acceptance criterion and the approved plan.
- Run focused Domain/Application unit tests and relevant Web/persistence integration tests. Build the affected projects or solution as appropriate to the actual changes.
- Exercise one Product with multiple Variants, a simple Product with no Size/Color values, identical Size/Color combinations with distinct unique SKUs, exactly one non-negative two-decimal price per Variant, and zero-or-one globally unique optional Barcode.
- Verify category hierarchy and optional Brand workflows only according to resolved business decisions.
- Verify catalog price edits do not rewrite future sales transaction prices; do not implement sales history in CAT-001.
- Verify boundaries: no inventory quantities or stock movements, purchase costs/invoices, POS transactions, accounting valuation, serial tracking, multi-branch, or Multi-Tenant functionality.
- Verify independent activation statuses, active-only default search, `Include Inactive`, approved matching/filter behavior, Admin-only management, no catalog approval workflow, and record retention without hard deletion.
- Report remaining deferred policy details, any gated database verification not run, and the precise tests/builds executed.

### Acceptance

- Relevant tests and builds pass, with results reported accurately; unresolved or environment-gated checks are explicitly identified.
- Catalog behavior matches the approved specification and plan, including fixed fields, independent statuses, hard-deletion prohibition, Admin-only management, and approved search behavior.
- No unapproved policy, scope, project, package, or persistence abstraction is introduced.
- Database-backed verification is run only after separate exact-target approval and in accordance with ARC-001 safeguards.

**Depends on:** Tasks 1–5

## Implementation Boundary

Creating or approving this task list does not itself authorize implementation, test execution, migration generation/application, Seed execution, or database access. This task list is proposed for review until explicitly approved. Implementation begins only after `tasks.md` has been reviewed and approved and proceeds one task at a time. Database and migration actions remain separately gated as specified by ARC-001 and the approved CAT-001 implementation plan.
