# EXP-001: Daily Store Expenses (المصروفات اليومية)

## 1. Status
**Approved** — Confirmed with Product Owner on 2026-12-27.

## 2. Purpose
Enable store staff with the appropriate permission to record, filter, inspect, and void daily operating expenses (rent, electricity & utilities, transport & shipping, maintenance & repairs, salaries & wages, other operating expenses) with immediate, auditable General Ledger integration.

## 3. Confirmed Business Decisions
| ID | Decision | Resolution |
|---|---|---|
| `EXP-DEC-01` | Expense categories & accounting link | Categories are postable `AccountType.Expense` sub-accounts directly under `5300 Operating Expenses` (`المصروفات التشغيلية`). Six default accounts (`5310`–`5360`) are seeded idempotently. |
| `EXP-DEC-02` | Lifecycle | Expenses are posted immediately upon creation (`ExpenseStatus.Posted`). Hard delete is not allowed. Posted expenses can be voided (`ExpenseStatus.Voided`) with a mandatory reason, automatically reversing the linked Journal Entry on the void date (per `ACC-OQ-04`). |
| `EXP-DEC-03` | Payment methods | Immediate payment only using existing store tender methods: `Cash` (`1110 CASH_ON_HAND`), `BankTransfer` (`1111 BANK_TRANSFER`), `VodafoneCash` (`1112 VODAFONE_CASH`). Credit/accrued expenses are out of scope for V1. |
| `EXP-DEC-04` | Scope | Dedicated Expenses screen (list, filters, summary KPIs, create, details, void), role-based screen permission (`screen.accounting.expenses`), automatic GL posting & reversal, Income Statement / Cash Flow integration (automatic via `5300` hierarchy), and Dashboard KPI / Recent Activity integration. |
| `EXP-DEC-05` | Currency | Default currency `EGP` (Egyptian Pound), `decimal(18,2)`, positive amounts only. |

## 4. Default Operating Expense Accounts (under `5300`)
| Code | Name (EN) | Name (AR) |
|---|---|---|
| `5310` | Rent | الإيجار |
| `5320` | Electricity & Utilities | الكهرباء والمياه |
| `5330` | Transport & Shipping | النقل والشحن |
| `5340` | Maintenance & Repairs | الصيانة والإصلاحات |
| `5350` | Salaries & Wages | الرواتب والأجور |
| `5360` | Other Operating Expenses | مصروفات تشغيلية أخرى |

Admins may add additional sub-accounts under `5300` or deactivate unused ones via **Accounting → Chart of Accounts**.

## 5. Accounting Entries
- **On Create (Posted):**
  - `Debit`: Selected Operating Expense account (`53xx`)
  - `Credit`: Payment method account (`1110` / `1111` / `1112`)
  - `SourceModule = "Expenses"`, `SourceDocumentType = "Expense"`, `PostingKey = "EXPENSE_POST"`
- **On Void:**
  - `IAccountingPostingEngine.ReverseAsync(...)` dated on the void UTC date (`ACC-OQ-04`) in an open accounting period.

## 6. Out of Scope (V1)
- Draft → Approve workflow for expenses.
- Accrued / credit (unpaid) expenses.
- Recurring scheduled expense templates.
- File/receipt image attachments.
