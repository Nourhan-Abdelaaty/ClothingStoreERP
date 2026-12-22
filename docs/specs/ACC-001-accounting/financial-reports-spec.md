# ACC-001 Phase 10 — Financial Reports Specification & Implementation Plan

**Feature ID:** ACC-001 (Phase 10 — Financial Reports)  
**Folder:** `docs/specs/ACC-001-accounting/`  
**Status:** **CLOSED — Tasks `10.0`–`10.5` Complete & Verified** (`DEC-10-01`–`DEC-10-07`, `OPT-10-01`–`OPT-10-04` Implemented, Unit-Tested `543/543`, SQL-Verified `3/3` on Isolated `ClothingStoreERP_ACC001_Test`, Release Build `0W/0E`)  
**Parent Spec:** [spec.md](spec.md) · [plan.md](plan.md) · [tasks.md](tasks.md)

> **Authorization Boundary:** This document authorizes **documentation only** (Task `10.0`). Application code changes, migrations, Seed execution, database access, and integration flag changes require separate explicit authorization. All three accounting integration flags (`IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, `IsInventoryIntegrationActive`) remain **`false`**.

---

## 1. Scope & Approved Decisions

### 1.1 In Scope (Phase 10 V1)
1. **Income Statement** (Multi-step Retail Format)
2. **Balance Sheet** (Statement of Financial Position, hierarchical with dynamic unclosed earnings)
3. **Cash Flow Statement** (Indirect Method with strict non-cash, opening-balance, transfer, and unclassified-item safeguards)
4. **Purchase Discount Report Web UI** (`OPT-10-03` — exposes existing `GetPurchaseDiscountReportAsync` without modifying its backend rule)
5. **Print-Friendly CSS** (`OPT-10-02` — `@media print` only)

### 1.2 Explicitly Out of Scope (Deferred)
- Comparative multi-period columns (`OPT-10-01` — deferred).
- PDF, Excel, or CSV export libraries/endpoints (`OPT-10-02` — deferred).
- Automatic year-end closing journal entries (`DEC-10-01`).
- New posting workflows, schema migrations, VAT logic, or historical transaction backfill.
- Modifications to Purchasing, Sales, or Inventory business workflows.

### 1.3 Approved Decisions Summary

| ID | Topic | Approved Decision | Status |
| --- | --- | --- | --- |
| **`DEC-10-01`** | Unclosed Earnings on Balance Sheet | **Option A:** Compute dynamically from posted GL entries (`Prior Years' Unclosed Earnings` + `Current Year Net Income`). No automatic closing JEs. Any posted transfer into `3200 Retained Earnings` reduces `Revenue`/`Expense` sums automatically (zero double counting). | **Approved** |
| **`DEC-10-02`** | Cash Flow Statement Method | **Option A (Indirect Method) + Safeguards:** Operating / Investing / Financing sections starting from Net Income; exclude non-cash opening balances and internal cash transfers; do not treat all equity movements as cash flows; never invent balancing plugs or silently classify unknown transactions; disclose/flag `Unclassified` items. | **Approved** |
| **`DEC-10-03`** | Income Statement Format | **Option A:** Multi-step Retail Format (`Net Sales → COGS → Gross Profit → Inventory Adjustments → Adjusted Gross Profit → Operating Expenses → Net Income`). Respect contra-revenue & contra-expense rules. | **Approved** |
| **`DEC-10-04`** | Account Hierarchy | **Option A:** Hierarchical tree with parent group subtotals and postable account details; zero double counting between parent & child rows; `AccountLedger` drill-down. | **Approved** |
| **`DEC-10-05`** | Current / Non-Current Classification | **Option A:** Derived from existing COA hierarchy (`1100` / `2100`); zero schema migration; custom accounts outside known groups remain visible under their parent group / `Other` (never silently dropped). | **Approved** |
| **`DEC-10-06`** | Cash Account Scope | **Option B:** Mapped cash accounts (`CASH_ON_HAND`, `BANK_TRANSFER`, `VODAFONE_CASH`) **and all their postable descendants**; exclude internal transfers between cash-equivalent accounts from net cash flows. | **Approved** |
| **`DEC-10-07`** | Zero Balances & Period Indicators | **Option A:** Hide zero-balance/zero-activity accounts by default with `IncludeZeroBalances` toggle; allow reporting on open periods; display informational warning banner when date range includes open or reopened periods. | **Approved** |
| **`OPT-10-01`** | Comparative Periods | **Deferred** out of Phase 10 V1. | **Deferred** |
| **`OPT-10-02`** | Printing / Export | **Print-friendly CSS (`@media print`) only.** No PDF, Excel, or CSV export in V1. | **Approved** |
| **`OPT-10-03`** | Purchase Discount Report UI | **Included:** Expose existing `GetPurchaseDiscountReportAsync` via Admin-only Web UI preserving `Recognition − Reversal` strictly. | **Approved** |
| **`OPT-10-04`** | Opening Balance Equity (`3900`) | **Included:** Display `3900` inside Equity; show informational hint whenever its balance is non-zero. | **Approved** |

---

## 2. Mandatory Accounting Rules (All Reports)

1. **Authoritative Source:** Posted `JournalEntryLines` joined to `JournalEntries` where `Status == JournalEntryStatus.Posted` ONLY. `Draft` and `Cancelled` entries are strictly excluded.
2. **Reversals:** Reversal entries (`IsReversal == true`, `Status == Posted`) are included naturally on their own `EntryDate` (netting out the original entry when both fall inside the reporting window).
3. **Currency & Rounding:** `EGP` only, `decimal(18,2)`, `MidpointRounding.AwayFromZero` (`MoneyValidation.Round2`). Every subtotal is computed from rounded account lines.
4. **Fiscal Year:** Calendar year **January 1 – December 31** (`ACC-OQ-05`).
5. **Logical Mapping Keys:** Use `AccountMappings` (`CASH_ON_HAND`, `BANK_TRANSFER`, `VODAFONE_CASH`, `ACCOUNTS_RECEIVABLE`, `INVENTORY`, `SUPPLIER_CREDIT_RECEIVABLE`, `ACCOUNTS_PAYABLE`, `CUSTOMER_CREDIT_LIABILITY`, `OWNERS_CAPITAL`, `RETAINED_EARNINGS`, `OPENING_BALANCE_EQUITY`, `SALES_REVENUE`, `SALES_RETURNS`, `SALES_DISCOUNTS`, `COGS`, `PURCHASE_DISCOUNTS`, `INVENTORY_ADJUSTMENT`, `INVENTORY_SHORTAGE`, `INVENTORY_SURPLUS`) — **zero hardcoded GL account codes** in Application/Infrastructure calculation logic.
6. **Read-Only Guarantee:** Reports never mutate financial data, post journal entries, or alter accounting periods.
7. **SQL-Side Aggregation:** Use `AsNoTracking()` SQL `GroupBy` / `SUM` projections where practical (avoid loading raw `JournalEntryLines` tables into memory).
8. **Authorization & Localization:** `[Authorize(Policy = "AdminOnly")]`; full `en-US` (LTR) and `ar-EG` (RTL, default) localization with 1:1 `SharedResource` key parity.

---

## 3. Common Presentation Rules (`DEC-10-04`, `DEC-10-05`, `DEC-10-07`)

### 3.1 Hierarchical Rollup Without Double Counting (`DEC-10-04`)
- Aggregate posted amounts at **postable leaf accounts (`IsPostable == true`) only**.
- Non-postable parent group nodes (`IsPostable == false`) compute `GroupTotal = SUM(DirectChildNodes.Amount)` bottom-up.
- Grand totals sum **top-level / postable leaf rows once** — never summing both a parent row and its children.
- Every postable leaf row renders a drill-down link to `Accounting/AccountLedger` pre-populated with `AccountId`, `FromDate`, and `ToDate` (for Balance Sheet: `FromDate = earliest CutoverDate or fiscal year start`, `ToDate = AsOfDate`).

### 3.2 Zero-Balance Filtering (`DEC-10-07`)
- Default: `IncludeZeroBalances = false` — hide leaf accounts whose displayed amount (and activity) equals `0.00`, and prune parent groups with zero visible children.
- When `IncludeZeroBalances = true`: display all matching accounts (including `0.00` lines such as `5110` clearing account or inactive accounts that have historical balances if non-zero).

### 3.3 Period Status Warning Banner (`DEC-10-07`)
- Reports remain allowed on open and reopened periods.
- Query `AccountingPeriods` overlapping the report range (Income Statement / Cash Flow: `[FromDate, ToDate]`; Balance Sheet: `[earliest posted entry or fiscal year start, AsOfDate]`).
- Emit `PeriodWarningInfo` metadata listing:
  - `HasOpenPeriods` (any overlapping monthly period has `Status == Open`)
  - `HasReopenedPeriods` (any overlapping monthly period has `ReopenedAtUtc != null`)
  - `AffectedPeriods` (e.g., `2026-11`, `2026-12`)
- Render an informational warning alert banner (localized EN/AR) at the top of the report when either flag is true (does **not** block viewing).

---

## 4. Report Formulas & Classification Rules

### 4.1 Income Statement — Multi-Step Retail Format (`DEC-10-03`)

**Parameters:** `FromDate` (`DateOnly`, default: Jan 1 of current year), `ToDate` (`DateOnly`, default: today), `IncludeZeroBalances` (`bool`, default `false`). Validation: `FromDate <= ToDate`.  
**Data Filter:** Posted `JournalEntries` with `FromDate <= EntryDate <= ToDate` and `EntryType != JournalEntryType.OpeningBalance`. *(Opening Balance entries never affect Income Statement revenue/expense.)*

| Section / Line | Account / Mapping Role | Sign Formula (Presentation) |
| --- | --- | --- |
| **Revenue (Net Sales)** | | |
| Gross Sales Revenue | `SALES_REVENUE` (`4100` + descendants) | `SUM(Credit − Debit)` |
| Less: Sales Returns & Allowances | `SALES_RETURNS` (`4110` + descendants) | `− SUM(Debit − Credit)` *(contra-revenue)* |
| Less: Sales Discounts | `SALES_DISCOUNTS` (`4120` + descendants) | `− SUM(Debit − Credit)` *(contra-revenue)* |
| Other Revenue *(if custom accounts exist)* | Any other `AccountType.Revenue` leaf | `SUM(Credit − Debit)` |
| **`NetSales`** | **Subtotal** | `GrossSales − SalesReturns − SalesDiscounts + OtherRevenue` |
| **Cost of Goods Sold** | | |
| Cost of Goods Sold | `COGS` (`5100` + descendants) | `SUM(Debit − Credit)` |
| Purchase Discounts Received *(only if non-zero or `IncludeZeroBalances`)* | `PURCHASE_DISCOUNTS` (`5110` clearing; `0.00` under V1 `ACC-OQ-01`/`08`) | `− SUM(Credit − Debit)` *(contra-expense)* |
| **`TotalCogs`** | **Subtotal** | `Cogs − PurchaseDiscountsClearing` |
| **`GrossProfit`** | **Subtotal** | **`NetSales − TotalCogs`** |
| **Inventory Adjustments** | | |
| Inventory Write-Offs & Adjustments | `INVENTORY_ADJUSTMENT` (`5200` + descendants) | `SUM(Debit − Credit)` *(expense)* |
| Inventory Shrinkage / Shortage | `INVENTORY_SHORTAGE` (`5210` + descendants) | `SUM(Debit − Credit)` *(expense)* |
| Less: Inventory Surplus / Gain | `INVENTORY_SURPLUS` (`5220` + descendants) | `− SUM(Credit − Debit)` *(contra-expense)* |
| **`NetInventoryAdjustments`** | **Subtotal (net expense impact)** | `WriteOffs + Shortage − SurplusGain` |
| **`AdjustedGrossProfit`** | **Subtotal** | **`GrossProfit − NetInventoryAdjustments`** |
| **Operating Expenses** | | |
| Operating Expenses *(hierarchical tree)* | `5300` group children + any other `AccountType.Expense` leaf not in COGS / Inventory Adj. | `SUM(Debit − Credit)` *(contra-expense leaves subtract via Credit − Debit sign!)* |
| **`TotalOperatingExpenses`** | **Subtotal** | `SUM(OperatingExpenseLeaves)` |
| **`NetIncome`** | **Bottom Line** | **`AdjustedGrossProfit − TotalOperatingExpenses`** |

**Accounting Identity Check:** `NetIncome == SUM(All Revenue Leaves: Cr − Dr) − SUM(All Expense Leaves: Dr − Cr)`.  
**Worked Example:** Sales `1,000` − Returns `60` − Discounts `40` = **`NetSales 900`**; COGS `500` (`5110` = `0`) → **`GrossProfit 400`**; Shortage `50` + WriteOff `20` − Surplus `10` = **`NetInventoryAdjustments 60`** → **`AdjustedGrossProfit 340`**; OpEx (Rent `100` + Utilities `40`) = `140` → **`NetIncome 200`**.

---

### 4.2 Balance Sheet (`DEC-10-01`, `DEC-10-04`, `DEC-10-05`, `OPT-10-04`)

**Parameters:** `AsOfDate` (`DateOnly`, default: today), `IncludeZeroBalances` (`bool`, default `false`).  
**Data Filter:** Cumulative posted `JournalEntries` with `EntryDate <= AsOfDate`.  
**Fiscal Year Start:** `fiscalYearStart = new DateOnly(AsOfDate.Year, 1, 1)` (`ACC-OQ-05`).

**Section Classification (Zero Schema Migration — `DEC-10-05`):**
- **Assets (`AccountType.Asset`, balance = `Dr − Cr`):**
  - **Current Assets:** Accounts whose ancestor chain contains the seeded Current Assets group (`Code == "1100"` / root `1000`'s `1100` subtree — includes `1110`, `1111`, `1112`, `1120`, `1130`, `1140`, `1150`, and any Admin sub-accounts beneath them).
  - **Other / Non-Current Assets:** Any custom `AccountType.Asset` account **outside** the `1100` subtree (never silently dropped; grouped by its parent node or `"Other Assets"`).
- **Liabilities (`AccountType.Liability`, balance = `Cr − Dr`):**
  - **Current Liabilities:** Accounts whose ancestor chain contains the seeded Current Liabilities group (`Code == "2100"` subtree — includes `2110`, `2120`, `2150`, and Admin sub-accounts).
  - **Other / Non-Current Liabilities:** Any custom `AccountType.Liability` account **outside** the `2100` subtree (grouped by its parent node or `"Other Liabilities"`).
- **Equity (`AccountType.Equity`, balance = `Cr − Dr`):**
  - Posted Equity accounts (`OWNERS_CAPITAL` `3100`, `RETAINED_EARNINGS` `3200`, `OPENING_BALANCE_EQUITY` `3900`, and any custom Equity accounts).
  - **`OPT-10-04` Hint:** Set `HasNonZeroOpeningBalanceEquity = (OpeningBalanceEquityAmount != 0m)` so the UI renders an informational hint whenever `3900` is non-zero.
  - **Dynamic Unclosed Earnings (`DEC-10-01` Option A — no closing JE generated):**
    - `PriorYearsUnclosedEarnings` = `(SUM(Revenue: Cr − Dr) − SUM(Expense: Dr − Cr))` for posted entries with `EntryDate < fiscalYearStart` *(excluding `OpeningBalance` entries)*.
    - `CurrentYearEarnings` = `(SUM(Revenue: Cr − Dr) − SUM(Expense: Dr − Cr))` for posted entries with `fiscalYearStart <= EntryDate <= AsOfDate` *(excluding `OpeningBalance` entries)*.
    - *No double-counting proof:* If a manual JE transfers `6,000.00` from `Revenue`/`Expense` into `3200 Retained Earnings`, `3200` rises by `+6,000.00` while the unclosed `Revenue − Expense` sum drops by `−6,000.00`, keeping Total Equity exact! *(Note: document warning against posting manual transfers directly against operational `Revenue`/`Expense` mid-year since `JournalEntryType` has no dedicated `Closing` type.)*
- **Balancing Check:**
  - `TotalAssets = CurrentAssetsTotal + OtherAssetsTotal`
  - `TotalLiabilities = CurrentLiabilitiesTotal + OtherLiabilitiesTotal`
  - `TotalEquity = PostedEquityAccountsTotal + PriorYearsUnclosedEarnings + CurrentYearEarnings`
  - `TotalLiabilitiesAndEquity = TotalLiabilities + TotalEquity`
  - `BalanceDifference = MoneyValidation.Round2(TotalAssets - TotalLiabilitiesAndEquity)`
  - `IsBalanced = (BalanceDifference == 0.00m)` — **zero implicit plug.**

**Worked Example:** Assets `164,000` (`Cash 60,000 + AR 14,000 + Inventory 90,000`), Liabilities `20,000` (`AP 18,000 + Cust Credit 2,000`), Equity: `Capital 50,000 + Retained Earnings 6,000 + Opening Balance Equity 74,000 (hint shown) + Prior Years' Unclosed Earnings 10,000 + Current Year Earnings 4,000 = 144,000`. `164,000 == 20,000 + 144,000` (`IsBalanced = true`).

---

### 4.3 Cash Flow Statement — Indirect Method with Safeguards (`DEC-10-02`, `DEC-10-06`)

**Parameters:** `FromDate` (`DateOnly`), `ToDate` (`DateOnly`). Validation: `FromDate <= ToDate`.  
**Cash & Cash Equivalents Scope (`DEC-10-06` Option B):**
- Resolve `CASH_ON_HAND`, `BANK_TRANSFER`, and `VODAFONE_CASH` via `AccountMappings`.
- Recursively include **all postable descendants** beneath those mapped accounts (supports Admin-added bank/cash sub-accounts automatically).
- `OpeningCash` = `SUM(Debit − Credit)` across all Cash-Scope accounts for posted entries with `EntryDate < FromDate`.
- `ClosingCash` = `SUM(Debit − Credit)` across all Cash-Scope accounts for posted entries with `EntryDate <= ToDate`.
- `ActualNetCashChange` = `MoneyValidation.Round2(ClosingCash − OpeningCash)`.

#### Mandatory Indirect Method Cash Flow Classification Matrix

Every posted `JournalEntry` in `[FromDate, ToDate]` is evaluated explicitly by `EntryType`, `SourceModule`, and whether its lines touch Cash-Scope accounts — **no balancing plug and no silent reclassification!**

| Transaction / Movement Type | Classification | Cash Flow Line / Mathematical Effect |
| --- | --- | --- |
| **`OpeningBalance` JE (`EntryType == OpeningBalance`)** | **Excluded from Operating / Investing / Financing** | Non-cash lines (`AR`, `Inventory`, `AP`, `3900`) are **excluded** from working capital & equity deltas. Any cash-scope line inside `[FromDate, ToDate]` appears explicitly as **`OpeningCashEstablished`** (`Opening Balances Cash — Cutover`). If `EntryDate < FromDate`, it is already inside `OpeningCash`. |
| **Internal Cash-to-Cash Transfer** *(all lines inside Cash-Scope, e.g., `Dr 1111 / Cr 1110`)* | **Excluded from Net Cash Flow** | Net delta = `0.00`. Optionally report `InternalCashTransferGrossTotal` as an informational note only. |
| **Net Income** *(excl. `OpeningBalance`)* | **Operating (Starting Line)** | Exact `NetIncome` from Income Statement formula for `[FromDate, ToDate]`. |
| **Accounts Receivable (`ACCOUNTS_RECEIVABLE` `1120` + descendants)** *(excl. `OpeningBalance`)* | **Operating — Working Capital** | `− (EndingBalance − BeginningBalance)` = `− SUM(Debit − Credit)` *(excludes `OpeningBalance` JEs)*. Handles Sales, collections, voids, `BalanceReduction`, and Exchange offset (`C-01`). |
| **Merchandise Inventory (`INVENTORY` `1130` + descendants)** *(excl. `OpeningBalance`)* | **Operating — Working Capital** | `− SUM(Debit − Credit)`. Automatically eliminates non-cash COGS, `SalesReturn` COGS reversal, `DiscountAllocation`, and `ManualAdjustment`/`Stocktake` non-cash gains/losses! |
| **Supplier Credits / Advances (`SUPPLIER_CREDIT_RECEIVABLE` `1140` + descendants)** *(excl. `OpeningBalance`)* | **Operating — Working Capital** | `− SUM(Debit − Credit)`. Handles return overpayments, credit settlements (`0.00` net cash with `2110`), and supplier refunds. |
| **Accounts Payable (`ACCOUNTS_PAYABLE` `2110` + descendants)** *(excl. `OpeningBalance`)* | **Operating — Working Capital** | `+ SUM(Credit − Debit)`. Handles Purchase Invoices, payments, voids, returns, and credit settlements. |
| **Customer Credit Liability (`CUSTOMER_CREDIT_LIABILITY` `2120` + descendants)** *(excl. `OpeningBalance`)* | **Operating — Working Capital** | `+ SUM(Credit − Debit)`. Handles non-cash credit issued on returns, credit used on payments, and void restorations. |
| **Operating Expense Accrued / Prepaid** *(if `5300` child paired with `1100`/`2100` working-capital account, or cash)* | **Operating** | If paid in cash → already in `NetIncome`. If paired with `2110`/`1120` → offset inside working capital. |
| **Owner's Capital (`OWNERS_CAPITAL` `3100`) — Cash-Paired JE** | **Financing** | `SUM(Credit − Debit)` **only** for lines on posted JEs that **also contain a Cash-Scope line** (e.g., `Dr 1110 / Cr 3100` capital injection or `Dr 3100 / Cr 1110` owner withdrawal). |
| **Owner's Capital (`3100`) / Retained Earnings (`3200`) / `3900` — Non-Cash JE** *(zero Cash-Scope lines on the JE, e.g., `Dr 1130 / Cr 3100` or `Dr 3900 / Cr 3200`)* | **Non-Cash (Disclosed Only)** | **MUST NOT** appear in Financing Cash Flow. Tracked as non-cash disclosure lines. *(Non-cash counterpart asset/liability deltas from that exact JE are also excluded from Operating working capital so the cash reconciliation stays exact at `0.00`!)* |
| **Custom Non-`1100` Asset Accounts (e.g., future Fixed Assets)** | **Unclassified (See Limitation §4.3.1)** | Placed in **`UnclassifiedCashFlowItems`** section with warning + JE drill-down. **Never** silently assumed to be Investing or Operating. |
| **Custom Non-`2100` Liability Accounts (e.g., future Long-Term Debt)** | **Unclassified (See Limitation §4.3.1)** | Placed in **`UnclassifiedCashFlowItems`** section with warning + JE drill-down. **Never** silently assumed to be Financing or Operating. |
| **Other Mixed / Unknown Cash-Touching JEs** *(e.g., custom `1100`/`2100` accounts not mapped above, or `1150`/`2150` if later activated without VAT cash-flow rule)* | **Unclassified (See Limitation §4.3.1)** | Exact `−SUM(Debit − Credit)` of unclassified counterpart lines from **cash-touching** non-opening-balance JEs placed in **`UnclassifiedCashFlowItems`** (with warning & drill-down). |

#### Per-JE Cash Attribution Safeguard (Prevents Non-Cash Capital Distortion)
For every non-`OpeningBalance` posted JE in `[FromDate, ToDate]`:
- If a JE has **zero** Cash-Scope lines AND touches `3100`/`3200`/`3900` (e.g., donated inventory `Dr 1130 / Cr 3100`), **exclude the entire JE** from Operating Working Capital and Financing, and list it under **`NonCashTransactionsDisclosed`**!
- Internal cash-only JEs (all lines in Cash-Scope) are excluded from net flows and tallied under `InternalCashTransferGrossTotal`.

#### Exact Cash Flow Reconciliation Equation (Zero Balancing Plug)
$$\text{OpeningCash} + \text{OpeningCashEstablished} + \text{OperatingCashFlow} + \text{InvestingCashFlow} + \text{FinancingCashFlow} + \text{UnclassifiedCashFlowItems} = \text{ClosingCash}$$

- `ReconciledNetCashChange = OpeningCashEstablished + Operating + Investing + Financing + Unclassified`
- `ReconciliationVariance = MoneyValidation.Round2(ActualNetCashChange - ReconciledNetCashChange)`
- `IsReconciled = (ReconciliationVariance == 0.00m)`
- `HasUnclassifiedItems = (UnclassifiedCashFlowItems.Count > 0)` (renders a clear warning banner pointing Admins to the exact JE/accounts requiring review!).

#### 4.3.1 Technical Limitation Flagged Explicitly (Non-Blocking for V1 Seeded COA; Decision Note for Future Expansion)
> [!IMPORTANT]
> **`Account` currently has no `CashFlowCategory` (`Operating` / `Investing` / `Financing`) column.**
> - For **all V1 seeded NourERP accounts and workflows** (`1110`–`1140`, `2110`–`2120`, `3100`–`3900`, `4100`–`4120`, `5100`–`5300`), the Indirect Method classification matrix above is **100% deterministic and exact** (`InvestingCashFlow == 0.00`, `UnclassifiedCashFlowItems == 0.00`).
> - If an Admin creates **custom** non-`1100` Asset accounts (e.g., Fixed Assets), non-`2100` Liability accounts (e.g., Bank Loans), or custom non-mapped `1100`/`2100` accounts (other than working-capital accounts), Phase 10 V1 **will NOT guess** Investing vs. Financing — those movements surface transparently in **`UnclassifiedCashFlowItems`** with drill-down links and a warning banner. Supporting automatic Investing/Financing classification for custom accounts requires a future additive `CashFlowCategory` column on `Account` (separate migration, out of scope for Phase 10 V1).

---

### 4.4 Purchase Discount Report Web UI (`OPT-10-03`)
- **Backend:** Reuses existing `IAccountingUseCases.GetPurchaseDiscountReportAsync(PurchaseDiscountReportCriteria, ...)` **unchanged** (`GrossDiscountsRecognized − DiscountsReversedOnReturns == NetDiscountsRecognized` strictly from `DiscountPostingRole.Recognition` minus `Reversal` on `PURCHASE_DISCOUNTS`; never reads `5110` clearing balance or counts `Allocation`).
- **Parameters:** `FromDate`, `ToDate` (with period status banner matching `DEC-10-07`).
- **UI:** Dedicated Admin-only screen (`Accounting/PurchaseDiscountReport`) linked from the `Accounting` sidebar group, with EN/AR localization and `@media print` styling.

---

## 5. Technical Architecture & Implementation Plan

Follows existing `ACC-001` Clean Architecture boundaries — **zero new projects, zero generic repositories, zero schema migrations.**

### 5.1 Application Layer (`src/ClothingStoreERP.Application/Accounting/`)
- Add DTOs & criteria to `AccountingContracts.cs`:
  - `FinancialReportPeriodWarningDto` (`HasOpenPeriods`, `HasReopenedPeriods`, `AffectedPeriodLabels`)
  - `FinancialStatementNodeDto` (recursive/flat-indented hierarchy node: `AccountId?`, `Code`, `NameEn`, `NameAr`, `ParentAccountId?`, `Depth`, `IsGroup`, `IsPostable`, `Amount`, `SubtotalAmount`, `DrillDownUrlEligible`)
  - `IncomeStatementCriteria` & `IncomeStatementResult`
  - `BalanceSheetCriteria` & `BalanceSheetResult` (incl. `PriorYearsUnclosedEarnings`, `CurrentYearEarnings`, `OpeningBalanceEquityAmount`, `HasNonZeroOpeningBalanceEquity`, `IsBalanced`, `BalanceDifference`)
  - `CashFlowStatementCriteria`, `CashFlowLineItemDto`, `CashFlowNonCashDisclosureDto`, & `CashFlowStatementResult` (incl. `OpeningCash`, `OpeningCashEstablished`, `OperatingActivities`, `InvestingActivities`, `FinancingActivities`, `UnclassifiedItems`, `NonCashDisclosures`, `InternalCashTransferGrossTotal`, `ClosingCash`, `ReconciliationVariance`, `IsReconciled`, `HasUnclassifiedItems`)
- Add `GetIncomeStatementAsync`, `GetBalanceSheetAsync`, `GetCashFlowStatementAsync` to `IAccountingStore` and `IAccountingUseCases` (with `FromDate <= ToDate` validation).
- Add pure static calculator `FinancialReportBuilder.cs` (zero EF Core, zero hardcoded account codes; handles hierarchy rollup without double counting, zero-balance pruning, multi-step IS, BS unclosed earnings & balancing, Indirect Cash Flow matrix & per-JE non-cash filtering).

### 5.2 Infrastructure Layer (`src/ClothingStoreERP.Infrastructure/Accounting/`)
- Implement the 3 read-only `AsNoTracking()` SQL-aggregated methods in `AccountingStore.cs`:
  - Load `Accounts` hierarchy and `AccountMappings` once per report.
  - Aggregate `JournalEntryLines` joined to `JournalEntries` (`Status == Posted`) **in SQL** using `GroupBy` / `SUM` for IS & BS.
  - For Cash Flow Statement, fetch only SQL-grouped per-JE/per-account aggregates (or minimal projected lines strictly for non-`OpeningBalance` posted entries inside `[FromDate, ToDate]` touching Cash/Equity/Unclassified rules) plus SQL `SUM` for `OpeningCash` and `ClosingCash`.
  - Add shared helper `BuildPeriodWarningAsync(DateOnly fromDate, DateOnly toDate, CancellationToken)`.
- Reuses existing indexes (`IX_JournalEntries_EntryDate_Status`, `IX_JournalEntryLines_AccountId`). **No schema migration required.**

### 5.3 Web Layer (`src/ClothingStoreERP.Web/`)
- Add actions to `AccountingController.cs` (`[Authorize(Policy = "AdminOnly")]`):
  - `IncomeStatement` (`GET`)
  - `BalanceSheet` (`GET`)
  - `CashFlowStatement` (`GET`)
  - `PurchaseDiscountReport` (`GET`, calling existing `GetPurchaseDiscountReportAsync`)
- Add ViewModels in `AccountingViewModels.cs` and Razor views in `Views/Accounting/`:
  - `IncomeStatement.cshtml`, `BalanceSheet.cshtml`, `CashFlowStatement.cshtml`, `PurchaseDiscountReport.cshtml`
  - Shared `@media print` rules in site/accounting stylesheet (hiding sidebar/nav/filter buttons cleanly on print; zero PDF/Excel/CSV deps).
- Update `SidebarNavigation.cs` and `_AppSidebar.cshtml` SVG icons for the 4 report items inside the `Accounting` group.
- Add paired `Accounting_*` keys to `SharedResource.resx` (`en-US`) and `SharedResource.ar-EG.resx` (`ar-EG`, RTL) — 1:1 parity enforced by `SharedResourceTests`.

---

## 6. Acceptance Criteria

1. All 4 Web screens require `[Authorize(Policy = "AdminOnly")]`, render cleanly in `ar-EG` (RTL) and `en-US` (LTR), include `@media print` support, and pass `SharedResourceTests` 1:1 parity.
2. Reports read **strictly** from posted `JournalEntryLines` (`Status == Posted`); `Draft`/`Cancelled` are excluded; reversals net naturally on their own dates.
3. Income Statement produces exact multi-step retail subtotals (`NetSales`, `TotalCogs`, `GrossProfit`, `NetInventoryAdjustments`, `AdjustedGrossProfit`, `TotalOperatingExpenses`, `NetIncome`) respecting contra-revenue (`4110`, `4120`) and contra-expense (`5220`, `5110` clearing).
4. Balance Sheet derives Current vs. Non-Current/Other from COA hierarchy without dropping custom accounts, shows `3900` hint when non-zero, computes `PriorYearsUnclosedEarnings` and `CurrentYearEarnings` dynamically without double-counting posted transfers into `3200`, and satisfies `TotalAssets == TotalLiabilities + TotalEquity` (`BalanceDifference == 0.00`).
5. Cash Flow Statement uses Indirect Method, includes mapped cash accounts + all postable descendants (`DEC-10-06`), excludes `OpeningBalance` non-cash deltas and internal cash transfers, isolates non-cash equity JEs from Financing, places unknown/custom items in `Unclassified` with warning + drill-down (zero invented plugs), and satisfies `OpeningCash + OpeningCashEstablished + Operating + Investing + Financing + Unclassified == ClosingCash` (`ReconciliationVariance == 0.00`).
6. Hierarchical parent/child presentation never double-counts; postable rows drill down to `AccountLedger`; zero-balance toggle and open/reopened period warning banner work on all applicable reports.
7. Purchase Discount Report UI surfaces exact `Recognition − Reversal` values from `GetPurchaseDiscountReportAsync` without modifying backend logic or counting `Allocation`.
8. Zero schema migrations, zero changes to Purchasing/Sales/Inventory workflows, and all 3 integration flags remain `false`.

---

## 7. Testing & Verification Strategy

- **Task `10.4` (Database-Independent Unit Tests):**
  - `FinancialReportBuilderTests.cs`: multi-step IS (incl. returns, discounts, contra-expense `5220`, `5110` clearing, reversals, zero-balance toggle), BS (multi-year unclosed earnings, manual transfer into `3200` with zero double counting, custom non-`1100`/`2100` accounts, `3900` hint, exact balance), Cash Flow (sales/credit/returns/exchange/purchasing/inventory adj./internal transfer/cutover opening balance/non-cash capital contribution/cash capital injection/unclassified custom account/exact `0.00` reconciliation), period warning helper, hierarchy rollup with zero double counting, and `MidpointRounding.AwayFromZero`.
  - Web/Nav/Resource tests covering all 4 actions, `AdminOnly`, `SidebarNavigationTests`, and `SharedResourceTests`.
- **Task `10.5` (SQL Server Integration Tests — SEPARATE EXPLICIT AUTHORIZATION REQUIRED):**
  - Guarded tests on isolated `localhost / ClothingStoreERP_ACC001_Test` (fail-closed `DB_NAME()` guard) verifying SQL-aggregated query parity against `TrialBalance` / `AccountLedger` / known multi-module synthetic postings, deterministic cleanup, and all 3 flags remaining `false`.
