# Clothing Store ERP – Project Requirements

## 1. Project Overview

A web-based ERP system designed to manage a small clothing store.

The system will initially support:
- One physical branch.
- In-store sales through a Point of Sale (POS).
- Egyptian Pound (EGP) as the default currency.

The goal is to build a maintainable system that handles products, purchasing, inventory, sales, and basic reports.

## 2. Technology Stack

- C#
- ASP.NET Core MVC
- Entity Framework Core
- SQL Server
- ASP.NET Core Identity
- xUnit

## 3. Functional Modules

### 3.1 Product Management

The system should allow users to:
- Add, edit, view, and deactivate products.
- Assign products to categories.
- Define product variants based on size and color.
- Assign a unique SKU to each variant.
- Assign a barcode to each variant.
- Define purchase and selling prices.

### 3.2 Category Management

- Create, edit, and view product categories.
- Organize clothing products into categories.

### 3.3 Size and Color Management

- Manage available sizes.
- Manage available colors.
- Associate sizes and colors with product variants.

### 3.4 Supplier Management

- Add and edit suppliers.
- View supplier information.
- View purchasing history for each supplier.

### 3.5 Purchasing

- Create purchase invoices.
- Select a supplier.
- Add product variants and quantities.
- Record purchase prices.
- Confirm received purchases.
- Update inventory through stock movements after purchase confirmation.

### 3.6 Inventory Management

- Track stock quantities for each product variant.
- Record all inventory changes through Stock Movements.
- Increase stock after confirmed purchases.
- Decrease stock after completed sales.
- Support manual stock adjustments with recorded reasons.
- Display current stock quantities.

### 3.7 Point of Sale (POS)

The POS should allow the cashier to:
- Search for products by name, SKU, or barcode.
- Select the required size and color.
- Add items to a sales cart.
- Change item quantities.
- Calculate subtotal, discount, and total.
- Record payment information.
- Complete a sale and generate a sales invoice.
- Update inventory after successful sale completion.

### 3.8 Reports

The system should provide basic reports:
- Daily sales.
- Monthly sales.
- Best-selling products.
- Current inventory.
- Low-stock products.
- Purchase history.
- Basic sales and profit reports.

Profit calculations must use an explicitly approved inventory costing method.

## 4. Architecture Requirements

- Use a simplified Clean Architecture approach.
- Use a Modular Monolith architecture.
- Separate Domain, Application, Infrastructure, and Web responsibilities.
- Keep business logic outside Controllers.
- Use Dependency Injection.
- Use database transactions for critical operations.
- Maintain an auditable inventory movement history.
- Apply appropriate validation and error handling.
- Include automated tests for important business rules.

## 5. Initial Business Rules

Confirmed decisions:
- The system supports one branch.
- Sales are performed through an in-store POS.
- The default currency is EGP.
- Inventory is tracked at the product variant level.

No additional business rules should be assumed without confirmation.

## 6. Pending Business Decisions

The following decisions require clarification before implementation:

1. Tax/VAT: Is tax applied to sales? If yes, what rate?
2. Inventory costing: FIFO or Weighted Average?
3. Sales returns and exchanges: Should they be supported?
4. Purchase returns: Should they be supported?
5. Invoice numbering: What numbering format should be used?
6. Discounts: Who can apply discounts, and are there limits?
7. Payments: Cash only, or cash and card?
8. Partial payments: Are partial customer payments allowed?
9. Supplier balances: Should the system track unpaid supplier invoices?
10. Negative stock: Should selling be blocked when available stock is insufficient?
11. Low-stock alerts: Should each variant have its own minimum stock level?

Do not implement assumptions for these pending decisions.

## 7. Development Approach

Development should follow incremental phases.

Each phase must include:
- Requirements review.
- Technical design.
- Implementation plan.
- Code implementation.
- Testing.
- Build verification.

Do not generate the entire system in one step.

Prioritize correctness, maintainability, and clear business logic over unnecessary complexity.