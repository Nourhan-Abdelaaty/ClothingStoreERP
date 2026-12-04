# Persistence & Data Access Foundation Implementation Plan

**Feature ID:** ARC-001  
**Status:** Proposed — implementation-plan review required  
**Specification:** `docs/specs/ARC-001-Persistence-Data-Access-Foundation/spec.md`  
**Architecture decision:** Option B — `ApplicationDbContext` as the persistence boundary

## 1. Objective

Implement only the minimal foundation needed to preserve and verify the approved Option B architecture. This plan does not implement Product Catalog, Inventory, Purchasing, POS, or other business persistence.

The approved specification establishes the following as requirements:

- `ApplicationDbContext` remains the initial and single persistence context.
- EF Core and SQL Server remain in Infrastructure.
- Domain and Application remain free of EF Core dependencies.
- No Generic Repository or generic `IUnitOfWork` is introduced.
- Feature-specific abstractions are deferred until an actual use case justifies them.
- Async EF operations, cancellation propagation, intentional tracking/no-tracking, scoped save ownership, and explicit atomic transactions are preserved.
- Existing ASP.NET Core Identity behavior and migration history remain unchanged.

## 2. Current-State Findings

### 2.1 Project boundaries

The solution contains Domain, Application, Infrastructure, Web, UnitTests, and IntegrationTests projects. Infrastructure references Application and Domain, Web references Application and Infrastructure, and the test projects reference the relevant source projects. [Infrastructure.csproj](src/ClothingStoreERP.Infrastructure/ClothingStoreERP.Infrastructure.csproj) · [Web.csproj](src/ClothingStoreERP.Web/ClothingStoreERP.Web.csproj) · [UnitTests.csproj](tests/ClothingStoreERP.UnitTests/ClothingStoreERP.UnitTests.csproj) · [IntegrationTests.csproj](tests/ClothingStoreERP.IntegrationTests/ClothingStoreERP.IntegrationTests.csproj)

No EF Core package or project reference belongs in Domain or Application. Their project files contain only the Domain/Application project relationships and framework settings. [Domain.csproj](src/ClothingStoreERP.Domain/ClothingStoreERP.Domain.csproj) · [Application.csproj](src/ClothingStoreERP.Application/ClothingStoreERP.Application.csproj)

### 2.2 Persistence context

`ApplicationDbContext` is already in `Infrastructure/Persistence` and derives from `IdentityDbContext<ApplicationUser, IdentityRole, string>`. It accepts typed context options and has no business `DbSet`, separate context, repository wrapper, or Unit of Work abstraction. [ApplicationDbContext.cs](src/ClothingStoreERP.Infrastructure/Persistence/ApplicationDbContext.cs)

There is no `IEntityTypeConfiguration<TEntity>`, `OnModelCreating` override, `DbSet` for future business entities, or empty persistence configuration framework. This is consistent with the approved spec: add entity configurations only with an approved business entity.

### 2.3 Infrastructure registration

`AddInfrastructure(connectionString)` registers:

- a scoped SQL Server `ApplicationDbContext`;
- `ApplicationUser` with the existing Identity password and lockout settings;
- `IdentityRole` and role support;
- `SignInManager` and EF Identity stores;
- `InitialAdminProvisioner` and authentication workflow implementations.

[DependencyInjection.cs](src/ClothingStoreERP.Infrastructure/DependencyInjection.cs)

No Generic Repository or generic Unit of Work registration exists. The existing registration already follows the scoped context pattern approved for ARC-001.

### 2.4 Identity and transaction behavior

`ApplicationUser : IdentityUser` has only the approved `IsActive` custom property. [ApplicationUser.cs](src/ClothingStoreERP.Infrastructure/Identity/ApplicationUser.cs)

`IdentityAuthenticationWorkflow` uses `UserManager` and `SignInManager`, resolves Username first and unique normalized Email second, and issues a non-persistent Identity sign-in only after active/Admin eligibility has been established. [IdentityAuthenticationWorkflow.cs](src/ClothingStoreERP.Infrastructure/Identity/IdentityAuthenticationWorkflow.cs)

