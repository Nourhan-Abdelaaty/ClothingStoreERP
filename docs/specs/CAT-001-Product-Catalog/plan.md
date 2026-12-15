# Product Catalog Implementation Plan

**Feature ID:** CAT-001  
**Status:** Approved
**Specification:** `docs/specs/CAT-001-Product-Catalog/spec.md`
**Planning boundary:** This plan translates the CAT-001 specification into ordered implementation phases. It does not approve unresolved business policy or authorize implementation before specification, plan, and subsequent tasks have been reviewed and approved.

## 1. Objective

Plan delivery of a fixed-field retail Product Catalog that supports Products with one or more independently sellable Variants, a required Name and Category, optional Description and Brand, required Category/Brand Names, fixed optional Size and Color fields, unique SKUs, optional single Barcodes, current Selling Prices, category hierarchy, independent lifecycle statuses, and catalog lookup.

The implementation must preserve the approved boundaries: Product creation includes its initial Variant in the same business creation flow; each Product has exactly one required Category and zero or one Brand; every Variant has a catalog-wide unique SKU, exactly one required non-negative Selling Price with two decimal places, and zero or one globally unique Barcode; identical Size/Color combinations are permitted; Product and Variant statuses are independent; and catalog operations do not own stock, purchasing, sales, accounting, or serial tracking.

## 2. Existing Architecture and Planning Constraints

### 2.1 Current project structure

The solution contains the expected projects:

- `src/ClothingStoreERP.Domain` — currently no catalog entities or business behavior.
- `src/ClothingStoreERP.Application` — currently contains authentication workflow contracts and references Domain only.
- `src/ClothingStoreERP.Infrastructure` — owns EF Core, SQL Server, `ApplicationDbContext`, Identity persistence, and Infrastructure registration.
- `src/ClothingStoreERP.Web` — ASP.NET Core MVC application, controllers, models, and localization resources.
- `tests/ClothingStoreERP.UnitTests` — xUnit unit tests; references the application and source projects.
- `tests/ClothingStoreERP.IntegrationTests` — xUnit integration tests; references Web and Infrastructure.

There is no current Product Catalog implementation. This plan adds catalog capability within existing projects and does not propose a new project or package.

### 2.2 Existing architectural authority

Follow `docs/specs/ARC-001-Persistence-Data-Access-Foundation/spec.md` and its reviewed plan for persistence boundaries:

- Keep EF Core, SQL Server, EF mappings, and persistence implementations in Infrastructure.
- Keep Domain and Application free of EF Core and Infrastructure references; Application references Domain only.
- Use the existing `ApplicationDbContext` as the persistence boundary unless a separate, approved architecture change is made.
- Do not introduce a Generic Repository or generic `IUnitOfWork`. Add a feature-specific persistence abstraction only for a concrete use case that justifies it.
- Keep MVC controllers focused on HTTP concerns and business operations outside controllers.
- Use asynchronous database operations, propagate cancellation, and materialize/project query results at the owning boundary rather than exposing general `IQueryable` contracts.
- Use a transaction on the existing context for writes that must succeed or fail together. Do not migrate automatically at Web or test-host startup.
- Treat migration generation/review and migration application as separate, controlled actions. Any database-backed verification remains subject to existing explicit target-approval safeguards.

### 2.3 Business policy boundary

The approved and unresolved rules in the CAT-001 specification are authoritative. In particular:

- Implement only the fixed approved fields: Product Name, Description, Category (including required Name), optional Brand (including required Name), and Variant SKU, Selling Price, optional Barcode, Size, and Color.
- Do not add dynamic attributes, customer-defined fields, Attribute Management UI, or dynamic attribute tables.
- Do not impose uniqueness on Size/Color combinations; each Variant's unique SKU distinguishes it.
- Enforce globally unique SKUs with case-insensitive comparison after trimming leading and trailing whitespace, and never reuse a deactivated or otherwise retained SKU.
- Enforce zero-or-one Barcode per Variant and global Barcode uniqueness; barcode format, normalization, case-sensitivity, and reuse remain deferred.
- Enforce Selling Price as zero or greater with two decimal places; do not invent additional rounding or precision behavior.
- Keep Product and Variant statuses independent and require both to be active for future sales eligibility.
- Use deactivation and record retention instead of hard deletion.
- Restrict catalog management to Admin users in the initial release, require no catalog-change approval workflow, and defer detailed catalog audit history.
- Show active records by default, support `Include Inactive`, use partial matching for Name/Description/Size/Color, exact matching for SKU/Barcode, and selected-value filtering for Category/Brand.
- Keep Category hierarchy depth and moving/deactivation policies unresolved; keep Brand rename/deactivation lifecycle policies unresolved. Do not add internal whitespace normalization for Category or Brand Names.
- Do not add inventory, purchasing, POS/sales, transaction-price, inventory-valuation, accounting-cost, serial-number, multi-branch, or Multi-Tenant behavior.

