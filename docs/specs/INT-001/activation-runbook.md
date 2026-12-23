# INT-001 — Operational Accounting Integration Activation Runbook

**Feature ID:** INT-001  
**Decision:** **G-01 Option B** — Permanent integration flag activation is controlled strictly through this authorized operator runbook (no Admin UI toggle).  
**Status:** **Finalized Runbook — NOT EXECUTED**  
**Scope:** Production / operational SQL Server databases only after separate, explicit Product Owner / Administrator authorization.

> **Authorization Legend**
> - **`[READ-ONLY]`** — Diagnostic `SELECT` queries only. Safe during readiness assessment; never alters data.
> - **`[APPROVAL REQUIRED — REMEDIATION]`** — Any manual/UI action that creates, approves, cancels, posts, or fixes data before activation.
> - **`[APPROVAL REQUIRED — ACTIVATION]`** — Mutating SQL that enables the three integration flags. Requires a separate explicit sign-off, verified backup, and maintenance window.
> - **`[APPROVAL REQUIRED — ROLLBACK]`** — Emergency disable SQL or reversal entries.
>
> **Severity Legend**
> - **`BLOCKER`** — Must pass completely before activation. Do **not** proceed on failure, missing data, or ambiguous results.
> - **`PRECAUTION`** — Strongly advised operational safeguard or known limitation; does not automatically abort activation when explicitly acknowledged.

---

## 0. Mandatory Pre-Window Controls

1. **`[APPROVAL REQUIRED — ACTIVATION]` `BLOCKER` — Verified Backup & Restore Path**
   - Take a full, verified SQL Server backup immediately before any activation window.
   - Confirm point-in-time restore credentials, disk space, and operator access.
2. **`[APPROVAL REQUIRED — ACTIVATION]` `BLOCKER` — Maintenance Mode / Zero In-Flight Writes (R-06)**
   - **Stop the ASP.NET Core Web application (or place it in strict maintenance mode with zero active requests)** before executing Section 2.
   - **Why:** `PurchasingStore`, `SalesStore`, and `InventoryStore` read `IsPurchasingIntegrationActive`, `IsSalesIntegrationActive`, and `IsInventoryIntegrationActive` **inside their operational transactions**. Flipping flags while concurrent transactions are in flight can cause an invoice approval to read `false` (skip GL) while a concurrent return reads `true` (fail closed with `OriginalJournalEntryNotFound`).
3. **`[READ-ONLY]` `PRECAUTION` — Pre-Activation Baseline Snapshot (P-06)**
   - Before flipping flags, export/save read-only snapshots of:
     - `/Accounting/OpeningBalances` reconciliation table (all 5 control accounts)
     - `/Accounting/TrialBalance`
     - `/Accounting/BalanceSheet`
     - `/Accounting/IncomeStatement`
     - Dashboard (`/`) summary values
     - Last `JE-YYYY-NNNNNN` number (`JournalNumberSequences`)
   - Preserves an exact audit baseline to distinguish pre-existing historical variances (**M-02** / **M-03**) from any post-activation posting deltas.

---

## 1. Mandatory Read-Only Pre-Activation Verification (`[READ-ONLY]`)

Run **every** query below against the target operational database. **Never treat zero rows as a pass unless explicitly stated.**

### 1.1 Schema Migrations, Default Warehouse, Settings & Operator Identity (`BLOCKER` — **R-02**)

```sql
-- [READ-ONLY] R-02a: Verify all 11 exact EF Core migrations are applied (and flag unexpected extras).
;WITH ExpectedMigrations (MigrationId) AS (
    SELECT '20261128205347_IdentityFoundationInitial' UNION ALL
    SELECT '20261216150732_CatalogFoundation' UNION ALL
    SELECT '20261219223557_InventoryFoundation' UNION ALL
    SELECT '20261220212957_PurchasingFoundation' UNION ALL
    SELECT '20261220224458_PurchaseInvoiceInitialPayment' UNION ALL
    SELECT '20261220225701_PurchaseInvoiceInitialPaymentReferenceNumber' UNION ALL
    SELECT '20261221112641_BrandCategorySoftDelete' UNION ALL
    SELECT '20261221171412_SalesFoundation' UNION ALL
    SELECT '20261221230313_AccountingFoundation' UNION ALL
    SELECT '20261221233236_PurchasingAccountingIntegration' UNION ALL
    SELECT '20261222002315_InventoryMwacCosting'
)
SELECT
    COALESCE(e.MigrationId, h.MigrationId) AS MigrationId,
    CASE
        WHEN h.MigrationId IS NULL THEN 'MISSING'
        WHEN e.MigrationId IS NULL THEN 'UNEXPECTED_EXTRA'
        ELSE 'OK'
    END AS Status
FROM ExpectedMigrations e
FULL OUTER JOIN [__EFMigrationsHistory] h ON h.MigrationId = e.MigrationId
ORDER BY MigrationId;

-- [READ-ONLY] R-02b: Verify exactly 1 active default Warehouse exists.
SELECT Id, Code, Name, IsDefault, IsActive
FROM [Warehouses]
WHERE IsDefault = 1 AND IsActive = 1;

-- [READ-ONLY] R-02c: Verify singleton AccountingSettings row & baseline configuration.
SELECT
    COUNT(*) OVER () AS TotalSettingsRows,
    Id,
    CutoverDate,
    FiscalYearStartMonth,
    Currency,
    IsPurchasingIntegrationActive,
    IsSalesIntegrationActive,
    IsInventoryIntegrationActive,
    UpdatedAtUtc,
    UpdatedByUserId
FROM [AccountingSettings];

-- [READ-ONLY] R-02d: Verify default COA count (expected: >= 29; 1150 and 2150 reserved/inactive in V1).
SELECT
    COUNT(*) AS TotalAccounts,
    SUM(CASE WHEN IsSystemAccount = 1 THEN 1 ELSE 0 END) AS SystemAccounts
FROM [Accounts];

SELECT Code, NameEn, IsActive, IsPostable, IsSystemAccount
FROM [Accounts]
WHERE Code IN ('1150', '2150')
ORDER BY Code;

-- [READ-ONLY] R-02e: Verify the intended @OperatorUserId is an active Admin user.
-- Replace with actual operator UserId before running.
DECLARE @OperatorUserId NVARCHAR(450) = N'<REPLACE-WITH-ADMIN-USER-ID>';
SELECT u.Id, u.UserName, u.IsActive, r.NormalizedName AS RoleName
FROM [AspNetUsers] u
INNER JOIN [AspNetUserRoles] ur ON ur.UserId = u.Id
INNER JOIN [AspNetRoles] r ON r.Id = ur.RoleId
WHERE u.Id = @OperatorUserId
  AND r.NormalizedName = 'ADMIN';
```