`InitialAdminProvisioner` uses the existing context directly. It begins an explicit EF transaction, acquires a transaction-owned SQL Server `sp_getapplock`, coordinates role/account creation, and commits or rolls back safely. [InitialAdminProvisioner.cs](src/ClothingStoreERP.Infrastructure/Identity/InitialAdminProvisioner.cs)

The lock remains SQL Server-specific and must not be generalized or replaced. The resource name and transaction owner behavior must remain unchanged.

### 2.5 Web and Seed startup

The Web composition root reads `ConnectionStrings:DefaultConnection`, invokes `AddInfrastructure`, and configures the existing Identity cookie and `ActiveUserCookieEvents`. It does not call `Database.Migrate()` or invoke Seed. [Program.cs](src/ClothingStoreERP.Web/Program.cs)

The Seed host independently reads approved Web configuration and resolves `InitialAdminProvisioner`; it also does not migrate or initialize a database. [Seed/Program.cs](src/ClothingStoreERP.Seed/Program.cs)

### 2.6 Migration history

The existing migration `20261128205347_IdentityFoundationInitial` creates the approved standard Identity schema and `ApplicationUser.IsActive` column. The existing model snapshot records EF model `10.0.15` and the approved Identity entities. [IdentityFoundationInitial.cs](src/ClothingStoreERP.Infrastructure/Persistence/Migrations/20261128205347_IdentityFoundationInitial.cs) · [ApplicationDbContextModelSnapshot.cs](src/ClothingStoreERP.Infrastructure/Persistence/Migrations/ApplicationDbContextModelSnapshot.cs)

No migration is missing for ARC-001: the feature adds no business entity and authorizes no model change.

### 2.7 Existing SQL Server test gates

Identity Foundation tests require an exact approved local target identity of `localhost/ClothingStoreERP_IdentityFoundation_Test` with Windows Integrated Security. The `SqlServerFactAttribute` skips when that target is not configured. [IdentityFoundationTests.cs](tests/ClothingStoreERP.IntegrationTests/Authentication/IdentityFoundationTests.cs)

AUTH-003 uses a separate `AUTH003_APPROVED_TEST_CONNECTION` guard. It accepts only a local SQL Server target, a database name ending in `_Test`, and Windows Integrated Security. [Auth003WebApplicationFactory.cs](tests/ClothingStoreERP.IntegrationTests/Authentication/Auth003WebApplicationFactory.cs)

The current provisioning tests reuse the Identity Foundation SQL Server guard and perform test-owned cleanup. [InitialAdminProvisioningTests.cs](tests/ClothingStoreERP.IntegrationTests/Authentication/InitialAdminProvisioningTests.cs)

## 3. Scope and Implementation Boundary

### 3.1 In scope

- Verify and preserve the existing persistence/context boundary.
- Verify Infrastructure DI and EF/Identity store compatibility.
- Add only focused regression coverage needed to prevent future accidental introduction of a generic repository, generic Unit of Work, alternate context, or EF dependency in Domain/Application.
- Verify the existing async, no-tracking, transaction, migration, and test-database conventions without changing their behavior.
- Record migration/tooling gaps only as follow-up actions, not as implementation work.

### 3.2 No production-code change expected

At the current repository state, no production source change is expected for ARC-001. The current context, SQL Server registration, Identity EF stores, migration, and transaction implementation already satisfy the base Option B boundary.

If inspection finds a concrete gap, implementation must make the smallest change that addresses it and must not add placeholders or speculative abstractions.

Examples of changes that require explicit approval rather than this baseline plan:

- adding entity models or mappings;
- generating or applying any migration;
- changing `InitialAdminProvisioner` or its SQL application lock;
- changing Identity EF stores or `ApplicationDbContext` inheritance;
- adding a design-time factory;
- adding a package or project;
- introducing any feature-specific persistence abstraction or another context.