Keep explicitly deferred behavior out of implementation rather than filling a gap with a technical default.

## 3. Implementation Phases

Implementation phases begin only after the CAT-001 specification is approved, this plan is approved, and an approved `tasks.md` has been prepared and reviewed. Within implementation, execute one approved task at a time.

### Phase 1: Confirm delivery scope and defer remaining policy details

**Objective:** Confirm the approved fixed-field delivery scope and explicitly exclude unresolved category/brand lifecycle and technical-format details without choosing policy.

**Main responsibilities and expected outcomes:**

- Confirm the fixed Product fields and fixed Variant fields from OBD-1 through OBD-3.
- Confirm exactly-one Category and zero-or-one Brand cardinality and required Category/Brand Names; confirm separate catalog-wide Name uniqueness; exclude unresolved Category hierarchy depth/moving/deactivation and Brand rename/deactivation policy.
- Confirm catalog-wide SKU, Barcode, and Selling Price rules from OBD-6 through OBD-8.
- Confirm independent statuses, deactivation/retention, Admin-only management, no approval workflow, deferred audit history, and approved search behavior from OBD-9 through OBD-12.
- Record the remaining technical/business details only as deferred items with no implementation assumptions.

**Dependencies:** Approved CAT-001 specification. No implementation phase may invent policy for deferred behavior.

**Relevant layers/projects:** Business review and documentation only; no application project changes in this phase.

**Verification approach:** Review the approved specification against each behavior included in implementation and confirm that deferred details are explicitly excluded.

### Phase 2: Domain model and catalog invariants

**Objective:** Express the complete approved Product Catalog Domain model—Product, ProductVariant, Category, and Brand—and its invariants without persistence or web concerns.

**Main responsibilities and expected outcomes:**

- Model the four Domain entities: Product, independently sellable ProductVariant, Category, and Brand, with their approved relationships.
- Represent Category parent/child relationships and the required association of exactly one Category with each Product. Validate that every Category has a required, nonblank Name. Do not define hierarchy depth, moving, or lifecycle rules that remain open.
- Represent Brand as a distinct Domain entity; a Product may be associated with zero or one Brand, and one Brand may be associated with multiple Products. Validate that every Brand has a required, nonblank Name. Do not define unresolved Brand rename or deactivation policy.
- Enforce the business invariant that a Product is created with at least one initial ProductVariant and cannot exist as a standalone catalog record. Shape the domain operation so an incomplete Product cannot be presented as a successfully created catalog record.
- Represent the fixed fields: required Product Name, optional Description, required exactly-one Category, optional zero-or-one Brand, and fixed optional Size/Color ProductVariant fields.
- Represent every ProductVariant with exactly one required non-negative Selling Price with two-decimal-place support and EGP as the approved default currency.
- Preserve catalog-wide unique SKU comparison, generate new Variant SKUs in the format `SKU-{GUID}` when not manually supplied, allow manually entered and edited SKUs, and never reuse a retained/deactivated SKU.
- Represent a zero-or-one optional globally unique Barcode and Barcode replacement/removal. Keep Barcode format, normalization, case-sensitivity, and reuse deferred.
- Represent independent Product and ProductVariant activation states and deactivation/retention behavior; do not model hard deletion.
- Keep transaction history, inventory quantities, stock movements, supplier costs, and persistence details outside Domain.

**Dependencies:** Phase 1 scope confirmation. The fixed fields, cardinalities, SKU, Barcode, Selling Price, activation, and retention decisions are approved by CAT-001.

**Relevant layers/projects:** `ClothingStoreERP.Domain`; `ClothingStoreERP.UnitTests`.

**Verification approach:** Unit tests cover all four Domain entities and their approved relationships: Category parent/child relationships; exactly one Category per Product; zero-or-one Brand per Product and one Brand associated with multiple Products; and Product creation with an initial ProductVariant. Cover required nonblank Category and Brand Names, trimming for their comparison keys, rejected null/empty/whitespace names, and separate Category/Brand scopes. Also cover rejection of standalone Product creation; required Product Name; optional Description; exactly one valid non-negative two-decimal Selling Price; SKU rules; optional Barcode cardinality/global uniqueness contract; independent statuses; and identical Size/Color combinations with distinct SKUs. Domain tests must not enforce catalog-wide Category or Brand uniqueness. Do not assert unresolved category hierarchy depth or lifecycle rules, unresolved Brand rename/deactivation policy, or deferred Barcode format/reuse.

### Phase 3: Application use cases and validation

**Objective:** Orchestrate catalog operations and expose focused application-facing contracts while keeping business rules out of Web controllers.

