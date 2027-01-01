# Supplier Details, Credit Settlement & Refund UI — Tasks

**Feature ID:** MVP-02 (closes `G-05`)  
**Folder:** `docs/specs/MVP-02-supplier-details-credit-refund-ui/`  
**Status:** Closed & Extended — Verified (105-Invoice SQL, Cross-Supplier Guard, `PartiallyPaid` Fix, GL Reconciliation, `VoidSupplierRefund`, `SupplierStatement`, Permission Gating & 841/841 Unit Tests on `2027-01-01`)  
**Execution Order:** 4 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → **`MVP-02`** → `MVP-05`)

---

## Ordered Implementation Tasks

- **Implementation note:** `Purchasing_Amount` key added after live browser QA caught raw key display. `ExpectedSupplierId` cross-supplier check added to `SettleSupplierCreditInput`, `PurchasingUseCases`, `PurchasingStore`, and `PurchasingController`. `ComputePaymentState(totalPaid + totalSettled, balance.RemainingBalance)` fixed for partial credit settlements in `GetInvoiceAsync` and `GetSupplierPayableSummaryAsync`. **Follow-up (2026-12-23):** `SearchInvoicesAsync` updated to use grouped `SupplierCreditEntry` settlement + return overpayment credit queries and `ComputeInvoiceSummaryBalance` (reusing `ComputeEffectiveReturnedPayableReduction` and `ComputePaymentState`) so the invoice list matches `GetInvoiceAsync` and `GetSupplierPayableSummaryAsync`. **Follow-up (2027-01-01):** Added full `VoidSupplierRefundAsync` support (credit & GL reversal, `_VoidSupplierRefundModal.cshtml`, migration `20270101192412_AddSupplierRefundVoidSupport`), dedicated `SupplierCreditLedger` / `SupplierRefunds` / `SupplierStatement` pages, Excel exports, `PurchasingPayments` UI permission gating (plus safe `VoidRefund` redirect), `SupplierRefundId` link in `SupplierDetails`, `Voided:` Arabic localization in `SupplierStatement`, warehouse/settlement fields on `GetSupplierPayableSummaryAsync` open invoices, and unit test coverage across Domain, UseCases, Controller, and Localizer.

### [x] MVP-02-T01 — Audit Exact Enum Members, Limits & Error Codes
- **Files (Read-Only):** `Domain/Purchasing/SupplierCreditEntry.cs`, `Domain/Purchasing/SupplierRefund.cs`, `Infrastructure/Purchasing/PurchasingStore.cs`
- **Action:** List every `SupplierCreditEntryType`, `SupplierCreditDirection`, max-length constant, and `PurchasingError.Code` emitted by `SettleSupplierCreditAsync` and `RecordSupplierRefundAsync`.
- **Acceptance Criteria:**
  - Complete inventory of enum values and error codes used to drive resource keys and ViewModel `[StringLength]` attributes (zero guessed names).

### [x] MVP-02-T02 — Add Read-Only `GetSupplierPayableSummaryAsync`
- **Files:** `PurchasingContracts.cs`, `PurchasingUseCases.cs`, `PurchasingStore.cs`
- **Action:** Add read-only summary query returning unpaid AP total, open invoice count, and full list of open approved invoices for a supplier using existing `INT-BUG-01` balance helpers (no pagination truncation at 100).
- **Acceptance Criteria:**
  - Reuses `ComputeEffectiveReturnedPayableReduction` / credit-settled / overpayment-credit helpers with zero duplicated formula logic.
  - Zero schema changes, zero write-path changes, zero accounting/posting behavior changes.
  - Unit tests confirm exact parity after returns, overpayment credits, voided payments, credit settlements, and **suppliers with > 100 relevant approved invoices**.

### [x] MVP-02-T03 — Add EN/AR Localization Keys
- **Files:** `SharedResource.resx`, `SharedResource.ar-EG.resx`
- **Action:** Add all keys listed in `spec.md` §5 plus every missing `Purchasing_Error_{Code}` discovered in T01.
- **Acceptance Criteria:**
  - 1:1 EN/AR parity verified by `SharedResourceTests`.
  - No missing resource keys for any `SupplierCreditEntryType` or error code.

### [x] MVP-02-T04 — Add ViewModels, Controller Actions & Sidebar Highlighting
- **Files:** `PurchasingViewModels.cs`, `PurchasingController.cs`, `SidebarNavigation.cs`
- **Action:** Implement `SupplierDetails`, `SettleSupplierCredit` (GET/POST), `RecordSupplierRefund` (GET/POST), and update `PurchasingSupplierActions`.
- **Acceptance Criteria:**
  - All actions protected by `[Authorize(Policy = "AdminOnly")]` and global antiforgery token.
  - `Cash` payment method clears `ReferenceNumber` on POST.
  - `returnTo` parameter strictly whitelisted (`supplier` / `invoice` / `return`).
  - Not-found supplier redirects cleanly with localized error alert.
  - Sidebar keeps `Suppliers` active on all 3 new routes.

### [x] MVP-02-T05 — Create Supplier Details, Settle Credit & Record Refund Views
- **Files:**
  - `Views/Purchasing/SupplierDetails.cshtml`
  - `Views/Purchasing/SettleSupplierCredit.cshtml`
  - `Views/Purchasing/RecordSupplierRefund.cshtml`
  - `wwwroot/js/purchasing.js`
- **Action:** Build Razor views mirroring `Sales/CustomerDetails.cshtml`, reuse `_Pagination.cshtml` (MVP-01) for refunds history, wire `ReferenceNumber` toggle for `Cash` and max-settlement hint on invoice change.
- **Acceptance Criteria:**
  - Supplier Details shows AP balance, Supplier Credit balance, open payable invoices, credit ledger entries with linked document links, and paginated refunds history.
  - Refund void/reversal limitation clearly noted (no broken/dead buttons).
  - Full `en-US` LTR and `ar-EG` RTL support (`dir="ltr"` on codes/amounts/dates).

### [x] MVP-02-T06 — Add Contextual Entry Links
- **Files:** `Views/Purchasing/Suppliers.cshtml`, `Views/Purchasing/InvoiceDetails.cshtml`, `Views/Purchasing/ReturnDetails.cshtml`
- **Action:** Link supplier names / add `View Details` in `Suppliers.cshtml`; add contextual `Settle Supplier Credit` on `InvoiceDetails.cshtml` and `Record Supplier Refund` on `ReturnDetails.cshtml` when eligible.
- **Acceptance Criteria:**
  - No N+1 balance queries added to `Suppliers.cshtml`.
  - Users can complete full credit settlement and refund flows naturally from Suppliers, Invoices, and Returns screens.

### [x] MVP-02-T07 — Unit, Controller & Integration Verification
- **Files:** Unit tests for `GetSupplierPayableSummaryAsync` and `PurchasingController`; isolated integration test verifying GL `1140`/`2110`/cash reconciliation.
- **Action:** Verify all paths, failure rollbacks, closed period error feedback, `Cash` normalization, and Release build.
- **Acceptance Criteria:**
  - Release build `0 Warning(s) / 0 Error(s)`.
  - All unit tests pass.
  - Integration check confirms `0.00` variance across `1140`, `2110`, and cash/bank when purchasing integration is active (run only on approved isolated test DB).
