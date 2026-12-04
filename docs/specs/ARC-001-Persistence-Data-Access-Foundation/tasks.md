# Persistence & Data Access Foundation Tasks

**Feature ID:** ARC-001  
**Status:** Proposed — tasks review required  
**Specification:** `docs/specs/ARC-001-Persistence-Data-Access-Foundation/spec.md`  
**Plan:** `docs/specs/ARC-001-Persistence-Data-Access-Foundation/plan.md`  
**Architecture decision:** Option B — `ApplicationDbContext` as the persistence boundary

## Execution Rules

- Execute one task at a time.
- T01 is the starting point and must remain read-only.
- Add source or test changes only when a concrete verification gap is documented by T01–T04.
- Do not add Generic Repository, generic `IUnitOfWork`, speculative services, placeholder abstractions, business entities, mappings, or another `DbContext`.
- Do not generate or apply migrations. Preserve `20261128205347_IdentityFoundationInitial` and `ApplicationDbContextModelSnapshot.cs` unchanged.
- Do not run Seed or database-mutating test setup.
- Do not run database-backed verification unless the exact isolated target and action are approved separately.
- Do not broaden scope to Product Catalog, Inventory, Purchasing, POS, sales, or stock movements.

## Task 1 — Confirm the Read-Only ARC-001 Baseline

**Task type:** Read-only architecture verification

### Work

Verify the current solution and record the findings without changing files:

- project boundaries and project references;
- `ApplicationDbContext` inheritance and location;
- SQL Server and EF Identity registration in `AddInfrastructure`;
- absence of Generic Repository, generic `IUnitOfWork`, alternate context, business `DbSet`, or migration framework;
- `ApplicationUser.IsActive`, `IdentityRole`, EF Identity stores, and authentication workflow registration;
- `InitialAdminProvisioner` transaction and SQL Server `sp_getapplock` behavior;
- Web and Seed startup for absence of `Database.Migrate()` and automatic Seed invocation;
- existing migration and model snapshot identity;
- existing Identity Foundation and AUTH-003 SQL Server test guards;
- current worktree state so unrelated changes are not attributed to ARC-001.

### Acceptance

- A read-only baseline is documented with exact relevant file paths and findings.
- No source, test, project, package, migration, or database file is changed.
- No build, test, Seed, migration command, or database connection is used.

**Depends on:** None

## Task 2 — Verify Project and Persistence Boundaries

**Task type:** Read-only verification

### Work

Check that the Option B boundary is already represented in the repository:

- Domain and Application have no EF Core project or package dependency;
- EF Core and SQL Server configuration remain in Infrastructure;
- `ApplicationDbContext` is the only persistence context used for Identity and future approved business persistence;
- Web and Seed consume Infrastructure registration without taking EF ownership;
- no repository or Unit of Work abstraction is registered or used.

### Acceptance

- Findings confirm whether a concrete project-reference or persistence-boundary gap exists.
- If no gap exists, no implementation or test task is added for this invariant.
- If a gap exists, stop and record the exact gap and required separately approved scope; do not make a speculative source or test change in ARC-001.

**Depends on:** Task 1

## Task 3 — Verify Existing EF Core Conventions

**Task type:** Read-only convention review

### Work

Review existing persistence usage only. Do not add Infrastructure code, sample operations, helpers, repositories, query services, or unused abstractions.

Confirm whether existing code demonstrates where applicable:

- async EF APIs;
- cancellation-token propagation;
- `AsNoTracking` for read-only queries;
- materialized or projected results instead of exposing `IQueryable` across Application/Web boundaries;
- save ownership in the business-operation or persistence-service boundary;
- explicit transactions using the same scoped context and connection only for atomic operations.

Pay special attention to `InitialAdminProvisioner` and `ActiveUserCookieEvents` without changing or duplicating their behavior.

### Acceptance

- The convention review is documented.
- No Infrastructure, Domain, Application, or Web code is changed.
- Any concrete defect is recorded for separate review and approval; no speculative fix or placeholder framework is added.

**Depends on:** Task 1

## Task 4 — Verify Test and SQL Server Safety Gates

**Task type:** Read-only test review

### Work

Review existing unit and integration coverage before considering test changes:

- existing Identity/context service-registration tests;
- existing `ApplicationUser.IsActive` model coverage;
- existing authentication and provisioning tests;
- `SqlServerFactAttribute` and `IdentityWebApplicationFactory` isolation behavior;
- `AUTH003_APPROVED_TEST_CONNECTION` and `Auth003SqlServerFactAttribute` isolation behavior;
- test-owned cleanup and migration-state checks;
- whether a proposed assertion would duplicate source inspection or existing tests.

### Acceptance

- Existing test coverage is mapped to concrete verification risks.
- No test is added merely to restate source or architecture inspection.
- A test task is authorized only for a concrete gap that existing tests and source inspection cannot cover.
- No test project, test package, test database, migration, or database operation is created or used.

**Depends on:** Task 1

## Task 5 — Conditional Minimal Test Addition

**Task type:** Conditional implementation/test task

### Work

Only if Task 4 identifies a concrete, measurable test gap:

- update the existing relevant test file;
- verify one direct behavior or architecture invariant;
- preserve existing test frameworks and guard attributes;
- make no package, project, repository, Unit of Work, DbContext, or placeholder-persistence changes;
- use the smallest existing test location and selector.

Do not add tests for coverage already supplied by source review or existing tests.

### Acceptance

