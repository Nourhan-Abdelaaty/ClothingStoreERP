# Supplier Details, Credit Settlement & Refund UI — Specification

**Feature ID:** MVP-02 (closes `G-05`)  
**Folder:** `docs/specs/MVP-02-supplier-details-credit-refund-ui/`  
**Status:** Implemented & Extended — Verified on `2027-01-01` (now includes `VoidSupplierRefund`, `SupplierCreditLedger`, `SupplierRefunds`, `SupplierStatement`, and permission-gated UI)  
**Execution Order:** 4 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → **`MVP-02`** → `MVP-05`)  
**Scope:** Single-shop retail MVP (`en-US` LTR / `ar-EG` RTL). Expose existing Purchasing backend supplier credit and refund capabilities in MVC UI, plus Supplier Details / Statement view mirroring `Sales/CustomerDetails.cshtml`.  
**References:** `docs/specs/ACC-001-accounting/` (Phase 4 / `ACC-OQ-06`), `docs/specs/PUR-001/`, `docs/specs/INT-001/` (`G-05`, `INT-BUG-01`), `docs/specs/MVP-01-shared-pagination/`

---

## 1. Objective

Eliminate gap `G-05`: Purchasing already implements full backend support (including atomic GL posting to `1140` `SUPPLIER_CREDIT_RECEIVABLE`, `2110` `ACCOUNTS_PAYABLE`, and cash/bank accounts) for supplier credit balances, credit ledger history, settling supplier credit against open approved invoices, and recording/searching supplier refunds — yet the MVC UI has **no Supplier Details page and no screens or buttons** for any of these workflows.

Currently, a real retail shop cannot view a supplier's credit balance, apply supplier credit to a new invoice, or record a cash/bank refund from a supplier without direct database or code manipulation.

---

## 2. Current Implementation Findings

### 2.1 Existing Backend Contracts (Reuse Directly — Do Not Duplicate)
Verified in `src/ClothingStoreERP.Application/Purchasing/PurchasingContracts.cs` (lines 554–602, 716–737):

| Method on `IPurchasingUseCases` | Input / Key Fields | Output | Notes |
|--------------------------------|--------------------|--------|-------|
| `GetSupplierAsync(Guid supplierId)` | `supplierId` | `PurchasingResult<SupplierResult>` | `SupplierResult` (`lines 137–148`) has **only** master data (`Id`, `Name`, `Phone`, `Email`, `Address`, `Notes`, `IsActive`, audit fields) — **no** AP unpaid balance or supplier credit balance. |
| `GetSupplierCreditBalanceAsync(Guid supplierId)` | `supplierId` | `PurchasingResult<decimal>` | Authoritative `1140` subledger balance for supplier. |
| `GetSupplierCreditEntriesAsync(Guid supplierId)` | `supplierId` | `PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>` | `Id`, `SupplierId`, `EntryType`, `Direction`, `Amount`, `PurchaseReturnId`, `PurchaseInvoiceId`, `SupplierRefundId`, `Notes`, `OccurredAtUtc`, `PerformedByUserId`. |
| `SettleSupplierCreditAsync(SettleSupplierCreditInput, performedByUserId)` | `PurchaseInvoiceId`, `Amount`, `SettlementDate`, `Notes?` | `PurchasingResult<Guid>` | Posts credit settlement against an approved invoice with remaining payable > 0 (`INT-BUG-01` verified). |
| `RecordSupplierRefundAsync(RecordSupplierRefundInput, performedByUserId)` | `SupplierId`, `Amount`, `RefundDate`, `PaymentMethod`, `PurchaseReturnId?`, `ReferenceNumber?`, `Notes?` | `PurchasingResult<Guid>` | Records cash/bank/VodafoneCash refund reducing supplier credit. |
| `SearchSupplierRefundsAsync(SupplierRefundSearchCriteria)` | `SupplierId?`, `FromDate?`, `ToDate?`, `PageNumber`, `PageSize` | `PurchasingResult<PagedResult<SupplierRefundResult>>` | Returns `RefundNumber`, `PurchaseReturnId`, `Amount`, `Currency`, `RefundDate`, `PaymentMethod`, `ReferenceNumber`, `Notes`, `CreatedAtUtc`, `CreatedByUserId`. |