### 3.3 Out of scope

Unchanged from the approved specification:

- Generic Repository or generic `IUnitOfWork`.
- Product Catalog, Inventory, Purchasing, POS, sales, sale items, or stock-movement entities and rules.
- Business entities or mappings not already approved.
- Separate DbContexts without a demonstrated and approved need.
- New database providers or NuGet/test packages.
- Migration generation/application or database updates.
- Seed execution or account creation.
- Identity redesign or authentication-policy changes.
- Global retry, caching, audit, soft-delete, outbox, or multi-tenancy infrastructure.

## 4. Implementation Steps

Work one step at a time. Do not proceed to a database-gated step until its target approval is explicit.

### Step 1: Confirm read-only baseline

Verify the following before source edits:

- clean or documented worktree state;
- solution/project dependency boundaries;
- current context inheritance and DI registration;
- absence of startup migration calls and Seed invocation;
- migration and snapshot identity;
- existing test guards and database environment variables;
- absence of generic repository/Unit of Work types.

Verification: source review only. No build, test, migration command, or database connection is required for this step.

### Step 2: Add focused regression coverage only for a concrete verification gap

Do not add tests by default, and do not duplicate coverage already provided by existing tests or reliable read-only source inspection.

Add or update tests only when verification identifies a concrete gap that cannot be established from the current source and existing test suite. Prefer updating an existing test file rather than creating a new test project or persistence framework.

Before changing tests, verify whether the existing suite already covers the intended invariant, including:

- `ApplicationDbContext` and Identity service resolution;
- `ApplicationUser.IsActive` model shape;
- existing authentication and provisioning behavior;
- SQL Server target isolation and cleanup; or
- startup behavior that does not migrate or invoke Seed.

Do not add architecture assertions solely to restate source inspection, and do not add repository, Unit of Work, or placeholder-persistence tests. Any new test must directly verify a behavior or concrete regression risk identified in ARC-001 and must require no new package or project.

### Step 3: Harden context configuration without adding business framework code

Make no context code change unless verification identifies a concrete defect.

If a real defect is found, the only permissible ARC-001 production change must remain minimal and persistence-boundary focused. Do not add:

- generic repository or Unit of Work types;
- empty `IEntityTypeConfiguration` classes or assembly-scanning framework code;
- business entities or `DbSet` properties;
- a design-time factory unless migration tooling proves it necessary;
- alternate DbContext/provider registration.

Future `IEntityTypeConfiguration<TEntity>` conventions begin only with an approved entity feature.

### Step 4: Review existing code conventions read-only

Review the current Infrastructure and existing persistence calls only. No Infrastructure code, sample operation, helper, repository, query service, or unused abstraction is to be added as part of ARC-001.

Confirm through source inspection that the existing foundation follows these conventions where applicable:

- async EF APIs;
- caller cancellation-token propagation;
- `AsNoTracking` for read-only queries;
- materialized or projected results rather than exposed `IQueryable` across Application/Web boundaries;
- save ownership in the use-case or feature persistence operation;
- explicit transactions only where actual atomic operations require them.

No generic save wrapper is permitted.

This step must not alter `IdentityAuthenticationWorkflow`, `ActiveUserCookieEvents`, or `InitialAdminProvisioner`; they are completed and must be preserved. Any concrete defect found during review must be recorded for a separately approved scope rather than introducing speculative Infrastructure code here.

### Step 5: Add no migration in ARC-001

Do not run `dotnet ef migrations add`, do not edit migration files, do not change the snapshot, and do not apply a migration.

The implementation plan authorizes no migration action. A future migration step requires:

1. an approved business entity or model change;
2. a separately reviewed migration plan;
3. exact target database approval;
4. review of generated migration and snapshot diffs;
5. explicit approval to apply the migration.

Preserve `20261128205347_IdentityFoundationInitial` and `ApplicationDbContextModelSnapshot.cs` unchanged.