- **Expected Result:**
  - `R-02a`: Exactly **11** rows, every row `Status = 'OK'`.
  - `R-02b`: Exactly **1** row (`IsDefault = 1`, `IsActive = 1`).
  - `R-02c`: Exactly **1** row with `TotalSettingsRows = 1`, `Id = 1`, `Currency = 'EGP'`, `FiscalYearStartMonth = 1`, `CutoverDate IS NOT NULL`, and all three flags `0` prior to activation.
  - `R-02d`: `TotalAccounts >= 29`; `1150` and `2150` exist (typically `IsActive = 0`).
  - `R-02e`: Exactly **1** row with `IsActive = 1` and `RoleName = 'ADMIN'`.
- **Failure Condition:** Any `MISSING` migration, `0` or `>1` active default warehouses, missing/invalid `AccountingSettings`, `CutoverDate IS NULL`, or missing/inactive/non-Admin `@OperatorUserId`.

---

### 1.2 All 19 Required `AccountMappings` (`BLOCKER` — **R-01**)

Derived strictly from `AccountingMappingKeys` (`PostingEngineContracts.cs`) and `AccountingSeedProvisioner.DefaultAccounts` (`AccountType`: `1=Asset, 2=Liability, 3=Equity, 4=Revenue, 5=Expense`; `NormalBalance`: `1=Debit, 2=Credit`). Note that `AccountingPostingEngine` checks `IsActive && IsPostable` only — it does **not** verify `AccountType` or `NormalBalance`, so this check is mandatory.

```sql
-- [READ-ONLY] R-01: Explicitly validate every single one of the 19 required AccountMappings.
;WITH ExpectedMappings (MappingKey, DefaultCode, ExpectedAccountType, ExpectedNormalBalance) AS (
    SELECT 'CASH_ON_HAND',               '1110', 1, 1 UNION ALL
    SELECT 'BANK_TRANSFER',              '1111', 1, 1 UNION ALL
    SELECT 'VODAFONE_CASH',              '1112', 1, 1 UNION ALL
    SELECT 'ACCOUNTS_RECEIVABLE',        '1120', 1, 1 UNION ALL
    SELECT 'INVENTORY',                  '1130', 1, 1 UNION ALL
    SELECT 'SUPPLIER_CREDIT_RECEIVABLE', '1140', 1, 1 UNION ALL
    SELECT 'ACCOUNTS_PAYABLE',           '2110', 2, 2 UNION ALL
    SELECT 'CUSTOMER_CREDIT_LIABILITY',  '2120', 2, 2 UNION ALL
    SELECT 'OWNERS_CAPITAL',             '3100', 3, 2 UNION ALL
    SELECT 'RETAINED_EARNINGS',          '3200', 3, 2 UNION ALL
    SELECT 'OPENING_BALANCE_EQUITY',     '3900', 3, 2 UNION ALL
    SELECT 'SALES_REVENUE',              '4100', 4, 2 UNION ALL
    SELECT 'SALES_RETURNS',              '4110', 4, 1 UNION ALL
    SELECT 'SALES_DISCOUNTS',            '4120', 4, 1 UNION ALL
    SELECT 'COGS',                       '5100', 5, 1 UNION ALL
    SELECT 'PURCHASE_DISCOUNTS',         '5110', 5, 2 UNION ALL
    SELECT 'INVENTORY_ADJUSTMENT',       '5200', 5, 1 UNION ALL
    SELECT 'INVENTORY_SHORTAGE',         '5210', 5, 1 UNION ALL
    SELECT 'INVENTORY_SURPLUS',          '5220', 5, 2
)
SELECT
    COALESCE(e.MappingKey, m.NormalizedMappingKey) AS MappingKey,
    e.DefaultCode,
    a.Code AS MappedCode,
    a.IsActive,
    a.IsPostable,
    a.AccountType,
    e.ExpectedAccountType,
    a.NormalBalance,
    e.ExpectedNormalBalance,
    CASE
        WHEN e.MappingKey IS NULL THEN 'UNEXPECTED_EXTRA_MAPPING'
        WHEN m.Id IS NULL THEN 'MISSING_MAPPING'
        WHEN a.Id IS NULL THEN 'MISSING_ACCOUNT'
        WHEN a.IsActive = 0 THEN 'ACCOUNT_INACTIVE'
        WHEN a.IsPostable = 0 THEN 'ACCOUNT_NOT_POSTABLE'
        WHEN a.AccountType <> e.ExpectedAccountType THEN 'WRONG_ACCOUNT_TYPE'
        WHEN a.NormalBalance <> e.ExpectedNormalBalance THEN 'WRONG_NORMAL_BALANCE'
        ELSE 'OK'
    END AS Status
FROM ExpectedMappings e
FULL OUTER JOIN [AccountMappings] m ON m.NormalizedMappingKey = e.MappingKey
LEFT JOIN [Accounts] a ON a.Id = m.AccountId
ORDER BY MappingKey;
```

