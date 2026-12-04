# Persistence & Data Access Foundation Specification

**Feature ID:** ARC-001  
**Status:** Proposed — specification review and approval required  
**Module:** Infrastructure / Persistence Foundation

## 1. Objective

Define a minimal, maintainable persistence foundation for the ClothingStoreERP .NET 10 modular monolith. Preserve the existing ASP.NET Core Identity persistence and migration history while establishing conventions for future approved business entities, EF Core access, transaction boundaries, migrations, and SQL Server integration tests.

This specification records an approved architectural direction, not implementation authorization. No code, packages, projects, migrations, or database changes are authorized by this document alone.

## 2. Project Context and Existing Foundation

The solution is organized into Domain, Application, Infrastructure, Web, UnitTests, and IntegrationTests. Infrastructure owns EF Core, SQL Server, Identity persistence, and its DI registration. Web and the standalone Seed host compose Infrastructure through `AddInfrastructure`.

The existing `ApplicationDbContext` is in `ClothingStoreERP.Infrastructure.Persistence` and derives from `IdentityDbContext<ApplicationUser, IdentityRole, string>`. Identity EF stores use this context. The existing migration `20261128205347_IdentityFoundationInitial` and `ApplicationDbContextModelSnapshot` represent the approved Identity schema, including `ApplicationUser.IsActive`.

The current `InitialAdminProvisioner` performs its Identity provisioning operation within an explicit transaction and coordinates concurrency with a SQL Server transaction-owned application lock. Those behaviors are established dependencies, not targets for redesign.

## 3. Approved Architectural Decisions

1. `ApplicationDbContext` remains the initial persistence boundary and the single context for Identity and future approved business persistence unless a separate context is later justified by a demonstrated requirement and approved architectural change.
2. EF Core, SQL Server, migrations, and provider-specific implementation details remain in Infrastructure. Domain and Application must not reference EF Core.
3. Do not introduce a Generic Repository or a generic `IUnitOfWork` interface in ARC-001.
4. Feature-specific persistence or query abstractions may be introduced in a later feature when an actual use case justifies the boundary. Do not add empty or speculative abstractions.
5. Repositories or persistence services must not independently call `SaveChangesAsync` in a way that fragments an operation that must be atomic.
6. Do not expose `IQueryable` across Application or Web boundaries as a general data-access contract. Return a materialized result or a focused application-facing contract instead.
7. Use asynchronous EF Core operations for database I/O and propagate the caller's `CancellationToken` through the persistence call chain.
8. Use `AsNoTracking` for read-only EF queries where entity tracking is not needed. Queries that intentionally update tracked entities may use tracking.
9. The operation that owns a persistence workflow owns when changes are saved. A scoped `ApplicationDbContext` provides EF Core's change tracking and save boundary; it is not wrapped in a generic Unit of Work abstraction by this feature.
10. When multiple database operations must commit or roll back together, use an explicit transaction on the same scoped `ApplicationDbContext`, connection, and transaction participant set. Do not create another context or connection for part of that atomic operation.
11. Preserve the existing Identity `UserManager`/store persistence behavior. `UserManager` operations can persist through the EF Identity store themselves; a future operation combining Identity and other database writes must coordinate them through the same context and transaction where atomicity is required, rather than assuming a custom save abstraction automatically controls Identity saves.
12. Continue to register `ApplicationDbContext` and Infrastructure services through the existing Infrastructure DI extension. Context lifetime remains scoped per request/operation as provided by the existing `AddDbContext` registration.
13. Preserve SQL Server as the configured provider. Adding a provider abstraction or another database provider is not part of this feature.

## 4. Functional and Technical Requirements

### FR-1: Persistence ownership and context responsibilities

- Infrastructure owns `ApplicationDbContext`, EF model configuration, provider configuration, migrations, and persistence implementations.
- Domain defines business entities and invariants without referencing EF Core or persistence infrastructure.
- Application defines use cases and may define a focused persistence port only when an approved use case requires it; Application must not depend on Infrastructure or EF Core.
- Web composes services and handles HTTP concerns. Controllers must not become the home for EF query or persistence logic.
- Identity remains part of the existing context and Infrastructure registration. Do not move Identity persistence into Domain or introduce a parallel Identity context.