### 2.2 Existing MVC Gaps
- `PurchasingController.cs` only exposes `Suppliers`, `CreateSupplier`, `EditSupplier`, `ActivateSupplier`, `DeactivateSupplier` (no `SupplierDetails`, `SettleSupplierCredit`, `RecordSupplierRefund`, or `Refunds`).
- `Purchasing/Suppliers.cshtml` (line 96) only shows `Edit` and `Activate/Deactivate` row buttons — no link to a Supplier Details page and no balance columns.
- `SidebarNavigation.cs` (`PurchasingSupplierActions`, lines 87–92) lists only `Suppliers`, `CreateSupplier`, `EditSupplier`.
- **Update (2027-01-01 — Implemented Post-MVP):** `VoidSupplierRefundAsync`, `SupplierRefund.Void(...)`, `SupplierCreditEntryType.RefundVoidReversal`, GL reversal, `_VoidSupplierRefundModal.cshtml`, dedicated `SupplierCreditLedger` and `SupplierRefunds` pages, `SupplierStatement` (print/Excel), and `IScreenPermissionService` UI gating (`PurchasingPayments`) are all **implemented** in the live codebase (migration `20270101192412_AddSupplierRefundVoidSupport`). The original MVP-02 non-goal below is preserved for historical context only.

### 2.3 Reference UI Pattern
`src/ClothingStoreERP.Web/Views/Sales/CustomerDetails.cshtml` (lines 1–120) establishes the exact layout convention to mirror:
- Breadcrumb + title + status badge + contact subtitle + header action buttons (`Settle Credit`, `Record Refund`, `Edit`, `Activate/Deactivate`, `Back`).
- KPI summary cards row (Payable Balance, Supplier Credit Balance, Open Invoices Count, Total Refunds / Credit Entries).
- Contact info card + tabbed or stacked tables (Credit Ledger Entries, Open Payable Invoices, Recent Refunds, Recent Invoices/Returns links).

---

## 3. Proposed User Workflows

### 3.1 Supplier Details & Statement (`GET /Purchasing/SupplierDetails/{id}`)
1. User clicks supplier name or `View Details` button on `Purchasing/Suppliers.cshtml` (or clicks a supplier link from invoice/return details).
2. Screen loads:
   - Master profile & status (`GetSupplierAsync`).
   - Supplier Credit Balance (`GetSupplierCreditBalanceAsync`).
   - Unpaid AP Remaining Balance across approved invoices for this supplier (computed cleanly from `SearchInvoicesAsync` / existing store — see §3.4 note on >100 invoices).
   - **Action buttons:** `Settle Supplier Credit` (enabled when credit balance > 0 and open invoices exist), `Record Supplier Refund` (enabled when credit balance > 0), `Record Payment` (links to existing `CreatePayment?supplierId={id}`), `Edit`, `Activate/Deactivate`.
   - **Open Payable Invoices table** (links to `InvoiceDetails`, quick `Settle Credit` link pre-selecting that invoice).
   - **Supplier Credit Ledger table** (`OccurredAtUtc`, `EntryType`, `Direction` badge, `Amount`, linked source document `PurchaseReturn` / `PurchaseInvoice` / `SupplierRefund` where available, `Notes`).
   - **Supplier Refunds table** (`RefundNumber`, `RefundDate`, `PaymentMethod`, `ReferenceNumber`, `Amount`, linked `PurchaseReturnId` if any, `Notes`), paginated with `_Pagination.cshtml` (from MVP-01) when `TotalCount > 0`.

### 3.2 Settle Supplier Credit (`GET/POST /Purchasing/SettleSupplierCredit`)
1. Accessible from `SupplierDetails` (with `supplierId`, optional `purchaseInvoiceId`) or `InvoiceDetails` (when supplier has credit > 0 and invoice has remaining balance > 0).
2. Shows read-only context: Supplier Name, Current Available Supplier Credit (`EGP`).
3. Form fields:
   - `PurchaseInvoiceId` — dropdown of this supplier's `Approved` invoices with `RemainingBalance > 0` (displays `InvoiceNumber`, date, final total, remaining balance).
   - `Amount` (`decimal`, invariant binder, `> 0.01`, hint showing `min(AvailableCredit, SelectedInvoice.RemainingBalance)`).
   - `SettlementDate` (`DateOnly`, default `DateOnly.FromDateTime(DateTime.Today)`).
   - `Notes` (optional, max 1000 chars per backend limit — verify constant on `SupplierCreditEntry` / `PurchasingStore` during implementation).