- **Expected Result:** Exactly **19** rows returned, and **every single row** shows `Status = 'OK'`. *(Custom remapped account codes are allowed only if `AccountType`, `NormalBalance`, `IsActive = 1`, and `IsPostable = 1` all remain valid.)*
- **Failure Condition:** Fewer than 19 rows, any `MISSING_MAPPING`, `MISSING_ACCOUNT`, `ACCOUNT_INACTIVE`, `ACCOUNT_NOT_POSTABLE`, `WRONG_ACCOUNT_TYPE`, or `WRONG_NORMAL_BALANCE`.

---

### 1.3 `CutoverDate`, `OpeningBalanceRecords`, `DEC-09-01` & GL Integrity (`BLOCKER` — **R-03**)

```sql
-- [READ-ONLY] R-03a: Inspect CutoverDate and existing OpeningBalanceRecords
-- (OpeningBalanceSubledgerType: 1=GeneralLedger, 2=Customer, 3=Supplier, 4=Inventory).
SELECT r.Id, r.SubledgerType, r.ReferenceEntityId, r.CutoverDate, r.JournalEntryId, r.Amount
FROM [OpeningBalanceRecords] r
ORDER BY r.CutoverDate, r.SubledgerType;

-- [READ-ONLY] R-03b: Validate Inventory OpeningBalanceRecords point to an existing Warehouse (DEC-09-01).
SELECT
    r.Id,
    r.ReferenceEntityId,
    r.CutoverDate,
    r.Amount,
    CASE
        WHEN r.ReferenceEntityId IS NULL OR w.Id IS NULL THEN 'AMBIGUOUS_OR_INVALID_WAREHOUSE'
        ELSE 'OK'
    END AS Status
FROM [OpeningBalanceRecords] r
LEFT JOIN [Warehouses] w ON w.Id = r.ReferenceEntityId
WHERE r.SubledgerType = 4;

-- [READ-ONLY] R-03c: Check duplicate Inventory opening balance postings across workflows (DEC-09-01).
SELECT
    e.Id,
    e.EntryNumber,
    e.EntryDate,
    e.EntryType,
    e.SourceModule,
    e.SourceDocumentType,
    e.PostingKey,
    e.TotalDebit
FROM [JournalEntries] e
WHERE e.Status = 2
  AND e.IsReversal = 0
  AND (
      (e.SourceModule = 'Inventory' AND e.SourceDocumentType = 'OpeningBalanceBatch')
      OR (e.EntryType = 3 AND EXISTS (
          SELECT 1
          FROM [JournalEntryLines] l
          INNER JOIN [AccountMappings] m ON m.AccountId = l.AccountId
          WHERE l.JournalEntryId = e.Id AND m.NormalizedMappingKey = 'INVENTORY'
      ))
  )
ORDER BY e.EntryDate, e.EntryNumber;

-- [READ-ONLY] R-03d: Detect pre-cutover operational AR/AP/Inventory double-counting risk (M-03).
-- Compare GL Opening Balance lines touching 1120 (AR), 2110 (AP), and 1130 (INVENTORY)
-- against pre-cutover operational records already present in Sales/Purchasing/Inventory.
DECLARE @CutoverDate DATE = (SELECT CutoverDate FROM [AccountingSettings] WHERE Id = 1);
SELECT
    @CutoverDate AS CutoverDate,
    (SELECT COUNT(*) FROM [SalesInvoices] WHERE Status = 2 AND InvoiceDate < @CutoverDate) AS PreCutoverApprovedSalesInvoices,
    (SELECT COUNT(*) FROM [PurchaseInvoices] WHERE Status = 2 AND InvoiceDate < @CutoverDate) AS PreCutoverApprovedPurchaseInvoices,
    (SELECT COUNT(*) FROM [OpeningBalanceBatches] WHERE CAST(PostedAtUtc AS DATE) < @CutoverDate) AS PreCutoverInventoryObBatches,
    (SELECT COUNT(*) FROM [OpeningBalanceBatches] WHERE CAST(PostedAtUtc AS DATE) >= @CutoverDate) AS OnOrPostCutoverInventoryObBatches,
    (SELECT COUNT(*) FROM [OpeningBalanceRecords] WHERE SubledgerType = 2) AS CustomerOpeningBalanceRows,
    (SELECT COUNT(*) FROM [OpeningBalanceRecords] WHERE SubledgerType = 3) AS SupplierOpeningBalanceRows,
    (SELECT COUNT(*) FROM [OpeningBalanceRecords] WHERE SubledgerType = 4) AS InventoryOpeningBalanceRows;

-- [READ-ONLY] R-03e: Verify every existing posted JournalEntry is balanced and unique.
SELECT
    COUNT(*) AS TotalPostedJEs,
    SUM(CASE WHEN e.TotalDebit <= 0 OR e.TotalDebit <> e.TotalCredit THEN 1 ELSE 0 END) AS UnbalancedHeaderCount,
    SUM(CASE WHEN e.TotalDebit <> COALESCE(ls.SumDebit, 0) OR e.TotalCredit <> COALESCE(ls.SumCredit, 0) THEN 1 ELSE 0 END) AS HeaderLineMismatchCount
FROM [JournalEntries] e
LEFT JOIN (
    SELECT JournalEntryId, SUM(Debit) AS SumDebit, SUM(Credit) AS SumCredit
    FROM [JournalEntryLines]
    GROUP BY JournalEntryId
) ls ON ls.JournalEntryId = e.Id
WHERE e.Status = 2;

SELECT SourceModule, SourceDocumentType, SourceDocumentId, PostingKey, COUNT(*) AS DupCount
FROM [JournalEntries]
WHERE Status = 2 AND IsReversal = 0 AND SourceDocumentId IS NOT NULL
GROUP BY SourceModule, SourceDocumentType, SourceDocumentId, PostingKey
HAVING COUNT(*) > 1;
```