**Main responsibilities and expected outcomes:**

- Implement focused use cases for Product creation with one or more initial Variants in one business operation, Product/Variant viewing and editing, approved Category and Brand operations, independent activation/deactivation, and catalog search/filtering.
- Validate required fixed fields, exactly-one Category, optional zero-or-one Brand, required Category and Brand Names, catalog-wide Category Name uniqueness and Brand Name uniqueness in separate scopes, one non-negative two-decimal Selling Price per Variant, globally unique SKU and Barcode policies, and independent statuses.
- Implement approved search behavior: active records by default, `Include Inactive`, partial matching for Name/Description/Size/Color, exact matching for SKU/Barcode, and selected Category/Brand filtering.
- Apply server-side application validation without dynamic attributes or a custom-field framework. Identical Size/Color combinations must not be rejected.
- Ensure product creation is one atomic use case: a failed operation must not report success or leave a persisted standalone Product. Coordinate the write boundary with Infrastructure and the existing scoped context/transaction conventions.
- Define focused input/output models and materialized query contracts. Do not expose `IQueryable` to Web.
- Avoid introducing generic repositories, generic Unit of Work, speculative abstractions, or new role/permission rules.

**Dependencies:** Phase 2 Domain behavior; Phase 1 decisions for every in-scope application validation, search policy, and lifecycle operation.

**Relevant layers/projects:** `ClothingStoreERP.Application` (references Domain only); `ClothingStoreERP.UnitTests`.

**Verification approach:** Unit tests cover successful and failed atomic creation, required fields/cardinality, SKU and Barcode collisions, non-negative two-decimal prices, independent statuses, `Include Inactive`, approved matching/filter behavior, and permitted identical Size/Color combinations. Test cancellation/error propagation and verify invalid inputs do not produce success-shaped outcomes.

### Phase 4: Infrastructure persistence and schema evolution

**Objective:** Persist catalog entities and enforce approved database constraints through the existing Infrastructure persistence boundary.

**Main responsibilities and expected outcomes:**

- Extend the existing `ApplicationDbContext` and apply Infrastructure-owned EF Core entity configurations for approved catalog concepts.
- Map constraints/indexes only for approved business rules. Enforce catalog-wide case-insensitive SKU uniqueness and trimmed leading/trailing-whitespace comparison in accordance with OBD-6; implement automatic Variant SKU generation as `SKU-{GUID}` and treat internal SKU whitespace as unspecified. Enforce catalog-wide case-insensitive Category Name uniqueness and all-Brand case-insensitive Brand Name uniqueness, each without internal whitespace normalization and with leading/trailing whitespace trimmed for comparison. Keep Category and Brand uniqueness scopes separate. Do not add Size/Color-combination uniqueness. Enforce zero-or-one Barcode per Variant and global Barcode uniqueness across Variants. Keep Barcode format/normalization/case/reuse implementation deferred. Enforce non-negative two-decimal Selling Price only to the extent supported by the approved policy.
- Ensure Product plus its initial Variant(s) persist atomically using the existing context and an explicit transaction where the multi-step operation requires it. A failure must roll back rather than leave a Product without a Variant.
- Keep persistence implementations and SQL Server specifics in Infrastructure. Preserve existing Identity model and migration history.
- Generate an additive migration only after implementation tasks and the migration change are approved. Review the migration and model snapshot for only intended schema changes. Migration application requires separate explicit approval for the exact target; never apply migrations automatically at startup.
- Do not run database commands or connect to a database as part of this planning artifact.

**Dependencies:** Approved Phase 1 policy decisions; Domain and Application contracts from Phases 2–3; existing ARC-001 persistence conventions. A schema migration is contingent on the approved model change and separate migration/deployment approval.

**Relevant layers/projects:** `ClothingStoreERP.Infrastructure`; `ClothingStoreERP.IntegrationTests` for provider-specific verification.

**Verification approach:** Review EF model configuration and migration/snapshot diffs; use database-free tests where appropriate for DI/model construction. Verify SQL Server-dependent constraints, transaction rollback, and query translation only in gated integration tests against an explicitly approved isolated test target. Before database-backed test writes, follow ARC-001 target identity, migration-state verification, unique fixture data, and cleanup safeguards. Do not use database-mutating startup setup.

### Phase 5: Web workflows and catalog lookup

**Objective:** Make the approved catalog workflows usable by catalog maintainers and lookup users through the existing MVC application.

**Main responsibilities and expected outcomes:**

