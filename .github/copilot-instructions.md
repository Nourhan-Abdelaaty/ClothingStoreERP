# GitHub Copilot Instructions

## Project Overview
We are building a Clothing Store ERP system for a small clothing store.

## Confirmed Business Decisions
- The system supports one branch only.
- Sales are handled through an in-store Point of Sale (POS).
- The default currency is EGP (Egyptian Pound).

Do not assume additional business rules unless they are explicitly documented or confirmed.

## Technology Stack
- ASP.NET Core MVC
- C#
- Entity Framework Core
- SQL Server
- ASP.NET Core Identity
- xUnit for automated testing

## Architecture Guidelines
- Use a simplified Clean Architecture approach.
- Follow a Modular Monolith architecture.
- Keep business logic outside Controllers.
- Use Dependency Injection.
- Keep responsibilities separated between Domain, Application, Infrastructure, and Web layers.
- Avoid unnecessary complexity and abstractions.

## Domain Guidelines
- A Product represents the general clothing item.
- A ProductVariant represents a specific combination of size and color.
- Each variant can have its own SKU and barcode.
- Inventory must be tracked at the ProductVariant level.
- Stock changes must be recorded through Stock Movements.
- Do not modify stock quantities directly without an auditable business operation.

## Development Rules
- Understand the existing project structure before making changes.
- Analyze the task and propose an implementation plan before significant changes.
- Do not modify unrelated files.
- Do not invent missing business requirements.
- Prefer simple, maintainable, and readable code.
- Follow SOLID principles where appropriate.
- Use database transactions for critical operations such as sales and purchases that affect inventory.
- Add appropriate validation and error handling.

## Feature-Based Spec-Driven Development Documentation
- Organize feature documentation under `docs/specs/`, with one folder per defined feature named `[FEATURE-ID]-[FEATURE-NAME]`.
- Keep each feature's `spec.md`, `plan.md`, and `tasks.md` together in its feature folder; do not create documentation for undefined features.
- Do not create `tasks.md` until that feature's specification and plan have been reviewed and approved.
- Do not begin implementation until the feature's specification, plan, and tasks are reviewed and approved; during implementation, work on one task at a time and use the approved documents as the source of truth.
- When requirements change, update the specification first and identify the impact on the plan and tasks. Do not invent requirements or silently make Product Owner decisions.

## Testing and Verification
- Add or update unit tests for business logic.
- Run the relevant tests after implementation.
- Build the solution to verify compilation.
- Report any errors that could not be resolved.

## AI Agent Behavior
- Explain the proposed changes before implementing them.
- Ask for clarification when an important business rule is missing.
- Never claim that code is tested unless the tests were actually executed.
- Summarize changed files, implementation decisions, and test results.

## Security
- Never expose passwords, API keys, connection strings, or other secrets.
- Do not use real customer or employee data in examples.