4. On POST:
   - Calls `IPurchasingUseCases.SettleSupplierCreditAsync(...)` with current authenticated user ID.
   - On success: sets `TempData` success alert and redirects to `SupplierDetails/{supplierId}` (or `InvoiceDetails/{purchaseInvoiceId}` if invoked from invoice details via safe return target).
   - On failure: maps all `PurchasingError` codes to localized messages via existing `AddPurchasingErrors(...)`, repopulates dropdowns/credit balance, and returns form view.

### 3.3 Record Supplier Refund (`GET/POST /Purchasing/RecordSupplierRefund`)
1. Accessible from `SupplierDetails` (with `supplierId`) or `ReturnDetails` (when linked return issued overpayment credit and supplier credit > 0).
2. Shows read-only context: Supplier Name, Current Available Supplier Credit (`EGP`).
3. Form fields:
   - `Amount` (`decimal`, invariant binder, `> 0`, `<= AvailableCredit`).
   - `RefundDate` (`DateOnly`, default `DateOnly.FromDateTime(DateTime.Today)`).
   - `PaymentMethod` (`Cash` / `BankTransfer` / `VodafoneCash` — matches existing `Purchasing_PaymentMethod_*` keys).
   - `ReferenceNumber` (optional/required depending on existing `PurchasingStore.RecordSupplierRefundAsync` rule; UI clears & disables input when `PaymentMethod == Cash`, matching `Purchasing/CreatePayment` convention!).
   - `PurchaseReturnId` (optional dropdown of approved returns for this supplier, or pre-selected when navigated from `ReturnDetails`).
   - `Notes` (optional).
4. On POST:
   - Calls `IPurchasingUseCases.RecordSupplierRefundAsync(...)`.
   - On success: redirects to `SupplierDetails/{supplierId}` with localized success alert including the generated refund number or confirmation.
   - On failure: displays localized errors and repopulates context.

### 3.4 Open AP Balance Calculation (Approved Decision)
Because `SupplierResult` lacks `UnpaidPayableBalance`, the approved approach is:
- Add a minimal, read-only `GetSupplierPayableSummaryAsync(Guid supplierId, CancellationToken)` helper on `IPurchasingStore` / `IPurchasingUseCases`.
- Reuse the exact existing `INT-BUG-01` balance calculation rules and helpers in `PurchasingStore` (`ComputeEffectiveReturnedPayableReduction`, `GetCreditSettledForInvoiceAsync`, `GetReturnOverpaymentCreditsIssuedForInvoiceAsync`) — **zero** duplicated balance logic, **zero** changes to accounting/posting behavior, and **zero** schema changes.
- Query all relevant approved invoices for the supplier so totals and open invoice lists are **never** silently truncated at `PurchasingDefaults.MaxPageSize = 100`.
- Test coverage must explicitly verify suppliers with **more than 100 relevant records**.

### 3.5 Non-Goals / Out of Scope
- Do **not** add Supplier Refund void/reversal (backend method does not exist).
- Do **not** modify GL posting rules (`1140`, `2110`, `1110`, `1115`, `1116`), `SupplierCreditEntry` immutability, or `INT-BUG-01` calculations.
- Do **not** add Supplier Credit columns to `Suppliers.cshtml` list table if doing so introduces N+1 queries (keep list lightweight with just the `Details` action link, or batch-load cleanly only if approved).

---

## 4. Validation & Authorization

- **Authorization:** `[Authorize(Policy = "AdminOnly")]` on `PurchasingController` (inherited by all new actions). Global `AutoValidateAntiforgeryTokenAttribute` applies to all POST actions.
- **Validation:**
  - Server-side validation in `PurchasingStore` remains authoritative (active/existing supplier, positive amount, amount <= available supplier credit, invoice belongs to supplier & is approved & has remaining payable > 0, valid open accounting period when purchasing integration is active, `ReferenceNumber` rules for non-cash methods).
  - Client/ViewModel validation: `[Required]`, `[Range(0.01, double.MaxValue)]` (invariant binder), `[StringLength]`, and `Cash` payment method clears/disables `ReferenceNumber` before submit (server also normalizes to `null` for `Cash` if needed).
  - Guard `returnTo` redirect parameter with strict whitelist (`"supplier"` / `"invoice"` / `"return"`) — never accept arbitrary URLs.