- Provide MVC request handling, dedicated view models, and user interfaces for Product creation with its initial Variant in the same business flow; fixed Product/Variant fields; Category and approved Brand management; Barcode replacement/removal; independent activation/deactivation; and catalog lookup.
- Provide search and filtering with active records by default, `Include Inactive`, partial Name/Description/Size/Color matching, exact SKU/Barcode matching, and selected Category/Brand filtering.
- Keep controllers thin and delegate business work and validation to Application. Restrict catalog management to Admin users; require no catalog-change approval workflow; and do not add detailed catalog audit history.
- Localize user-facing catalog UI and validation consistently with the established application localization conventions and approved supported cultures. Do not translate or rewrite stored catalog values.
- Do not display or maintain inventory quantities, purchasing cost, POS transactions, or other excluded workflows.

**Dependencies:** Phase 3 application use cases and Phase 4 persistence contracts. Existing authentication/authorization and localization behavior must be preserved.

**Relevant layers/projects:** `ClothingStoreERP.Web`; `ClothingStoreERP.Application`; `ClothingStoreERP.UnitTests` and `ClothingStoreERP.IntegrationTests` for MVC behavior.

**Verification approach:** Exercise Admin-only MVC submissions and existing antiforgery/authorization behavior, atomic Product/Variant creation, fixed-field validation, SKU and Barcode conflicts, non-negative two-decimal prices, independent statuses, Barcode replacement/removal, and approved search/filter behavior. Verify Arabic/English UI resources and that localization does not change stored values.

### Phase 6: End-to-end acceptance and release readiness

**Objective:** Demonstrate that the integrated catalog satisfies CAT-001 and remains within the approved module boundaries.

**Main responsibilities and expected outcomes:**

- Verify creation, editing, search, fixed fields, Categories, Brand, Variants, SKUs, Barcode, current prices, independent activation/deactivation, and record retention across completed workflows.
- Verify a Product cannot be persisted without its initial Variant and every Variant has exactly one non-negative two-decimal Selling Price supplied when created.
- Verify identical Size/Color combinations are allowed and each Variant has a globally unique, non-reusable catalog SKU.
- Verify exactly-one Category and zero-or-one Brand constraints, optional Barcode replacement/removal, and active-by-default plus `Include Inactive` search behavior.
- Verify catalog price edits do not rewrite completed sales data in a future sales integration; CAT-001 itself does not implement sales or historical transaction pricing.
- Verify excluded inventory, purchasing, POS, accounting, serial-tracking, multi-branch, and Multi-Tenant concerns were not added.
- Record unresolved business decisions and explicitly unrun database-gated checks in the implementation completion report.

**Dependencies:** Phases 1–5 completed under approved tasks; schema migration and any database application separately reviewed and approved where required.

**Relevant layers/projects:** Domain, Application, Infrastructure, Web, UnitTests, and IntegrationTests.

**Verification approach:** Run targeted unit tests for business/application rules and targeted integration tests for MVC and provider-specific persistence behavior. Build the solution or affected projects according to the actual changes. Run SQL-backed tests only through the established exact-target approval gates. No full-suite or database run is authorized merely by this plan.

## 4. Cross-Phase Quality and Boundary Requirements

- Keep Domain independent of EF Core, Identity, SQL Server, and Web concerns.
- Keep Application dependent on Domain only; do not add Infrastructure references.
- Keep Infrastructure responsible for EF Core, SQL Server, mappings, persistence, and DI registration.
- Keep MVC controllers focused on HTTP handling and use Application operations for business behavior.
- Propagate cancellation through async application and persistence operations; use intentional tracking and no-tracking behavior and materialize results at the owning boundary.
- Surface validation and persistence failures clearly; do not silently ignore failures or return success-shaped fallbacks.
- Preserve existing authentication, authorization, localization, Identity schema, migrations, and SQL Server test safeguards except where a separate reviewed change is explicitly approved.
- Use existing xUnit projects and conventions. Do not add projects, frameworks, packages, generic data-access abstractions, or infrastructure frameworks without separate justification and approval.
- Preserve future transaction references and transaction-time prices through future module contracts; do not implement transaction history in CAT-001.

## 5. Scope and Approval Gates

- This document is proposed and requires review approval. The approved CAT-001 specification is the business source of truth. This plan and `tasks.md` must be approved before implementation starts.
- Deferred details remain limited to unresolved Category hierarchy depth/moving/deactivation; unresolved Brand rename/deactivation lifecycle; Barcode format/normalization/case/reuse; and additional Selling Price rounding/precision. Category and Brand Name fields and their approved trimming/comparison rules are resolved; internal whitespace normalization remains unspecified. No deferred answer may be invented. Phase 1 must identify which decisions are prerequisites for the selected delivery; implementation must not silently resolve any of them.
- Migration generation, migration application, database writes, and SQL Server integration-test writes are distinct controlled actions. They require the approvals and safeguards established by ARC-001, including explicit identification and approval of the isolated database target for any test writes.
- No database operation, migration, source-code change, or test change is performed by creation or approval of this plan.