### FR-2: Adding approved business entities

- Add an entity to persistence only as part of an approved business feature with an explicit domain model and requirements. ARC-001 does not define business entities.
- Add each entity's EF mapping as an Infrastructure-owned `IEntityTypeConfiguration<TEntity>` in a persistence configuration area, organized consistently with the owning feature where practical.
- Apply configurations centrally from `ApplicationDbContext.OnModelCreating` (for example, assembly scanning or explicit application) after preserving base Identity model configuration. Whichever mechanism is selected must reliably apply all intended configurations and remain discoverable to model and migration review.
- Mapping code must express only approved persistence constraints and relationships; it must not silently decide missing business rules.
- Do not create placeholder entities, empty configuration classes, or generic configuration frameworks.

### FR-3: Async access, cancellation, and query tracking

- Database I/O uses async EF Core APIs where available; do not synchronously block on asynchronous database work.
- Accept and propagate `CancellationToken` from the request or caller through application/persistence boundaries to EF operations. Operations without a cancellable caller may use an optional/default token at the public boundary, but must pass the effective token onward.
- Read-only queries use `AsNoTracking` when materializing entities and tracking provides no value. Use direct projection to the required result shape when appropriate so unneeded columns/entities are not loaded.
- Do not return deferred EF queries or `IQueryable` to Web or other callers as the general query contract. Materialize results within Infrastructure or behind a focused feature query contract.
- Tracking behavior must be intentional: tracked entities are appropriate when the operation will modify them and persist those changes through the owning context.

### FR-4: SaveChanges ownership and persistence boundaries

- Keep `SaveChangesAsync` calls within the Infrastructure operation/service that owns persistence for the use case, or within a later, explicitly approved feature-specific persistence abstraction.
- A repository, if justified later, must stage changes or participate in the owning operation's save boundary; it must not commit each entity independently where a multi-entity operation requires atomicity.
- Avoid broad `SaveChangesAsync` calls from Web controllers and avoid implicit persistence hidden in entity getters, setters, or unrelated service calls.
- Do not add a generic `IUnitOfWork` merely to forward `DbContext.SaveChangesAsync`.
- Identity operations through `UserManager` may save using their configured store. Operations that combine Identity writes with other data must account for those saves explicitly and use the same scoped context/transaction when atomicity is required.

### FR-5: Transaction boundaries and atomic operations

- An operation involving multiple persistence steps that must succeed or fail together must use an explicit transaction and commit only after all required steps succeed; failures must not be reported as success.
- All EF and Identity work participating in that transaction must use the same scoped context/connection and transaction. Do not use parallel contexts to simulate one atomic operation.
- Transactions are scoped to the business/application operation, not automatically opened around every query or request.
- Transaction isolation, concurrency control, retry behavior, and provider-specific SQL must be selected for a concrete approved use case, not invented as global business policy in ARC-001.
- Preserve the existing `InitialAdminProvisioner` transaction behavior and its transaction-owned SQL Server application lock. Do not replace, relocate, or weaken that coordination as part of the persistence foundation.
- Future critical workflows such as a POS sale and its sale items and inventory movements must define their own atomic boundary under their approved feature specification. This document does not define sale, stock, or inventory rules.

### FR-6: Dependency Injection

- Keep Infrastructure persistence registrations in the existing Infrastructure DI extension and have Web/Seed composition roots call that extension with their configured connection string.
- Register the context using the existing scoped `AddDbContext` lifetime. Infrastructure persistence services, if introduced for an approved use case, must use compatible scoped lifetimes when they depend on the context.
- Do not add duplicate context registrations or configure a separate provider/context without an approved demonstrated need.
- Do not move provider setup or EF registration into Domain or Application.

### FR-7: Migrations and schema change control

- Keep EF migrations and the model snapshot in the existing Infrastructure persistence migration area for the existing context.
- Preserve `20261128205347_IdentityFoundationInitial` and its model snapshot. Do not regenerate, rewrite, remove, or rebase this baseline migration as part of ARC-001.
- Future approved model changes must use a new additive migration generated from the intended context/model and reviewed alongside its designer metadata and updated model snapshot. The review must confirm that only intended schema changes are present and that the migration does not accidentally alter Identity schema or unrelated tables.
- Migration creation and application are separate actions. Migrations must be explicitly generated and reviewed; application must target an explicitly identified database and have explicit approval.
- Never invoke `Database.Migrate()` automatically during normal Web startup. ARC-001 does not authorize applying migrations or changing any database.
- A design-time context factory or tooling adjustment may be proposed only if actual migration tooling cannot create the existing context reliably; it must use standard configuration providers and must not embed connection data. It is not a prerequisite to add one pre-emptively.

