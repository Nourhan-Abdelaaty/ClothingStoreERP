# Screen-Based Roles & Permissions — Specification

**Feature ID:** AUTH-004  
**Folder:** `docs/specs/AUTH-004-Roles-And-Permissions/`  
**Status:** Draft — Pending Approval (No Code Changes Yet)  
**Scope:** Simple, screen-level **Roles & Permissions** management across all ERP screens (`en-US` LTR / `ar-EG` RTL).  
**Builds On:** `AUTH-001`, `AUTH-002` (Initial Admin Provisioning `/seed`), `AUTH-003`, `MVP-05` (User Management), `APP-001` (Sidebar Navigation).

---

## 1. Objective

Keep authorization **simple, clear, and fully controllable from the UI** — no complex micro-permissions and no unwanted pre-seeded roles:

1. **Initial Seed (`/seed`):** When creating the first user, automatically ensure the `Admin` role exists with access to **all screens** and assign it to that first user. **No other default roles are seeded.**
2. **Roles & Permissions Screen (`/Roles`):** Admin can create new roles/permission profiles with any name, and simply check/uncheck which **screens** (matching the Sidebar menu) belong to that role.
3. **Users Screen (`/Users`):** When creating or editing a user, select their role from the roles created in `/Roles`.
4. **Sidebar & Access Enforcement:** When a user logs in, **only the screens allowed for their role** appear in the Sidebar (and Sidebar search). Directly visiting any unauthorized screen URL returns `403 Access Denied`.

---

## 2. How It Works (Simple Model)

- **Standard Identity Storage:** Uses existing `AspNetRoles` and `AspNetRoleClaims` (`ClaimType = "screen_permission"`, `ClaimValue = <screen-key>`).
- **Minimal Role Metadata:** Only `IsSystemRole` (to lock/protect the `Admin` role) and optional `Description` — no bloated permission tables.
- **One Screen Key = Full Access to That Screen:** If a role has access to a screen (e.g., `فواتير المبيعات` / `Sales Invoices`), the user can open that screen and perform its normal actions (list, create, edit, details, approve, cancel).
- **Admin Role Protection:** The seeded `Admin` role always has access to **every screen** (cannot be deleted or stripped of permissions).
- **Always-Available Pages (Any Signed-In User):**
  - `Home/Index` (الرئيسية / Dashboard)
  - `Home/UserGuide` (دليل الاستخدام)
  - `Account/ChangePassword` (تغيير كلمة المرور)
  - `Account/Logout` (تسجيل الخروج)

### Key Existing Gap to Fix
- `src/ClothingStoreERP.Infrastructure/Identity/IdentityAuthenticationWorkflow.cs:45` currently blocks sign-in for anyone not in `"Admin"`. It must be updated to allow **any active user** (`user.IsActive == true`) to sign in.
- `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs:267` currently wraps all modules inside `if (user.IsInRole("Admin"))`. It must filter **each individual item** by its screen permission and hide empty groups.

---

## 3. Complete Screen List (1-to-1 With Sidebar)

Every screen in the checklist matches the exact items in `SidebarNavigation.cs`:

### Sales & POS (المبيعات ونقطة البيع)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.sales.pos` | نقطة البيع / POS | `Pos`, `CompletePos`, `LookupVariant`*, `SearchVariants`* |
| `screen.sales.invoices` | فواتير المبيعات / Sales Invoices | `Invoices`, `CreateInvoice`, `EditInvoice`, `InvoiceDetails`, `ApproveInvoice`, `CancelInvoice`, `LookupVariant`*, `SearchVariants`* |
| `screen.sales.returns` | مرتجعات المبيعات / Sales Returns | `Returns`, `CreateReturn`, `ReturnDetails`, `LookupVariant`*, `SearchVariants`* |
| `screen.sales.payments` | تحصيلات العملاء / Sales Payments | `Payments`, `CreatePayment`, `VoidPayment` |
| `screen.sales.customers` | العملاء / Customers | `Customers`, `CreateCustomer`, `EditCustomer`, `CustomerDetails`, `CustomerStatement`, `UpdateCreditLimit`, `ToggleCustomerActive` |

*\* `LookupVariant` and `SearchVariants` allow any of `screen.sales.pos`, `screen.sales.invoices`, or `screen.sales.returns`.*