### Step 6: Proportional build and database-free verification

Build or test execution must correspond to the actual source or test changes made.

- If no source or test file changes are made, completion requires no build or test run; documented read-only architecture verification is sufficient.
- If a source or test file changes, run the smallest relevant build or test selector that verifies the change.
- If project references or package configuration change under a separately approved scope, verify the affected project build.
- Confirm Domain and Application have no EF Core dependency only when project files or references are changed or a concrete dependency gap is being verified.
- Run SQL-gated tests only through the explicit separate database approval process described in Step 7; do not run them merely to add test coverage.
- Do not escalate to a full solution build or full test suite solely because this plan exists or as a substitute for a targeted verification gap.

No database-backed test or database-mutating test should be run to make the implementation appear complete.

### Step 7: Database-gated verification, only after separate approval

Database-gated verification may include existing SQL-backed Identity/Provisioning tests, but only after all of the following:

- exact isolated test database identity is approved;
- local/Integrated Security/test-database conditions are verified;
- current migration state is checked read-only before test writes;
- test-owned fixtures use unique names and cleanup;
- no production or ordinary development database is targeted;
- no migration application or Schema mutation is hidden inside test setup.

The existing Identity Foundation guard or AUTH-003 guard must not be relaxed. If approval is absent or target identity is ambiguous, stop with the database-backed verification explicitly unrun.

## 5. Verification Strategy

### 5.1 Read-only inspection

- Project dependencies and assembly references.
- Context inheritance and EF model shape.
- Infrastructure registration and context lifetime.
- Identity store and `UserManager` usage.
- `InitialAdminProvisioner` transaction and lock behavior.
- Web/Seed startup for migration or Seed calls.
- Migration/snapshot baseline.
- Integration-test target guards.
- Absence of generic repository/Unit of Work patterns.

### 5.2 Unit verification

Use existing unit coverage for behavior that does not require SQL Server. Any ARC-001-specific test should verify a boundary or architecture invariant without mocking EF semantics in place of provider behavior.

Unit tests must not add a generic repository mock, a generic Unit of Work mock, or placeholder persistence abstractions.

### 5.3 Integration verification

Database-free integration tests verify DI resolution, Web host composition, middleware, authentication, and authorization without writing data.

SQL Server integration tests are required only for behavior that depends on actual SQL Server/provider semantics, especially:

- context/EF store resolution;
- migration-state checks;
- provisioning transaction and rollback behavior;
- SQL Server application-lock behavior;
- Active-account database reads and cookie invalidation.

These tests must remain behind their existing exact-target gates.

### 5.4 Build verification

Use the smallest relevant build and test verification for the actual source or test changes made.

- If no source or test file changes are made, no build or test run is required.
- For isolated source or unit-test changes, run the affected project build or targeted test selector.
- For integration-test changes, run only the relevant database-free integration coverage unless separately approved SQL Server verification is within scope.
- Use a full solution build only when the scope of the changes makes it necessary, such as project-reference or solution-wide dependency changes.

Report skipped database-gated tests explicitly and do not claim them passed.

## 6. Acceptance Mapping

| Requirement | Planned verification |
|---|---|
| Option B remains the persistence boundary | Inspect and test context resolution and Infrastructure ownership; no alternate context or generic wrappers |
| EF/SQL stay in Infrastructure | Inspect project/package references and source; verify Domain/Application have no EF dependency |
| No Generic Repository or Unit of Work | Source review and focused test/assertion; no new abstractions |
| Future abstractions remain feature-specific | No abstraction added; plan requires concrete approved use case before future introduction |
| Async/cancellation convention | Source review of future Infrastructure boundaries and existing async EF calls; no placeholder framework |
| Read-only tracking convention | Existing and future direct EF queries reviewed for `AsNoTracking`; no general `IQueryable` contract |
| Save ownership | Verify persistence operations call save explicitly at the owning operation; no repository-level save wrapper |
| Transaction safety | Preserve and run/inspect existing provisioning transaction and lock tests only through approved SQL targets |
| Identity compatibility | Context, stores, `UserManager`, `RoleManager`, authentication workflow, ActiveUserCookieEvents, and provisioning checks |
| Migration safety | Preserve migration/snapshot; no generate/apply action; read-only migration-state assertions only where approved |
| Test isolation | Verify exact target guards, `_Test` naming, Integrated Security, cleanup, and skip behavior |
| Maintainability | Keep no speculative abstraction; future entity/configuration work belongs in the approving business feature |