### FR-8: SQL Server integration testing and database safety

- Use unit tests for domain/application behavior that can be tested without a database. Use integration tests for EF model configuration, SQL Server query translation/constraints, transaction behavior, and migration/model compatibility where relevant.
- Persistence integration tests must exercise the actual SQL Server provider for behavior that depends on SQL Server, including SQL-specific transaction/locking behavior. Do not treat repository mocks or a different provider as equivalent validation for SQL Server behavior.
- Preserve existing Identity Foundation and AUTH-003 isolated SQL Server test-target guards and explicit target-approval processes. Do not relax or bypass a guard to make a test run.
- Before any database-backed test that can write data, verify and obtain explicit approval for the exact isolated test database target, verify the expected schema/migration state read-only, use uniquely identifiable test-owned data, and clean it up. If the target or state is ambiguous, do not connect or write.
- Do not run migration commands, `Database.Migrate`, `EnsureCreated`, Seed, or other database-mutating setup as a side effect of test host startup. Any explicit migration test action requires separate target and action approval.
- Test fixtures must not use production or ordinary development databases. Keep credentials and full connection strings out of source, logs, test output, and reports.

### FR-9: Error handling and persistence boundary

- Persistence failures must not be translated into success-shaped outcomes or silently ignored. Preserve established application error mapping and report failures at the appropriate boundary without exposing credentials, connection strings, or sensitive database details.
- Catch only exceptions that the owning boundary can meaningfully handle; cancellation must remain distinguishable from ordinary persistence failure and be propagated where appropriate.
- Do not put database exception handling, connection management, or EF-specific concerns into Domain entities or Web controllers.
- Do not add a global persistence exception-swallowing policy or retry policy as part of this feature.

## 5. Identity Compatibility and Preserved Behavior

ARC-001 must preserve all existing Identity integration and behavior, including:

- `ApplicationUser` and `IdentityRole`, and the existing `ApplicationUser.IsActive` field/property contract.
- The current `IdentityDbContext<ApplicationUser, IdentityRole, string>` inheritance, Identity EF stores, and their use of `ApplicationDbContext`.
- Existing authentication, authorization, account status, cookie, password, lockout, Security Stamp, and provisioning behavior defined and implemented by AUTH-001, AUTH-002, and AUTH-003.
- The `InitialAdminProvisioner` operation's use of the shared context, explicit transaction, rollback behavior, and SQL Server transaction-owned application lock.
- The existing migration history, `IdentityFoundationInitial` migration, and `ApplicationDbContextModelSnapshot`.

No Identity redesign, Identity schema change, migration regeneration, change to Identity `SaveChanges` behavior, or change to the Identity test approval gates is authorized by ARC-001.

## 6. Explicitly Out of Scope

- Generic Repository implementation or interface.
- Generic `IUnitOfWork` implementation or interface.
- Product Catalog, Inventory, Purchasing, POS, Sales, Stock Movement, or other business feature implementation.
- Business entities or persistence mappings that have not been defined and approved by their feature specifications.
- Separate `DbContext` instances without a demonstrated and approved need.
- New database providers, NuGet packages, projects, or test frameworks. Any later proposal must justify the need and receive separate approval.
- Identity redesign, authentication or authorization changes, Identity schema changes, or changes to the existing provisioning transaction/application lock.
- Migration generation/application, database updates, data seeding, and running Seed.
- Automatic migration or database initialization during Web or test-host startup.
- A global retry, caching, audit, soft-delete, outbox, or multi-tenancy framework; these require their own demonstrated use case and approval.

## 7. Acceptance Criteria

Acceptance is divided into specification/documentation acceptance and executable implementation acceptance. The latter applies only after this specification and a subsequent implementation plan/tasks have been reviewed and approved.

### 7.1 Specification and documentation acceptance