### Inventory (المخزون)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.inventory.balances` | أرصدة المخزون / Stock Balances | `Index`, `Product`, `Adjust` |
| `screen.inventory.movements` | حركات المخزون / Stock Movements | `Movements` |
| `screen.inventory.stocktakes` | الجرد / Stocktakes | `Stocktakes`, `CreateStocktake`, `StocktakeDetails`, `SaveStocktakeCounts`, `RefreshStocktakeSnapshots`, `PostStocktake`, `CancelStocktake` |
| `screen.inventory.opening_balances` | أرصدة المخزون الافتتاحية / Opening Balances | `OpeningBalances`, `CreateOpeningBalance`, `OpeningBalanceDetails` |

### Purchasing (المشتريات)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.purchasing.invoices` | فواتير المشتريات / Purchase Invoices | `Invoices`, `CreateInvoice`, `EditInvoice`, `InvoiceDetails`, `ApproveInvoice`, `CancelInvoice` |
| `screen.purchasing.returns` | مرتجعات المشتريات / Purchase Returns | `Returns`, `CreateReturn`, `EditReturn`, `ReturnDetails`, `ApproveReturn`, `CancelReturn` |
| `screen.purchasing.payments` | مدفوعات الموردين / Supplier Payments | `Payments`, `CreatePayment`, `RecordPayment`, `VoidPayment` |
| `screen.purchasing.suppliers` | الموردون / Suppliers | `Suppliers`, `CreateSupplier`, `EditSupplier`, `ActivateSupplier`, `DeactivateSupplier`, `SupplierDetails`, `SettleSupplierCredit`, `RecordSupplierRefund` |

### Product Catalog (الكتالوج / المنتجات)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.catalog.products` | المنتجات / Products | `Index`, `Details`, `CreateProduct`, `EditProduct`, `ActivateProduct`, `DeactivateProduct`, `AddVariant`, `EditVariant`, `ActivateVariant`, `DeactivateVariant` |
| `screen.catalog.categories` | التصنيفات / Categories | `Categories`, `CreateCategory`, `EditCategory`, `RenameCategory`, `DeleteCategory` |
| `screen.catalog.brands` | العلامات التجارية / Brands | `Brands`, `CreateBrand`, `EditBrand`, `DeleteBrand` |

### Accounting (المحاسبة)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.accounting.journals` | القيود اليومية / Journal Entries | `JournalEntries`, `CreateJournalEntry`, `EditJournalEntry`, `JournalEntryDetails`, `PostJournalEntry`, `CancelJournalEntry`, `ReverseJournalEntry` |
| `screen.accounting.accounts` | دليل الحسابات / Chart of Accounts | `Index`, `Accounts`, `CreateAccount`, `EditAccount`, `ChangeAccountCode`, `ReclassifyAccount`, `ActivateAccount`, `DeactivateAccount` |
| `screen.accounting.opening_balances` | الأرصدة الافتتاحية المحاسبية / Opening Balances | `OpeningBalances`, `SetCutoverDate`, `PostOpeningBalances` |
| `screen.accounting.periods` | الفترات المالية / Fiscal Periods | `Periods`, `CreateFiscalYearPeriods`, `ClosePeriod`, `ReopenPeriod` |

### Reports (التقارير)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.reports.sales` | تقرير المبيعات / Sales Report | `Reports/SalesReport` (and `Reports/Index` redirect) |
| `screen.reports.inventory` | تقرير المخزون / Inventory Report | `Reports/InventoryReport` |
| `screen.reports.party_balances` | أرصدة العملاء والموردين / Party Balances | `Reports/PartyBalances` |
| `screen.reports.income_statement` | قائمة الدخل / Income Statement | `Accounting/IncomeStatement` |
| `screen.reports.balance_sheet` | الميزانية العمومية / Balance Sheet | `Accounting/BalanceSheet` |
| `screen.reports.cash_flow` | قائمة التدفقات النقدية / Cash Flow Statement | `Accounting/CashFlowStatement` |
| `screen.reports.trial_balance` | ميزان المراجعة / Trial Balance | `Accounting/TrialBalance` |
| `screen.reports.account_ledger` | كشف حساب / Account Ledger | `Accounting/AccountLedger` |
| `screen.reports.reconciliation` | المطابقة المحاسبية / Reconciliation | `Accounting/Reconciliation` |