- **Expected Result:**
  - `R-03a`: Opening balances are posted via `/Accounting/OpeningBalances` on `CutoverDate` (if starting with non-zero opening balances).
  - `R-03b`: **0** rows with `Status = 'AMBIGUOUS_OR_INVALID_WAREHOUSE'`.
  - `R-03c`: At most **1** posted Accounting `OpeningBalance` (`EntryType = 3`) JE touching `INVENTORY`, and **0** `Inventory / OpeningBalanceBatch` JEs (prevents `DEC-09-01` overlap).
  - `R-03d`: If `PreCutoverApprovedSalesInvoices > 0` or `PreCutoverApprovedPurchaseInvoices > 0`, **confirm manually** that those exact receivables/payables are **not** double-counted inside GL Opening Balance `1120` / `2110` (because `GetSubledgerReconciliationAsync` sums full operational history — **M-03**). If `OnOrPostCutoverInventoryObBatches > 0`, confirm they are not double-counted in Accounting opening `1130`.
  - `R-03e`: `UnbalancedHeaderCount = 0`, `HeaderLineMismatchCount = 0`, and **0** duplicate rows.
- **Failure Condition:** Any invalid `WarehouseId` on `SubledgerType = 4`, >1 opening balance touching `INVENTORY`, any `Inventory / OpeningBalanceBatch` JE alongside Accounting opening balances, unexplained AR/AP double-counting, any unbalanced JE, or any duplicate posting key.

---

### 1.4 Fiscal Periods Validation (`BLOCKER` — **R-04**)

Verify the fiscal year of `CutoverDate`, the current UTC fiscal year, and the **next** fiscal year (mandatory if activating in December or near year-end). Every operational posting validates **both** the monthly period **and** its `ParentAnnualPeriodId`.

```sql
-- [READ-ONLY] R-04a: Summarize period completeness (expected: 1 annual + 12 monthly = 13 per year).
DECLARE @TodayUtc DATE = CAST(SYSUTCDATETIME() AS DATE);
DECLARE @NextYear INT = YEAR(@TodayUtc) + 1;
SELECT
    p.FiscalYear,
    COUNT(*) AS TotalPeriods,
    SUM(CASE WHEN p.Month IS NULL THEN 1 ELSE 0 END) AS AnnualCount,
    SUM(CASE WHEN p.Month IS NOT NULL THEN 1 ELSE 0 END) AS MonthlyCount,
    SUM(CASE WHEN p.Month IS NULL AND p.Status = 1 THEN 1 ELSE 0 END) AS OpenAnnualCount,
    SUM(CASE WHEN p.Month IS NOT NULL AND p.Status = 1 THEN 1 ELSE 0 END) AS OpenMonthlyCount
FROM [AccountingPeriods] p
GROUP BY p.FiscalYear
ORDER BY p.FiscalYear;

-- [READ-ONLY] R-04b: Verify current UTC month, previous UTC day (UTC boundary — P-03),
-- and their parent annual periods are ALL Open (Status = 1).
DECLARE @PrevUtcDay DATE = DATEADD(DAY, -1, @TodayUtc);
SELECT
    m.FiscalYear,
    m.Month,
    m.StartDate,
    m.EndDate,
    m.Status AS MonthStatus,
    a.Status AS ParentAnnualStatus,
    CASE
        WHEN m.Id IS NULL THEN 'MISSING_MONTH'
        WHEN m.Status <> 1 THEN 'MONTH_CLOSED'
        WHEN a.Id IS NULL THEN 'MISSING_PARENT_ANNUAL'
        WHEN a.Status <> 1 THEN 'ANNUAL_CLOSED'
        ELSE 'OK'
    END AS Status
FROM [AccountingPeriods] m
LEFT JOIN [AccountingPeriods] a ON a.Id = m.ParentAnnualPeriodId
WHERE m.Month IS NOT NULL
  AND (
      (@TodayUtc BETWEEN m.StartDate AND m.EndDate)
      OR (@PrevUtcDay BETWEEN m.StartDate AND m.EndDate)
      OR (m.FiscalYear = @NextYear AND m.Month = 1)
  )
ORDER BY m.FiscalYear, m.Month;
```