## 7. Separate Approval Gates

The following actions are not authorized by this plan:

- migration generation;
- migration editing or snapshot regeneration;
- migration application or `Database.Migrate()`;
- `EnsureCreated`;
- any database schema update;
- Seed execution or initial Admin creation;
- database-backed test execution against an unapproved target;
- database writes or account fixtures outside an approved isolated test target;
- package or project changes;
- adding a second DbContext;
- adding generic or feature-specific repositories when no concrete use case exists;
- adding an entity or EF configuration without an approved business feature;
- changing `InitialAdminProvisioner`, its SQL lock, or Identity behavior.

Before a migration or database-mutating action, the exact target and action must be explicitly approved separately. Before a SQL-backed test run, verify the exact target against the appropriate existing guard.

## 8. Assumptions

- The approved ARC-001 specification remains authoritative and this plan introduces no additional business rule.
- The existing Identity migration and snapshot are not to be regenerated or altered.
- The existing migration has been applied only to the approved isolated test database, as recorded in the AUTH-002 plan; ARC-001 makes no claim that it exists on development or customer databases.
- The existing SQL Server test guards are requirements, not optional test conveniences.
- The current context/DI implementation is the baseline and should change only for a verified defect or a separately approved model change.
- No test package or test project is needed solely for ARC-001.
- Future entity configuration follows only an approved business feature, at which point migration and mapping changes require new scope approval.

## 9. Risks

- **Documentation drift:** the ARC-001 specification is marked `Proposed` in the file even though the user has approved it. The plan treats the user approval as controlling and does not alter specification status, as requested.
- **Stale AUTH documentation:** older AUTH-001/AUTH-002 plan text can appear to predate existing implementation or migration state. The implementation plan uses current source plus the most recent approved status and does not assume source is absent when the migration and provisioner now exist.
- **Over-engineering:** adding repository, Unit of Work, or configuration framework code would contradict the approved architecture and spec.
- **Identity/transaction coupling:** introducing another context or connection could split `UserManager`, the EF store, and explicit provisioning transaction work.
- **SQL lock correctness:** changing `InitialAdminProvisioner` or test setup could invalidate the existing SQL Server concurrency behavior.
- **Test-target safety:** environment fallback or test host configuration could connect to ordinary development or production data; existing guards must remain exact and explicit.
- **Migration/history risk:** regenerating or adding a migration from the baseline may alter or duplicate Identity schema.
- **False test confidence:** mock-only repository tests would not validate EF SQL translation or SQL Server transaction behavior.

## 10. Completion Criteria

ARC-001 is complete when the approved read-only architecture verification is documented and no prohibited change or database action occurred.

Completion is satisfied by documented source inspection when no implementation or test gap requires a change. It does not require a build or test run merely for plan completion.

Completion must confirm:

- no generic repository or Unit of Work abstraction is present or added;
- no new separate DbContext or provider is added;
- no business entity or EF mapping placeholder is added;
- existing Identity/context/DI behavior remains unchanged or is demonstrably preserved by reliable source inspection and any actual targeted regression coverage;
- existing migration and model snapshot remain unchanged;
- no startup migration or Seed call is introduced;
- build/unit/database-free verification is performed only when proportionate to an actual source or test change;
- database-gated work remains not run unless separately approved;
- every deferred SQL test and unperformed migration/database action is reported explicitly.