### Administration (الإدارة)
| Screen Key | Screen Name (AR / EN) | Controller Actions Covered |
|------------|----------------------|----------------------------|
| `screen.admin.users` | المستخدمون / Users | `Users/Index`, `Create`, `Edit`, `SetActive`, `ResetPassword` |
| `screen.admin.roles` | الصلاحيات والأدوار / Roles & Permissions | `Roles/Index`, `Create`, `Edit`, `Delete` |
| `screen.admin.system_setup` | إعدادات النظام / System Setup | `InitialSetup/SetCutoverDate`, `InitialSetup/ConfigureAccountingIntegration` |

---

## 4. Workflows

### Workflow 1: Seed / Initial Admin Setup (`/seed`)
- Existing `InitialAdminProvisioner` creates the first user, ensures the `"Admin"` role exists, grants **all screen permissions** to `"Admin"` (idempotent sync in `AspNetRoleClaims`), and assigns `"Admin"` to the first user.
- For already-initialized databases: a small startup/seed check ensures the existing `"Admin"` role has all screen permissions without creating any other roles.

### Workflow 2: Roles & Permissions Screen (`/Roles`)
- **List (`/Roles`):** Table of all roles showing Name, Description, Number of Screens (`X / Total`), Number of Users, Actions (`Edit`, `Delete`).
  - `Admin` row shows a `System` badge and disables `Delete` / keeps all screens checked.
- **Create (`/Roles/Create`) & Edit (`/Roles/Edit/{id}`):**
  - `Name` (required, unique; read-only for `Admin`).
  - `Description` (optional).
  - Simple grouped checklist of **all screens** matching the Sidebar modules, with:
    - **"تحديد الكل / إلغاء الكل"** (Select All / Clear All)
    - Toggle per module (e.g., select all Sales screens at once).
  - Saving a role immediately invalidates the in-memory permission cache so changes apply on the user's very next request.
- **Delete (`/Roles/Delete`):** Blocked if role is `Admin` or still assigned to any user.

### Workflow 3: Users Screen (`/Users`)
- **Create (`/Users/Create`):** Adds a **Role dropdown** listing all roles created in `/Roles` (required). No longer hardcodes `Admin`.
- **Edit (`/Users/Edit/{id}`):** Lets Admin change a user's `Email` and **Role**.
  - Preserves `MVP-05` `sp_getapplock` guard: **cannot** remove `Admin` role from the last active `Admin` user!
- **List (`/Users`):** Shows `UserName`, `Email`, `Role` badge, `Status`, `Lockout`, and Actions (`Edit`, `Activate`/`Deactivate`, `Reset Password`). Removes the outdated MVP-05 single-role notice.

### Workflow 4: Sidebar & Direct URL Protection
- `SidebarNavigation.Build` checks each screen's key against the logged-in user's allowed screens.
- Groups with zero visible items are completely hidden.
- `SidebarNavigation.Search` automatically only returns allowed screens.
- `Reports/Index` redirects to the first report screen the user is allowed to open.
- Directly accessing any disallowed controller action returns `403 Access Denied` (and clean `403` for JSON endpoints).

---

## 5. Edge Cases & Safety Rules

| Case | Expected Behavior |
|------|-------------------|
| Non-Admin user logs in | Allowed as long as `IsActive == true`. |
| Deactivated user makes a request | Immediately signed out (`ActiveUserCookieEvents`). |
| Admin edits screens on a role | Cache invalidated immediately; next request reflects the new screens. |
| Admin tries to delete or remove screens from `Admin` | Blocked server-side (`SystemRoleProtected`). |
| Admin tries to delete a role still used by a user | Blocked server-side (`RoleInUse`). |
| Admin tries to change the last active Admin to another role | Blocked server-side under `sp_getapplock` (`LastActiveAdminRequired`). |
| Admin tries to deactivate themselves | Blocked server-side (`SelfDeactivation`). |
| User creates a new user without choosing a role | Blocked with validation error (`RoleRequired`). |
| User types URL of a hidden screen directly | Returns `403 Access Denied`. |

---

## 6. Out of Scope
- Micro-level action permissions (e.g., separate View vs Create vs Edit vs Approve flags per screen).
- Extra pre-seeded roles (`Manager`, `Cashier`, `WarehouseKeeper`, `Accountant` — Admin creates whatever roles they want from `/Roles`).
- User deletion (deactivate only).
- Multi-branch / per-warehouse row-level security.