- **Expected Result:**
  - `R-04a`: Every fiscal year from `YEAR(CutoverDate)` through `YEAR(SYSUTCDATETIME())` has `TotalPeriods = 13`, `AnnualCount = 1`, `MonthlyCount = 12`. If activating near year-end (especially December), `@NextYear` also has `13` periods created.
  - `R-04b`: Current UTC month and previous UTC day's month both show `Status = 'OK'` (`MonthStatus = 1`, `ParentAnnualStatus = 1`).
- **Failure Condition:** Missing year/month, `MONTH_CLOSED`, `ANNUAL_CLOSED`, or `MISSING_PARENT_ANNUAL` for any date on which live operations or backdated drafts/voids will post.

---

### 1.5 Unposted Documents, Missing Parent JEs & Pre-Costing Lines (`BLOCKER` — **R-05**)

```sql
-- [READ-ONLY] R-05a: All Draft documents across operational modules AND manual JournalEntries.
SELECT 'DraftPurchaseInvoices' AS Item, COUNT(*) AS Cnt FROM [PurchaseInvoices] WHERE Status = 1
UNION ALL SELECT 'DraftPurchaseReturns', COUNT(*) FROM [PurchaseReturns] WHERE Status = 1
UNION ALL SELECT 'DraftSalesInvoices', COUNT(*) FROM [SalesInvoices] WHERE Status = 1
UNION ALL SELECT 'DraftSalesReturns', COUNT(*) FROM [SalesReturns] WHERE Status = 1
UNION ALL SELECT 'DraftStocktakes', COUNT(*) FROM [StocktakeSessions] WHERE Status = 1
UNION ALL SELECT 'DraftJournalEntries', COUNT(*) FROM [JournalEntries] WHERE Status = 1;

-- [READ-ONLY] R-05b: Already-APPROVED documents missing their required posted GL entries.
-- (Causes G-02 / UQ-04 fail-closed errors if returned or voided after activation!)
SELECT 'ApprovedPurchaseInvoicesMissingGL' AS Item, COUNT(*) AS Cnt
FROM [PurchaseInvoices] i
WHERE i.Status = 2 AND i.Subtotal > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Purchasing' AND e.SourceDocumentType = 'PurchaseInvoice'
        AND e.SourceDocumentId = i.Id AND e.PostingKey = 'InvoiceApproval'
  )
UNION ALL
SELECT 'DiscountedPurchaseInvoicesMissingAllocGL', COUNT(*)
FROM [PurchaseInvoices] i
WHERE i.Status = 2 AND i.Subtotal > 0 AND i.DiscountAmount > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Purchasing' AND e.SourceDocumentType = 'PurchaseInvoice'
        AND e.SourceDocumentId = i.Id AND e.PostingKey = 'DiscountAllocation'
  )
UNION ALL
SELECT 'ApprovedPurchaseReturnsMissingGL', COUNT(*)
FROM [PurchaseReturns] r
WHERE r.Status = 2
  AND EXISTS (SELECT 1 FROM [PurchaseReturnLines] rl WHERE rl.PurchaseReturnId = r.Id AND rl.GrossReturnAmount > 0)
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Purchasing' AND e.SourceDocumentType = 'PurchaseReturn'
        AND e.SourceDocumentId = r.Id AND e.PostingKey = 'ReturnApproval'
  )
UNION ALL
SELECT 'ActiveSupplierPaymentsMissingGL', COUNT(*)
FROM [SupplierPayments] p
WHERE p.Status = 1 AND p.Amount > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Purchasing' AND e.SourceDocumentType = 'SupplierPayment'
        AND e.SourceDocumentId = p.Id AND e.PostingKey = 'PaymentPost'
  )
UNION ALL
SELECT 'ApprovedSalesInvoicesMissingRevGL', COUNT(*)
FROM [SalesInvoices] i
WHERE i.Status = 2 AND i.Subtotal > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Sales' AND e.SourceDocumentType = 'SalesInvoice'
        AND e.SourceDocumentId = i.Id AND e.PostingKey = 'InvoiceRevenue'
  )
UNION ALL
SELECT 'ActiveSalesPaymentsMissingGL', COUNT(*)
FROM [SalesPayments] p
WHERE p.Status = 1 AND p.TotalAmount > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Sales' AND e.SourceDocumentType = 'SalesPayment'
        AND e.SourceDocumentId = p.Id AND e.PostingKey = 'PaymentPost'
  )
UNION ALL
SELECT 'ApprovedSalesReturnsMissingRevGL', COUNT(*)
FROM [SalesReturns] r
WHERE r.Status = 2 AND r.TotalReturnAmount > 0
  AND NOT EXISTS (
      SELECT 1 FROM [JournalEntries] e
      WHERE e.Status = 2 AND e.IsReversal = 0
        AND e.SourceModule = 'Sales' AND e.SourceDocumentType = 'SalesReturn'
        AND e.SourceDocumentId = r.Id AND e.PostingKey = 'SalesReturnRevenue'
  );

-- [READ-ONLY] R-05c: Pre-costing SalesInvoiceLines with NULL CogsAmount
-- (Causes OriginalCostUnavailable if returned after activation!).
SELECT COUNT(*) AS ApprovedSalesInvoiceLinesWithNullCogs
FROM [SalesInvoiceLines] l
INNER JOIN [SalesInvoices] i ON i.Id = l.SalesInvoiceId
WHERE i.Status = 2 AND l.CogsAmount IS NULL;
```

