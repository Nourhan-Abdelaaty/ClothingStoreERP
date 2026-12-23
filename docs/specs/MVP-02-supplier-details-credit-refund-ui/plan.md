# Supplier Details, Credit Settlement & Refund UI — Implementation Plan

**Feature ID:** MVP-02 (closes `G-05`)  
**Folder:** `docs/specs/MVP-02-supplier-details-credit-refund-ui/`  
**Status:** Approved Plan — Pending Implementation Approval (No Code Changes Yet)  
**Execution Order:** 4 of 5 (`MVP-01` → `MVP-03` → `MVP-04` → **`MVP-02`** → `MVP-05`)

---

## 1. Files Expected to Change

### Application & Infrastructure (Minimal Read-Only Query Addition Only)
1. `src/ClothingStoreERP.Application/Purchasing/PurchasingContracts.cs`
   - Add read-only summary DTO `SupplierPayableSummaryResult(decimal UnpaidPayableBalance, int OpenInvoiceCount, IReadOnlyList<PurchaseInvoiceSummaryResult> OpenInvoices)` (exact shape finalized when checking `PurchasingStore` balance helpers).
   - Add `GetSupplierPayableSummaryAsync(Guid supplierId, CancellationToken)` on `IPurchasingStore` and `IPurchasingUseCases`.
2. `src/ClothingStoreERP.Infrastructure/Purchasing/PurchasingStore.cs`
   - Implement `GetSupplierPayableSummaryAsync` reusing the existing `INT-BUG-01` balance helpers (`ComputeEffectiveReturnedPayableReduction`, `GetCreditSettledForInvoiceAsync`, `GetReturnOverpaymentCreditsIssuedForInvoiceAsync`) — **zero** modification to existing write paths or accounting rules.
3. `src/ClothingStoreERP.Application/Purchasing/PurchasingUseCases.cs`
   - Delegate `GetSupplierPayableSummaryAsync` to `_store`.

### Web Layer
4. `src/ClothingStoreERP.Web/Models/PurchasingViewModels.cs`
   - Add `SupplierDetailsViewModel` (Supplier, `SupplierCreditBalance`, `UnpaidPayableBalance`, `OpenInvoiceCount`, `OpenInvoices`, `CreditEntries`, `Refunds`, `RefundPageNumber`, `RefundPageSize`).
   - Add `SettleSupplierCreditFormViewModel` (SupplierId, SupplierName, AvailableCredit, PurchaseInvoiceId, Amount, SettlementDate, Notes, ReturnTo, EligibleInvoices).
   - Add `RecordSupplierRefundFormViewModel` (SupplierId, SupplierName, AvailableCredit, Amount, RefundDate, PaymentMethod, PurchaseReturnId, ReferenceNumber, Notes, ReturnTo, EligibleReturns).
5. `src/ClothingStoreERP.Web/Controllers/PurchasingController.cs`
   - Add actions:
     - `GET SupplierDetails(Guid id, int refundPageNumber = 1, int refundPageSize = PurchasingDefaults.DefaultPageSize, CancellationToken)`
     - `GET SettleSupplierCredit(Guid supplierId, Guid? purchaseInvoiceId = null, string? returnTo = null, CancellationToken)`
     - `POST SettleSupplierCredit(SettleSupplierCreditFormViewModel model, CancellationToken)`
     - `GET RecordSupplierRefund(Guid supplierId, Guid? purchaseReturnId = null, string? returnTo = null, CancellationToken)`
     - `POST RecordSupplierRefund(RecordSupplierRefundFormViewModel model, CancellationToken)`
   - Reuse existing `AddPurchasingErrors(...)` and `GetCurrentUserId()`.
6. `src/ClothingStoreERP.Web/Navigation/SidebarNavigation.cs`
   - Add `"SupplierDetails"`, `"SettleSupplierCredit"`, `"RecordSupplierRefund"` to `PurchasingSupplierActions` (`lines 87–92`) so sidebar highlights `Suppliers` cleanly on all three screens.