- The concrete gap and test location are documented.
- The change stays in an existing test file or the smallest approved existing test project scope.
- No new package or project is added.
- No generic repository, generic Unit of Work, new context, business entity, mapping, or speculative abstraction is introduced.
- The targeted test is not run until the normal plan approval and proportional verification phase are reached.

**Depends on:** Task 4

## Task 6 — Review and Document a Concrete Production Defect

**Task type:** Read-only defect review and approval request

### Work

Only if Tasks 1–3 identify a concrete production defect within the approved persistence foundation:

- identify the affected file and relevant code location;
- document the current behavior and the expected behavior;
- explain why the defect violates the approved ARC-001 specification;
- describe the smallest proposed correction and its intended persistence-boundary scope;
- preserve Domain and Application EF independence;
- preserve `ApplicationUser`, `IdentityRole`, Identity EF stores, authentication behavior, `InitialAdminProvisioner`, its SQL application lock, the existing migration, and the model snapshot;
- do not introduce an entity, mapping, repository, Unit of Work, separate context, package, or project change as part of the proposed review record.

Do not modify production code in this task. Submit the documented defect and proposed correction for separate review and explicit approval before implementation.

A defect requiring migration, entity, mapping, Identity, or transaction redesign must be deferred to a separately approved feature or plan.

### Acceptance

- The affected file, current behavior, expected behavior, and specification conflict are explicitly documented.
- The proposed correction is minimal, directly tied to the approved ARC-001 boundary, and free of speculative abstractions.
- No production code or test file is modified.
- No migration is generated or applied.
- No package or project is added or changed.
- Existing Identity, `InitialAdminProvisioner`, SQL application-lock, migration, and snapshot behavior remain unchanged.
- Implementation is not begun until separate explicit approval is obtained.

**Depends on:** Tasks 1–3

## Task 7 — Proportional Build and Database-Free Verification

**Task type:** Verification, conditional on actual changes

### Work

Use verification proportional to the actual source or test changes made.

- If no source or test file changed, no build or test run is required; the documented read-only verification is sufficient.
- If an isolated source or unit-test file changed, run the smallest affected build or targeted test selector.
- If an existing integration-test file changed, run only relevant database-free integration coverage unless separately approved SQL Server verification is within scope.
- Use a full solution build only when the scope of the change makes it necessary, such as project-reference or solution-wide dependency changes.
- Do not run SQL-gated tests unless separate target approval is obtained and the exact existing guard is satisfied.

### Acceptance

- Verification scope matches the actual change.
- SQL-gated tests remain skipped or deferred unless separately approved.
- No build or test run is claimed when no actual change occurred.
- No migration, Seed, database update, or database-mutating test is performed.

**Depends on:** Tasks 5–6, if either is applicable

## Task 8 — Migration and Database Action Gate

**Task type:** Approval gate; no implementation or database action in ARC-001

### Work

Verify and record that no migration or database action is required for ARC-001.

Do not:

- run `dotnet ef migrations add`;
- edit or regenerate migration/designer/snapshot files;
- call `Database.Migrate()` or `EnsureCreated`;
- update or seed a database;
- run Seed;
- execute database-backed tests against an unapproved target.

If a future approved business entity or model change requires migration work, create a separate reviewed plan/tasks package for that work and obtain exact target/action approval.

### Acceptance

- `20261128205347_IdentityFoundationInitial` and `ApplicationDbContextModelSnapshot.cs` remain unchanged.
- No migration or database action is performed.
- Separate approval is documented before any future migration or SQL-backed test action.

**Depends on:** Task 1

## Task 9 — Final Read-Only Completion Review

**Task type:** Read-only completion review

### Work

Record the final ARC-001 state:

- no Generic Repository or generic `IUnitOfWork` was introduced;
- no alternate `DbContext`, provider, business entity, or EF mapping placeholder was introduced;
- `ApplicationDbContext` remains the persistence boundary in Infrastructure;
- existing Identity, provisioning, migration, and SQL lock behavior remain unchanged unless a separately approved change exists;
- any test or source change is limited to a documented concrete gap;
- proportional verification was completed only for actual changes;
- database-gated work and migration actions remain deferred unless separately approved.

### Acceptance

- ARC-001 completion is satisfied through documented read-only verification if no implementation gap required source or test changes.
- No prohibited change or database action occurred.
- Every deferred SQL test, migration action, and database operation is identified explicitly.

**Depends on:** Tasks 1–8

## 10. Task Dependency Summary

1. Task 1: read-only baseline — required first.
2. Tasks 2–4: read-only boundary, convention, and test-gap reviews.
3. Task 5: conditional test addition only after a concrete gap.
4. Task 6: conditional production correction only after a concrete defect.
5. Task 7: proportional verification after actual source/test changes.
6. Task 8: migration/database safety gate; no action in ARC-001.
7. Task 9: final read-only completion review.

## 11. Implementation Completion Criteria

ARC-001 is complete when:

- the approved Option B architecture is confirmed or a concrete defect is separately scoped;
- no Generic Repository, generic `IUnitOfWork`, alternate context, business entity, or EF mapping placeholder is introduced;
- existing Identity behavior, `InitialAdminProvisioner`, SQL application lock, migration, and model snapshot remain unchanged;
- test additions exist only for a concrete verification gap;
- source changes exist only for a concrete approved defect;
- build and test work matches actual changes, with no unnecessary full-suite run;
- no migration or database action occurred;
- database-gated verification remains unperformed unless separately approved; and
- completion is documented through the task results and final read-only review.