- **Expected Result (Greenfield / Cutover-Aligned DB):** All counts = `0`.
- **When Counts > 0 (Pre-Existing Operational History):** Operator **must** review and explicitly document disposition before activation:
  - **Drafts (`R-05a`):** Approve, post, or cancel prior to activation, or confirm their document dates are `>= CutoverDate` in an open period.
  - **Approved Missing GL (`R-05b`):** Understand exact fail-closed behavior once active:
    - Returning against an unposted `PurchaseInvoice` fails closed (`G-02` `OriginalJournalEntryNotFound`).
    - Voiding an unposted `SupplierPayment` or `SalesPayment` fails closed (`OriginalJournalEntryNotFound`, `UQ-04`).
  - **Null `CogsAmount` (`R-05c`):** Returning those sales lines fails closed (`OriginalCostUnavailable`) — never silently falls back to current MWAC.

---

### 1.6 Inventory Valuation & Stock Health Checks (`BLOCKER` for `P-05b`; informational for `P-05a` — **P-05**)

```sql
-- [READ-ONLY] P-05a: Positive-quantity stock with zero remaining value (valid under Phase 2 V1 zero-cost policy; review for COGS/gross-profit awareness).
SELECT WarehouseId, ProductVariantId, QuantityOnHand, RemainingValue
FROM [StockBalances]
WHERE QuantityOnHand > 0 AND RemainingValue <= 0;

-- [READ-ONLY] P-05b: Negative quantities, negative values, or non-zero residual value at zero quantity.
SELECT WarehouseId, ProductVariantId, QuantityOnHand, RemainingValue
FROM [StockBalances]
WHERE QuantityOnHand < 0
   OR RemainingValue < 0
   OR (QuantityOnHand = 0 AND RemainingValue <> 0);

-- [READ-ONLY] P-05c: StockMovements missing cost snapshots (expected for pre-Phase-7 rows only).
SELECT MovementType, SourceType, COUNT(*) AS NullCostMovementCount
FROM [StockMovements]
WHERE TotalCost IS NULL
   OR UnitCostSnapshot IS NULL
   OR ValueBalanceAfter IS NULL
GROUP BY MovementType, SourceType
ORDER BY MovementType, SourceType;
```

- **Expected Result:** `P-05b` returns **0** rows (enforced by SQL `CHECK` constraints in `InventoryMwacCosting`). `P-05a` is **informational / non-blocking** under the approved Phase 2 V1 zero-cost inventory policy (free supplier goods and legacy unknown-cost stock carry `0.00` value, `0.00` MWAC, and trigger a non-blocking Dashboard warning noting potential `0.00` COGS / higher gross profit). `P-05c` is informational for pre-Phase-7 history; post-Phase-7 movements must always populate cost snapshots.
- **Failure Condition:** Any row in `P-05b` (schema/data corruption blocker).

---

## 2. Guarded Activation Procedure (`[APPROVAL REQUIRED — ACTIVATION]`)

**Pre-conditions (all must be true before executing):**
1. Separate explicit Product Owner / Administrator approval received.
2. Full verified SQL Server backup completed (Section 0.1).
3. Web app stopped or in maintenance mode with **zero active writes** (Section 0.2).
4. Baseline snapshots captured (Section 0.3).
5. All **Section 1** `BLOCKER` checks passed (or documented dispositions explicitly approved).