- The approved specification records Option B: `ApplicationDbContext` is the initial persistence boundary; EF Core and SQL Server remain in Infrastructure; no Generic Repository or generic Unit of Work is introduced.
- It defines ownership for context, entity mappings, async access, cancellation, query tracking, save boundaries, transactions, DI, migrations, error handling, and SQL Server testing.
- It explicitly preserves Identity stores/behavior, the existing migration and model snapshot, and the `InitialAdminProvisioner` transaction and SQL application lock.
- It states that migrations are explicit and reviewed, Web startup does not auto-migrate, and no database update is authorized by ARC-001.
- It preserves the existing isolated SQL Server test-database approval gates and distinguishes unit tests from provider-specific integration tests.
- It defines measurable boundaries for introducing a future feature-specific abstraction and does not create placeholder abstractions or business requirements.
- No plan, tasks, implementation, package, project, migration, or database action is treated as approved solely by specification acceptance.

### 7.2 Executable implementation acceptance (future approved implementation only)

- Domain and Application project references and source contain no EF Core dependency; EF Core and SQL Server registrations/configuration remain in Infrastructure.
- `ApplicationDbContext` continues to use `IdentityDbContext<ApplicationUser, IdentityRole, string>` and resolves with the existing Identity stores and services.
- Existing authentication/authorization regression tests pass without changes to their approved behavior. Tests verify the existing provisioning flow still uses a shared-context transaction and SQL Server lock behavior; database-backed test execution retains its explicit target gate.
- No Generic Repository or generic `IUnitOfWork` types, registrations, or placeholder frameworks are introduced. Any feature-specific persistence abstraction has a documented concrete use case and does not expose general `IQueryable` across Application/Web boundaries.
- Database access uses asynchronous APIs and passes the effective cancellation token; read-only queries use no-tracking where appropriate, and query results are projected/materialized at the owning boundary.
- `SaveChangesAsync` is owned by the use-case persistence operation; operations that require atomicity use one scoped context/connection and an explicit transaction. Tests demonstrate rollback/no partial success for the in-scope atomic operation without altering existing Identity semantics.
- Approved entity configurations are applied by the context, and model tests verify required mappings. No unapproved entities or schema rules are added.
- Any generated migration is additive, reviewed against its designer and model snapshot, contains only approved schema changes, and preserves the existing Identity migration/history. No database is updated unless exact target and action approval are separately granted.
- SQL Server integration tests run only against an explicitly approved isolated test target, verify its identity and expected migration state before writes, clean test-owned data, and do not mutate a production or ordinary development database.
- No `Database.Migrate()`, `EnsureCreated`, Seed, or other database mutation runs automatically during normal Web or integration-test host startup.
- Build and relevant unit/integration tests pass after implementation; reports state clearly which gated SQL Server tests were not run.

## 8. Dependencies and Authority

This specification builds on, and does not supersede, the existing approved decisions in:

- `docs/specs/AUTH-001-Identity-Foundation/spec.md` and its implementation plan for Identity policy, context ownership, and explicit migration application.
- `docs/specs/AUTH-002-Initial-Admin-Provisioning/spec.md` and its plan for `InitialAdminProvisioner`, the existing reviewed/applied Identity migration, transaction behavior, SQL Server application lock, and explicit test-target safety.
- `docs/specs/AUTH-003-Login-Logout/spec.md` and its plan for the established authentication/authorization and SQL Server test-gate behavior.
- `docs/specs/LOC-001-Application-Localization/spec.md` and its plan for the existing project boundaries and reuse of approved database gates; ARC-001 introduces no localization persistence.
- `.github/copilot-instructions.md` for the simplified Clean Architecture, modular monolith, DI, transaction, no-invented-business-rule, and feature-based SDD requirements.

If any persistence implementation detail appears to require changing an established Identity policy, migration, database approval gate, or business rule, stop and obtain the appropriate specification review and explicit approval before proceeding.

## 9. Unresolved Questions

No unresolved business rule is required to decide the persistence pattern or write this foundation specification. Implementation-specific choices—such as the exact configuration-discovery mechanism, additional SQL integration-test fixtures, and migration command conventions—should be finalized in the reviewed ARC-001 plan after the specification is approved. They must not weaken the requirements above or introduce a new package, provider, business rule, or database mutation without separate approval.