7. `src/ClothingStoreERP.Web/Views/Purchasing/Suppliers.cshtml`
   - Link supplier name and add `View Details` button targeting `SupplierDetails`.
8. `src/ClothingStoreERP.Web/Views/Purchasing/InvoiceDetails.cshtml`
   - Add contextual `Settle Supplier Credit` link when invoice is `Approved`, `RemainingBalance > 0`, and supplier has credit > 0 (or link to `SupplierDetails`).
9. `src/ClothingStoreERP.Web/Views/Purchasing/ReturnDetails.cshtml`
   - Add contextual `Record Supplier Refund` link when return is `Approved` and created supplier credit / supplier has credit > 0.
10. **New Views:**
    - `src/ClothingStoreERP.Web/Views/Purchasing/SupplierDetails.cshtml` (modeled on `Sales/CustomerDetails.cshtml`).
    - `src/ClothingStoreERP.Web/Views/Purchasing/SettleSupplierCredit.cshtml`.
    - `src/ClothingStoreERP.Web/Views/Purchasing/RecordSupplierRefund.cshtml`.
11. `src/ClothingStoreERP.Web/wwwroot/js/purchasing.js` (inspect existing JS; reuse existing payment-method `ReferenceNumber` toggle helper for `RecordSupplierRefund`, and auto-update max-amount hint on `SettleSupplierCredit` invoice selection).
12. `src/ClothingStoreERP.Web/Resources/SharedResource.resx` & `SharedResource.ar-EG.resx`.

### Tests
13. `tests/ClothingStoreERP.UnitTests/Purchasing/SupplierPayableSummaryTests.cs` (new) — verify `GetSupplierPayableSummaryAsync` matches `INT-BUG-01` invoice balance and GL 2110 rules (including voided payments, returns with overpayment credit, settled credits, and a **supplier with > 100 relevant approved invoices** confirming zero truncation at `MaxPageSize = 100`).
14. `tests/ClothingStoreERP.UnitTests/Web/PurchasingSupplierCreditControllerTests.cs` (new) — verify GET/POST flows, error mapping, `Cash` reference clearing, safe `returnTo` redirect whitelist, `[Authorize(Policy = "AdminOnly")]`.
15. `tests/ClothingStoreERP.IntegrationTests/Purchasing/` (new or extend existing Purchasing/INT-001 test) — end-to-end MVC POST for `SettleSupplierCredit` and `RecordSupplierRefund` with purchasing integration active, verifying GL `1140`, `2110`, `1110`/`1115`/`1116` reconcile to `0.00` variance.

---

## 2. Implementation Sequence

1. Verify all `SupplierCreditEntryType`, `PurchasingError.Code`, and string-length constants in Domain/Infrastructure.
2. Add read-only `GetSupplierPayableSummaryAsync` (Application + Infrastructure) + unit tests confirming exact parity with `INT-BUG-01`.
3. Add EN/AR localization keys and run `SharedResourceTests`.
4. Add ViewModels, `PurchasingController` actions, and `SidebarNavigation.PurchasingSupplierActions`.
5. Build `SupplierDetails.cshtml`, `SettleSupplierCredit.cshtml`, `RecordSupplierRefund.cshtml`, and link from `Suppliers.cshtml`, `InvoiceDetails.cshtml`, and `ReturnDetails.cshtml`.
6. Reuse `_Pagination.cshtml` (from MVP-01) for the Supplier Refunds table.
7. Run unit tests, Release build, and (once approved) isolated integration tests.

---

## 3. Verification Strategy

- Confirm **zero** changes to accounting journal generation or `INT-BUG-01` formulas.
- Confirm `Suppliers.cshtml` keeps zero N+1 balance queries.
- Verify RTL/LTR rendering on all 3 new views (numbers/dates/codes `dir="ltr"`, Arabic labels complete).
- Verify all error messages returned by `SettleSupplierCreditAsync` and `RecordSupplierRefundAsync` resolve to localized text (no raw English fallback keys).