```sql
-- [APPROVAL REQUIRED — ACTIVATION]
-- Run ONLY during the approved maintenance window with the Web app stopped.
SET XACT_ABORT ON;

DECLARE @OperatorUserId NVARCHAR(450) = N'<REPLACE-WITH-VERIFIED-ADMIN-USER-ID>';
DECLARE @ExpectedCutoverDate DATE = '<REPLACE-WITH-EXPECTED-YYYY-MM-DD>';

BEGIN TRANSACTION;

-- Guard 1: Verify active Admin operator identity.
IF NOT EXISTS (
    SELECT 1
    FROM [AspNetUsers] u
    INNER JOIN [AspNetUserRoles] ur ON ur.UserId = u.Id
    INNER JOIN [AspNetRoles] r ON r.Id = ur.RoleId
    WHERE u.Id = @OperatorUserId
      AND u.IsActive = 1
      AND r.NormalizedName = 'ADMIN'
)
    THROW 51001, 'ABORT: @OperatorUserId is missing, inactive, or not in ADMIN role.', 1;

-- Guard 2: Verify CutoverDate is set and matches the approved cutover date.
IF NOT EXISTS (
    SELECT 1
    FROM [AccountingSettings]
    WHERE Id = 1
      AND CutoverDate IS NOT NULL
      AND CutoverDate = @ExpectedCutoverDate
)
    THROW 51002, 'ABORT: AccountingSettings singleton is missing, CutoverDate is NULL, or CutoverDate does not match @ExpectedCutoverDate.', 1;

-- Guard 3: Verify all 19 required mappings exist, are active, and are postable.
IF (
    SELECT COUNT(*)
    FROM [AccountMappings] m
    INNER JOIN [Accounts] a ON a.Id = m.AccountId
    WHERE m.NormalizedMappingKey IN (
        'CASH_ON_HAND','BANK_TRANSFER','VODAFONE_CASH','ACCOUNTS_RECEIVABLE','INVENTORY',
        'SUPPLIER_CREDIT_RECEIVABLE','ACCOUNTS_PAYABLE','CUSTOMER_CREDIT_LIABILITY',
        'OWNERS_CAPITAL','RETAINED_EARNINGS','OPENING_BALANCE_EQUITY',
        'SALES_REVENUE','SALES_RETURNS','SALES_DISCOUNTS','COGS','PURCHASE_DISCOUNTS',
        'INVENTORY_ADJUSTMENT','INVENTORY_SHORTAGE','INVENTORY_SURPLUS'
    )
      AND a.IsActive = 1
      AND a.IsPostable = 1
) <> 19
    THROW 51003, 'ABORT: One or more of the 19 required AccountMappings are missing, inactive, or non-postable.', 1;

-- Guard 4: Verify current UTC month and previous UTC day have Open monthly & annual periods.
DECLARE @TodayUtc DATE = CAST(SYSUTCDATETIME() AS DATE);
DECLARE @PrevUtcDay DATE = DATEADD(DAY, -1, @TodayUtc);
IF EXISTS (
    SELECT 1
    FROM (VALUES (@TodayUtc), (@PrevUtcDay)) AS d(TargetDate)
    WHERE NOT EXISTS (
        SELECT 1
        FROM [AccountingPeriods] m
        INNER JOIN [AccountingPeriods] a ON a.Id = m.ParentAnnualPeriodId
        WHERE m.Month IS NOT NULL
          AND d.TargetDate BETWEEN m.StartDate AND m.EndDate
          AND m.Status = 1
          AND a.Status = 1
    )
)
    THROW 51004, 'ABORT: Current or previous UTC date does not fall within an Open monthly and parent annual period.', 1;

UPDATE [AccountingSettings]
SET IsPurchasingIntegrationActive = 1,
    IsSalesIntegrationActive = 1,
    IsInventoryIntegrationActive = 1,
    UpdatedAtUtc = SYSUTCDATETIME(),
    UpdatedByUserId = @OperatorUserId
WHERE Id = 1
  AND CutoverDate = @ExpectedCutoverDate;

IF @@ROWCOUNT <> 1
    THROW 51005, 'ABORT: Expected exactly 1 AccountingSettings row updated.', 1;

SELECT Id, CutoverDate, IsPurchasingIntegrationActive, IsSalesIntegrationActive, IsInventoryIntegrationActive, UpdatedAtUtc, UpdatedByUserId
FROM [AccountingSettings]
WHERE Id = 1;

COMMIT TRANSACTION;
```

---

## 3. Post-Activation Smoke Verification (`[READ-ONLY]` after controlled smoke test)

1. Resume the Web application and verify one controlled low-risk operational cycle (purchase → sale → payment/return or adjustment).
2. Confirm:
   - Every new posted `JournalEntry` satisfies `TotalDebit = TotalCredit > 0`, contiguous unique `JE-YYYY-NNNNNN` numbers, and `0` duplicate `(SourceModule, SourceDocumentType, SourceDocumentId, PostingKey)` rows.
   - `5110 Purchase Discounts Received` ending balance = `0.00` (check `PurchaseDiscountReport` for `Recognition - Reversal`).
   - `/Accounting/OpeningBalances` shows `0.00` **incremental** variance on all 5 control accounts (`1120`, `2120`, `2110`, `1140`, `1130`) vs. the Section 0.3 baseline.
   - `TrialBalance.IsBalanced`, `BalanceSheet.IsBalanced`, and `CashFlowStatement.IsReconciled` are all `true`.
   - **Dashboard (`/`)**: displays all three modules active; `Cash & Bank Balance` matches `BalanceSheet` / `CashFlowStatement.ClosingCash`; **`Adjusted Gross Profit`**, `Operating Expenses`, and `Net Income` match `IncomeStatement`.

---

## 4. Rollback / Emergency Disable Procedure (`[APPROVAL REQUIRED — ROLLBACK]`)

> **`PRECAUTION` — Consequences of Disabling Flags While Writes Continue (P-02):**  
> Setting the three flags back to `0` stops new GL postings **but does NOT stop operational modules from accepting writes**. Any sales, purchases, payments, returns, or stock adjustments recorded while flags are `0` will create **unposted operational documents** that cause permanent GL/subledger drift and **fail closed later** when returned (`G-02` `OriginalJournalEntryNotFound`) or voided (`UQ-04` `OriginalJournalEntryNotFound`).  
> **Whenever drift is unacceptable, stop the Web app / enter maintenance mode BEFORE disabling flags**, and record the exact UTC timestamp and last `JE-YYYY-NNNNNN` number immediately.