---

## 5. Localization & RTL/LTR Requirements

Add 1:1 keys to `SharedResource.resx` and `SharedResource.ar-EG.resx` covering:
- Titles & nav: `Purchasing_SupplierDetailsTitle`, `Purchasing_SupplierCreditLedgerTitle`, `Purchasing_SupplierRefundsTitle`, `Purchasing_SettleSupplierCreditTitle`, `Purchasing_RecordSupplierRefundTitle`, `Purchasing_OpenPayableInvoicesTitle`.
- KPI labels: `Purchasing_UnpaidPayableBalance`, `Purchasing_SupplierCreditBalance`, `Purchasing_AvailableCreditHint`, `Purchasing_OpenInvoicesCount`.
- Fields: `Purchasing_SettlementDate`, `Purchasing_RefundDate`, `Purchasing_RefundNumber`, `Purchasing_CreditDirection_In`, `Purchasing_CreditDirection_Out`, `Purchasing_CreditEntryType_*` (mapped to every `SupplierCreditEntryType` enum member).
- Actions & empty states: `Purchasing_SettleCredit`, `Purchasing_RecordRefund`, `Purchasing_NoCreditEntries`, `Purchasing_NoRefunds`, `Purchasing_NoOpenInvoices`, `Purchasing_CreditSettledSuccess`, `Purchasing_RefundRecordedSuccess`, `Purchasing_RefundVoidNotSupportedNote`.
- Error codes: verify every `PurchasingError.Code` returned by `SettleSupplierCreditAsync` and `RecordSupplierRefundAsync` has a localized `Purchasing_Error_{Code}` key.
- RTL/LTR: `dir="ltr"` on currency amounts, phone, email, invoice/return/refund numbers, dates; logical spacing (`ms-*`/`me-*`); Arabic default UI verified.

---

## 6. Edge Cases & Failure Handling

| Case | Expected Behavior |
|------|-------------------|
| Supplier ID not found | `404` / redirect to `Suppliers` with localized not-found alert (matching `InvoiceDetails` pattern). |
| Inactive supplier with credit balance or open payable | Still viewable on `SupplierDetails`; show `Inactive` badge; allow backend to enforce whether settlement/refund is permitted (do not hide existing balance!). |
| Supplier has `0.00` credit balance | Action buttons disabled or form redirects/shows clear localized message explaining no available credit. |
| Settlement amount exceeds invoice remaining balance or supplier credit | Backend rejects atomically; error rendered inline with form state preserved. |
| Concurrent payment/settlement reduces remaining balance before submit | Transaction fails cleanly with localized conflict/validation error; zero duplicate JE or overpayment. |
| Purchasing integration ON & period closed or original JE missing | Backend rejects atomically; localized error displayed; no partial DB write. |
| `PaymentMethod == Cash` with stale typed `ReferenceNumber` | JS clears & disables field; controller clears `ReferenceNumber = null` when `PaymentMethod == Cash`. |
| Supplier has > 100 approved invoices | Unpaid AP summary & open invoices query remain accurate (never truncated at 100). |
| `PurchaseReturnId` entered on refund does not belong to supplier | Dropdown only lists this supplier's approved returns; backend validates ownership. |

---

## 7. Dependencies & Risks

- **Soft dependency on MVP-01:** Reuse `_Pagination.cshtml` for the refunds table on `SupplierDetails`.
- **No schema changes / no migrations.**
- **Risk (Medium):** `SupplierCreditEntry` enum value names and `PurchasingError.Code` values must match the exact strings in `Domain/Purchasing/` and `PurchasingStore.cs` — verify every enum member and error code during `MVP-02-T01`.
- **Risk (Low):** Accidental N+1 query if balances are added to `Suppliers.cshtml` list — keep list page free of per-row balance queries unless implemented as a single grouped query.