```sql
-- [APPROVAL REQUIRED — ROLLBACK]
-- Record current UTC time and last posted JE number BEFORE disabling.
SET XACT_ABORT ON;

DECLARE @OperatorUserId NVARCHAR(450) = N'<REPLACE-WITH-VERIFIED-ADMIN-USER-ID>';

BEGIN TRANSACTION;

IF NOT EXISTS (
    SELECT 1
    FROM [AspNetUsers] u
    INNER JOIN [AspNetUserRoles] ur ON ur.UserId = u.Id
    INNER JOIN [AspNetRoles] r ON r.Id = ur.RoleId
    WHERE u.Id = @OperatorUserId
      AND u.IsActive = 1
      AND r.NormalizedName = 'ADMIN'
)
    THROW 52001, 'ABORT: @OperatorUserId is missing, inactive, or not in ADMIN role.', 1;

SELECT SYSUTCDATETIME() AS RollbackUtc;
SELECT FiscalYear, LastNumber FROM [JournalNumberSequences] ORDER BY FiscalYear;

UPDATE [AccountingSettings]
SET IsPurchasingIntegrationActive = 0,
    IsSalesIntegrationActive = 0,
    IsInventoryIntegrationActive = 0,
    UpdatedAtUtc = SYSUTCDATETIME(),
    UpdatedByUserId = @OperatorUserId
WHERE Id = 1;

IF @@ROWCOUNT <> 1
    THROW 52002, 'ABORT: Expected exactly 1 AccountingSettings row updated.', 1;

SELECT Id, CutoverDate, IsPurchasingIntegrationActive, IsSalesIntegrationActive, IsInventoryIntegrationActive, UpdatedAtUtc, UpdatedByUserId
FROM [AccountingSettings]
WHERE Id = 1;

COMMIT TRANSACTION;
```

**Post-Rollback Accounting Integrity Rules:**
1. **Never delete, edit, or mutate** posted `JournalEntry`, `StockMovement`, `CustomerCreditEntry`, `SupplierCreditEntry`, or `AccountingPeriodAuditLog` records.
2. **Paired Journal Entry Reversal Risk (P-02):** Corrections must use `/Accounting/JournalEntries` → **Reverse Entry** (mandatory reason; if the target period is closed, an Admin must reopen it first with an audit reason). **Never reverse only one leg** of a paired document posting:
   - Discounted Purchase Invoice: `InvoiceApproval` **AND** `DiscountAllocation` (otherwise `5110` will no longer clear to `0.00`).
   - Discounted Purchase Return: `ReturnApproval` **AND** `ReturnDiscountAllocationReversal`.
   - Sales Invoice: `InvoiceRevenue` **AND** `InvoiceCogs` (plus `PaymentPost` if paid).
   - Sales Return: `SalesReturnRevenue` **AND** `SalesReturnCogsReversal`.
   - Mixed Stocktake: `StocktakeSurplus` **AND** `StocktakeShortage`.
3. Re-run **all of Section 1** before re-activating.

---

## 5. Ongoing Operational Precautions & Known Limitations

| ID | Type | Guidance |
|---|---|---|
| **P-01** | `PRECAUTION` | **Freeze `CutoverDate` After Activation:** Neither `AccountingUseCases.SetCutoverDateAsync` nor `AccountingSettings.SetCutoverDate` blocks changing `CutoverDate` after opening balances or posted JEs exist. Do **not** alter `CutoverDate` once active (moving forward blocks legitimate dates with `BeforeCutoverDate`; moving backward opens posting prior to cutover opening balances). |
| **P-03** | `PRECAUTION` | **UTC Date Boundary for Periods:** `VoidSupplierPaymentAsync`, `VoidPaymentAsync`, `ManualAdjustment`, and `StocktakeSession` derive `EntryDate` from `DateOnly.FromDateTime(timestampUtc.UtcDateTime)`. Around midnight local time (`ar-EG`, UTC+2), UTC falls on the previous calendar day—ensure both days' periods are open and `>= CutoverDate`. |
| **P-04** | `PRECAUTION` | **`/seed` Access Token Hygiene:** After verifying explicit `/seed` provisioning, rotate or disable `InitialSetup:AccessToken` in operational configuration so `/seed` cannot be re-invoked unnecessarily. |
| **G-04 / M-02 / M-03** | Known Limitation *(Deferred)* | Historical `asOfDate` reconciliation has known limitations: (a) `CustomerCreditEntries`/`SupplierCreditEntries` filter by `OccurredAtUtc` rather than business date; (b) `Inventory` (`1130`) sums **live** `StockBalances.RemainingValue` without `asOfDate`; (c) **M-02** voided payments reverse on cancellation date while subledgers check current `Status == Active`; (d) **M-03** full-history reconciliation includes pre-cutover rows. Rely on **current-date** reconciliation (`asOfDate >= latest activity/void date`) for cutover-backed balances. |
| **G-05** | Known Limitation *(Deferred)* | Purchasing Supplier Credit Settlement (`SettleSupplierCreditAsync`) and Supplier Refund (`RecordSupplierRefundAsync`) are fully implemented in Domain/Application/Infrastructure (and GL-integrated), but have **no MVC Controller/Razor UI** yet. |
