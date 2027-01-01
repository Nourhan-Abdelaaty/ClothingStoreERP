(function () {
    "use strict";

    // Parse a decimal string into an exact scaled integer (BigInt when supported).
    // Handles both '.' and ',' decimal separators safely and avoids floating-point drift.
    function parseScaled(raw, scale) {
        if (raw === null || raw === undefined) return 0;
        var text = String(raw).trim().replace(",", ".");
        if (!text) return 0;
        var match = text.match(/^(-)?(\d*)(?:\.(\d*))?$/);
        if (!match) return 0;

        var negative = match[1] === "-";
        var intPart = match[2] || "0";
        var fracPart = match[3] || "";

        if (fracPart.length > scale) {
            fracPart = fracPart.slice(0, scale);
        } else {
            while (fracPart.length < scale) {
                fracPart += "0";
            }
        }

        var combined = parseInt(intPart + fracPart, 10);
        if (!Number.isFinite(combined)) return 0;
        return negative ? -combined : combined;
    }

    function roundHalfAwayFromZero(numerator, denominator) {
        if (denominator === 0) return 0;
        var negative = numerator < 0;
        var absNum = Math.abs(numerator);
        var q = Math.floor(absNum / denominator);
        var r = absNum % denominator;
        if (r * 2 >= denominator) {
            q += 1;
        }
        return negative ? -q : q;
    }

    function formatScaled2(cents) {
        var negative = cents < 0;
        var abs = Math.abs(cents);
        var whole = Math.floor(abs / 100);
        var frac = String(abs % 100).padStart(2, "0");
        return (negative ? "-" : "") + whole + "." + frac;
    }

    function formatScaled3Trimmed(milli) {
        var negative = milli < 0;
        var abs = Math.abs(milli);
        var whole = Math.floor(abs / 1000);
        var frac = String(abs % 1000).padStart(3, "0").replace(/0+$/, "");
        return (negative ? "-" : "") + whole + (frac ? "." + frac : "");
    }

    function isReferenceNumberMethod(methodValue) {
        return methodValue === "2" || methodValue === "BankTransfer"
            || methodValue === "3" || methodValue === "VodafoneCash";
    }

    function setSelectValueIfPresent(selectEl, value) {
        if (!selectEl || selectEl.value === value) return;
        var hasOption = Array.from(selectEl.options).some(function (opt) {
            return opt.value === value;
        });
        if (!hasOption) return;
        if (selectEl.tomselect) {
            selectEl.tomselect.setValue(value, true);
        } else {
            selectEl.value = value;
        }
    }

    function updateReferenceNumberField(container, parentVisible) {
        if (!container) return;
        var methodEl = container.querySelector(".js-payment-method");
        var refGroupEl = container.querySelector(".js-reference-number-group");
        var refInputEl = container.querySelector(".js-reference-number-input");
        if (!refGroupEl) return;

        var methodValue = methodEl ? methodEl.value : "";
        var shouldShow = parentVisible && isReferenceNumberMethod(methodValue);
        refGroupEl.classList.toggle("d-none", !shouldShow);

        if (!shouldShow && refInputEl) {
            refInputEl.value = "";
        }
    }

    function reindexInvoiceRows(tbody) {
        var rows = tbody.querySelectorAll("tr.invoice-line-row");
        rows.forEach(function (row, idx) {
            row.querySelectorAll("input, select, textarea").forEach(function (el) {
                var name = el.getAttribute("name");
                if (name) {
                    el.setAttribute("name", name.replace(/Lines\[\d+\]/g, "Lines[" + idx + "]"));
                }
            });
        });
    }

    function recalculateInvoicePreview(form) {
        var tbody = form.querySelector("#invoice-lines-body");
        if (!tbody) return;

        var subtotalCents = 0;
        tbody.querySelectorAll("tr.invoice-line-row").forEach(function (row) {
            var acceptedInput = row.querySelector(".js-accepted-qty");
            var priceInput = row.querySelector(".js-unit-price");
            var totalCell = row.querySelector(".js-line-total");

            var acceptedMilli = Math.max(0, parseScaled(acceptedInput ? acceptedInput.value : 0, 3));
            var priceCents = Math.max(0, parseScaled(priceInput ? priceInput.value : 0, 2));
            var lineTotalCents = roundHalfAwayFromZero(acceptedMilli * priceCents, 1000);
            subtotalCents += lineTotalCents;

            if (totalCell) {
                totalCell.textContent = formatScaled2(lineTotalCents);
            }
        });

        var discountTypeEl = form.querySelector("#DiscountType");
        var discountValueEl = form.querySelector("#DiscountValue");
        var discountType = discountTypeEl ? discountTypeEl.value : "0";
        var discountValueCents = Math.max(0, parseScaled(discountValueEl ? discountValueEl.value : 0, 2));
        var discountCents = 0;

        if (discountType === "1" || discountType === "FixedAmount") {
            discountCents = Math.min(subtotalCents, discountValueCents);
        } else if (discountType === "2" || discountType === "Percentage") {
            var pctBasisPoints = Math.min(10000, discountValueCents);
            discountCents = roundHalfAwayFromZero(subtotalCents * pctBasisPoints, 10000);
        }

        var finalTotalCents = Math.max(0, subtotalCents - discountCents);

        var subtotalEl = form.querySelector("#preview-subtotal");
        var discountEl = form.querySelector("#preview-discount");
        var finalEl = form.querySelector("#preview-final-total");

        if (subtotalEl) subtotalEl.textContent = formatScaled2(subtotalCents);
        if (discountEl) discountEl.textContent = formatScaled2(discountCents);
        if (finalEl) finalEl.textContent = formatScaled2(finalTotalCents);

        // Simple 3-field payment summary below invoice total
        var summaryTotalEl = form.querySelector("#summary-invoice-total");
        var paidInputEl = form.querySelector("#InitialPaidAmount");
        var summaryRemainingEl = form.querySelector("#summary-remaining-amount");
        var paymentMethodGroupEl = form.querySelector("#initial-payment-method-group");
        var paymentMethodSelectEl = form.querySelector("#InitialPaymentMethod");
        var initialPaymentSection = form.querySelector(".js-initial-payment-section");

        var paidCents = Math.max(0, parseScaled(paidInputEl ? paidInputEl.value : 0, 2));
        var remainingCents = finalTotalCents - paidCents;

        if (summaryTotalEl) summaryTotalEl.value = formatScaled2(finalTotalCents);
        if (summaryRemainingEl) summaryRemainingEl.value = formatScaled2(remainingCents);

        var showMethod = paidCents > 0;
        if (paymentMethodGroupEl) {
            paymentMethodGroupEl.classList.toggle("d-none", !showMethod);
            if (paymentMethodSelectEl) {
                paymentMethodSelectEl.required = showMethod;
                if (!showMethod || !paymentMethodSelectEl.value) {
                    setSelectValueIfPresent(paymentMethodSelectEl, "Cash");
                }
            }
        }

        updateReferenceNumberField(initialPaymentSection, showMethod);
    }

    function syncRowQuantities(target) {
        var row = target.closest("tr.invoice-line-row");
        if (!row) return;

        var qtyEl = row.querySelector(".js-qty");
        var acceptedEl = row.querySelector(".js-accepted-qty");
        var rejectedEl = row.querySelector(".js-rejected-qty");
        if (!qtyEl || !acceptedEl || !rejectedEl) return;

        var qtyMilli = Math.max(0, parseScaled(qtyEl.value, 3));

        if (target.matches(".js-qty")) {
            var currentRejected = Math.min(qtyMilli, Math.max(0, parseScaled(rejectedEl.value, 3)));
            acceptedEl.value = formatScaled3Trimmed(qtyMilli - currentRejected);
            rejectedEl.value = formatScaled3Trimmed(currentRejected);
        } else if (target.matches(".js-rejected-qty")) {
            var rawRejected = Math.max(0, parseScaled(rejectedEl.value, 3));
            if (qtyMilli === 0) {
                var currentAccepted = Math.max(0, parseScaled(acceptedEl.value, 3));
                qtyEl.value = formatScaled3Trimmed(currentAccepted + rawRejected);
            } else {
                var rejected = Math.min(qtyMilli, rawRejected);
                acceptedEl.value = formatScaled3Trimmed(qtyMilli - rejected);
            }
        } else if (target.matches(".js-accepted-qty")) {
            var rawAccepted = Math.max(0, parseScaled(acceptedEl.value, 3));
            if (qtyMilli === 0) {
                var existingRejected = Math.max(0, parseScaled(rejectedEl.value, 3));
                qtyEl.value = formatScaled3Trimmed(rawAccepted + existingRejected);
            } else {
                var accepted = Math.min(qtyMilli, rawAccepted);
                rejectedEl.value = formatScaled3Trimmed(qtyMilli - accepted);
            }
        }
    }

    function initInvoiceForm(form) {
        var tbody = form.querySelector("#invoice-lines-body");
        var template = document.querySelector("#invoice-line-template");
        var addButton = form.querySelector("#add-invoice-line");

        if (addButton && tbody && template) {
            addButton.addEventListener("click", function () {
                var clone = template.content.cloneNode(true);
                tbody.appendChild(clone);
                reindexInvoiceRows(tbody);
                recalculateInvoicePreview(form);
            });
        }

        if (tbody) {
            tbody.addEventListener("click", function (event) {
                var btn = event.target.closest(".js-remove-line");
                if (!btn) return;
                var rows = tbody.querySelectorAll("tr.invoice-line-row");
                if (rows.length <= 1) return;
                btn.closest("tr.invoice-line-row").remove();
                reindexInvoiceRows(tbody);
                recalculateInvoicePreview(form);
            });
        }

        function handleInvoiceFormEvent(event) {
            var target = event.target;
            if (!target) return;
            if (target.matches(".js-qty, .js-accepted-qty, .js-rejected-qty")) {
                syncRowQuantities(target);
                recalculateInvoicePreview(form);
            } else if (target.matches(".js-unit-price, #DiscountValue, #DiscountType, #InitialPaidAmount, #InitialPaymentMethod")) {
                recalculateInvoicePreview(form);
            }
        }

        form.addEventListener("input", handleInvoiceFormEvent);
        form.addEventListener("change", handleInvoiceFormEvent);

        recalculateInvoicePreview(form);
    }

    function initPaymentReferenceToggle(container) {
        var methodEl = container.querySelector(".js-payment-method");
        if (!methodEl) return;

        function sync() {
            updateReferenceNumberField(container, true);
        }

        methodEl.addEventListener("change", sync);
        methodEl.addEventListener("input", sync);
        sync();
    }

    function initSettleCreditForm(form) {
        var selectEl = form.querySelector("#settleInvoiceSelect");
        var hintEl = form.querySelector("#settleMaxHint");
        var amountEl = form.querySelector("input[name='Amount']");
        if (!selectEl || !hintEl) return;

        var availableCreditCents = Math.max(0, parseScaled(form.getAttribute("data-available-credit"), 2));
        var hintLabel = form.getAttribute("data-hint-label") || "";
        var currencyLabel = form.getAttribute("data-currency-label") || "EGP";

        function sync() {
            var opt = selectEl.options[selectEl.selectedIndex];
            var remainingAttr = opt ? opt.getAttribute("data-remaining") : null;
            if (!remainingAttr) {
                return;
            }

            var remainingCents = Math.max(0, parseScaled(remainingAttr, 2));
            var maxCents = Math.min(availableCreditCents, remainingCents);
            var formattedMax = formatScaled2(maxCents);
            if (amountEl) {
                amountEl.setAttribute("max", formattedMax);
            }
            hintEl.textContent = "";
            if (hintLabel) {
                hintEl.appendChild(document.createTextNode(hintLabel + ": "));
            }
            var valueSpan = document.createElement("span");
            valueSpan.setAttribute("dir", "ltr");
            valueSpan.textContent = formattedMax + " " + currencyLabel;
            hintEl.appendChild(valueSpan);
        }

        selectEl.addEventListener("change", sync);
        sync();
    }

    function initDuplicateSubmitGuard(form) {
        if (form.dataset.submitGuardBound === "true") return;
        form.dataset.submitGuardBound = "true";

        var isSubmitting = false;

        form.addEventListener("submit", function (e) {
            if (isSubmitting) {
                e.preventDefault();
                return;
            }
            if (e.defaultPrevented) {
                return;
            }
            var submitter = e.submitter || null;
            var needsConfirm = Boolean(
                (submitter && submitter.getAttribute("data-confirm-message")) ||
                form.getAttribute("data-confirm-message")
            );
            if (needsConfirm && form.dataset.erpConfirmed !== "true") {
                return;
            }
            if (window.jQuery && window.jQuery.fn.valid && window.jQuery(form).data("validator") && !window.jQuery(form).valid()) {
                return;
            }
            isSubmitting = true;
            form.setAttribute("aria-busy", "true");
            form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(function (btn) {
                btn.disabled = true;
            });
        });

        window.addEventListener("pageshow", function (e) {
            if (e.persisted) {
                isSubmitting = false;
                form.removeAttribute("aria-busy");
                form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(function (btn) {
                    btn.disabled = false;
                });
            }
        });
    }

    function recalculatePurchaseReturnForm(form) {
        var invoiceRemainingCents = Math.max(0, parseScaled(form.getAttribute("data-invoice-remaining"), 2));
        var existingCreditCents = Math.max(0, parseScaled(form.getAttribute("data-supplier-credit"), 2));
        var currencyLabel = form.getAttribute("data-currency-label") || "EGP";

        var grossTotalCents = 0;
        var discountTotalCents = 0;
        var netTotalCents = 0;

        form.querySelectorAll("tr.js-purchase-return-line").forEach(function (row) {
            var qtyInput = row.querySelector(".js-pr-qty");
            var qtyMilli = Math.max(0, parseScaled(qtyInput ? qtyInput.value : 0, 3));
            var priceCents = Math.max(0, parseScaled(row.getAttribute("data-unit-price"), 2));
            var acceptedMilli = Math.max(0, parseScaled(row.getAttribute("data-accepted-qty"), 3));
            var alreadyReturnedMilli = Math.max(0, parseScaled(row.getAttribute("data-already-returned-qty"), 3));
            var receivedDiscountCents = Math.max(0, parseScaled(row.getAttribute("data-received-discount"), 2));
            var prevReversedDiscountCents = Math.max(0, parseScaled(row.getAttribute("data-previously-reversed-discount"), 2));

            var grossCents = roundHalfAwayFromZero(qtyMilli * priceCents, 1000);
            var remainingDiscountCents = Math.max(0, receivedDiscountCents - prevReversedDiscountCents);
            var discountCents = 0;

            if (grossCents > 0 && remainingDiscountCents > 0 && acceptedMilli > 0) {
                if (alreadyReturnedMilli + qtyMilli === acceptedMilli) {
                    // Matches backend ApplyPerLineDiscountProration final-return penny residual absorption.
                    discountCents = remainingDiscountCents;
                } else {
                    discountCents = roundHalfAwayFromZero(receivedDiscountCents * qtyMilli, acceptedMilli);
                    if (discountCents > remainingDiscountCents) {
                        discountCents = remainingDiscountCents;
                    }
                }
                if (discountCents > grossCents) {
                    discountCents = grossCents;
                }
                if (discountCents < 0) {
                    discountCents = 0;
                }
            }

            var netCents = grossCents - discountCents;
            grossTotalCents += grossCents;
            discountTotalCents += discountCents;
            netTotalCents += netCents;

            var discountCell = row.querySelector(".js-pr-line-discount");
            var netCell = row.querySelector(".js-pr-line-net");
            if (discountCell) discountCell.textContent = formatScaled2(discountCents);
            if (netCell) netCell.textContent = formatScaled2(netCents);

            var factorMilli = parseScaled(row.getAttribute("data-conversion-factor") || "1", 3);
            var basePreviewEl = row.querySelector(".js-pr-base-qty-preview");
            if (basePreviewEl) {
                if (factorMilli !== 1000 && qtyMilli > 0) {
                    var baseMilli = roundHalfAwayFromZero(qtyMilli * factorMilli, 1000);
                    basePreviewEl.textContent = "= " + formatScaled3Trimmed(baseMilli);
                } else {
                    basePreviewEl.textContent = "";
                }
            }
        });

        var payableReductionCents = Math.min(netTotalCents, invoiceRemainingCents);
        var newCreditCents = Math.max(0, netTotalCents - payableReductionCents);
        var availableCreditCents = existingCreditCents + newCreditCents;

        var grossEl = form.querySelector("#pr-preview-gross");
        var discountEl = form.querySelector("#pr-preview-discount");
        var netEl = form.querySelector("#pr-preview-net");
        var payableEl = form.querySelector("#pr-preview-payable-reduction");
        var newCreditEl = form.querySelector("#pr-preview-new-credit");
        var availableCreditEl = form.querySelector("#pr-preview-available-credit");
        var maxRefundEl = form.querySelector("#pr-max-refund");
        var noCreditWarningEl = form.querySelector("#pr-no-credit-warning");
        var refundAmountEl = form.querySelector(".js-pr-refund-amount");
        var remainingCreditEl = form.querySelector("#pr-remaining-credit-after-refund");
        var draftBtn = form.querySelector(".js-pr-draft-btn");

        if (grossEl) grossEl.textContent = formatScaled2(grossTotalCents);
        if (discountEl) discountEl.textContent = formatScaled2(discountTotalCents);
        if (netEl) netEl.textContent = formatScaled2(netTotalCents);
        if (payableEl) payableEl.textContent = formatScaled2(payableReductionCents);
        if (newCreditEl) newCreditEl.textContent = formatScaled2(newCreditCents);
        if (availableCreditEl) availableCreditEl.textContent = formatScaled2(availableCreditCents);
        if (maxRefundEl) maxRefundEl.textContent = formatScaled2(availableCreditCents) + " " + currencyLabel;
        if (noCreditWarningEl) noCreditWarningEl.classList.toggle("d-none", availableCreditCents > 0);

        var refundCents = Math.max(0, parseScaled(refundAmountEl ? refundAmountEl.value : 0, 2));
        if (refundAmountEl) {
            refundAmountEl.setAttribute("max", formatScaled2(availableCreditCents));
        }

        var showRefundDetails = refundCents > 0;
        form.querySelectorAll(".js-pr-refund-details").forEach(function (el) {
            el.classList.toggle("d-none", !showRefundDetails);
        });

        var refundSection = form.querySelector(".js-pr-refund-section");
        updateReferenceNumberField(refundSection, showRefundDetails);

        if (draftBtn) {
            draftBtn.disabled = showRefundDetails;
        }

        if (remainingCreditEl) {
            remainingCreditEl.textContent = formatScaled2(availableCreditCents - refundCents) + " " + currencyLabel;
        }
    }

    function initPurchaseReturnForm(form) {
        function handleEvent() {
            recalculatePurchaseReturnForm(form);
        }

        form.addEventListener("click", function (event) {
            var btn = event.target.closest("button[data-submit-action]");
            if (!btn) return;
            var hidden = form.querySelector(".js-pr-submit-action");
            if (hidden) {
                hidden.value = btn.getAttribute("data-submit-action") || "draft";
            }
        });

        form.addEventListener("submit", function (event) {
            var btn = event.submitter && event.submitter.closest("button[data-submit-action]");
            if (!btn) return;
            var hidden = form.querySelector(".js-pr-submit-action");
            if (hidden) {
                hidden.value = btn.getAttribute("data-submit-action") || "draft";
            }
        });

        form.addEventListener("input", handleEvent);
        form.addEventListener("change", handleEvent);

        var warehouseSelect = form.querySelector("#WarehouseId");
        var stockUrl = form.getAttribute("data-returnable-stock-url");
        var invoiceId = form.getAttribute("data-invoice-id");
        if (warehouseSelect && stockUrl && invoiceId) {
            var stockRefreshError = form.getAttribute("data-stock-refresh-error") || "";
            var activeRequestId = 0;
            warehouseSelect.addEventListener("change", function () {
                var whId = warehouseSelect.value || "";
                var requestId = ++activeRequestId;
                var url = stockUrl
                    + (stockUrl.indexOf("?") === -1 ? "?" : "&")
                    + "invoiceId=" + encodeURIComponent(invoiceId)
                    + "&warehouseId=" + encodeURIComponent(whId);

                fetch(url, { credentials: "same-origin", headers: { "Accept": "application/json" } })
                    .then(function (resp) {
                        if (!resp.ok) throw new Error("Failed to refresh stock");
                        return resp.json();
                    })
                    .then(function (items) {
                        if (requestId !== activeRequestId || !Array.isArray(items)) return;
                        var byLineId = {};
                        items.forEach(function (item) {
                            if (item && item.purchaseInvoiceLineId) {
                                byLineId[String(item.purchaseInvoiceLineId).toLowerCase()] = item;
                            }
                        });
                        form.querySelectorAll("tr.js-purchase-return-line").forEach(function (row) {
                            var lineId = String(row.getAttribute("data-invoice-line-id") || "").toLowerCase();
                            var info = byLineId[lineId];
                            if (!info) return;
                            var stockEl = row.querySelector(".js-pr-available-stock");
                            if (stockEl) {
                                stockEl.textContent = formatScaled3Trimmed(parseScaled(info.availableStockQuantity, 3));
                            }
                            var baseEl = row.querySelector(".js-pr-available-stock-base");
                            if (baseEl) {
                                baseEl.textContent = "(= " + formatScaled3Trimmed(parseScaled(info.availableStockBaseQuantity, 3)) + ")";
                            }
                        });
                    })
                    .catch(function () {
                        if (stockRefreshError) {
                            console.warn(stockRefreshError);
                        }
                    });
            });
        }

        recalculatePurchaseReturnForm(form);
    }

    function initCreatePaymentForm(form) {
        var selectEl = form.querySelector("#createPaymentInvoiceSelect");
        var amountEl = form.querySelector("input[name='Amount']");
        if (!selectEl || !amountEl) return;

        function sync() {
            var opt = selectEl.options[selectEl.selectedIndex];
            var remainingAttr = opt ? opt.getAttribute("data-remaining") : null;
            if (!remainingAttr) {
                amountEl.removeAttribute("max");
                return;
            }
            var remainingCents = Math.max(0, parseScaled(remainingAttr, 2));
            var formatted = formatScaled2(remainingCents);
            amountEl.setAttribute("max", formatted);
            amountEl.value = formatted;
        }

        selectEl.addEventListener("change", function () {
            sync();
        });

        var currentOpt = selectEl.options[selectEl.selectedIndex];
        var currentRemaining = currentOpt ? currentOpt.getAttribute("data-remaining") : null;
        if (currentRemaining) {
            var formattedMax = formatScaled2(Math.max(0, parseScaled(currentRemaining, 2)));
            amountEl.setAttribute("max", formattedMax);
            if (!amountEl.value || parseScaled(amountEl.value, 2) <= 0) {
                amountEl.value = formattedMax;
            }
        }
    }

    function initVoidSupplierRefundModal() {
        var modal = document.getElementById("voidSupplierRefundModal");
        if (!modal) return;
        modal.addEventListener("show.bs.modal", function (event) {
            var trigger = event.relatedTarget;
            if (!trigger) return;
            var idEl = document.getElementById("voidRefundId");
            var supplierEl = document.getElementById("voidRefundSupplierId");
            var returnToEl = document.getElementById("voidRefundReturnTo");
            var numberEl = document.getElementById("voidRefundNumber");
            var reasonEl = document.getElementById("voidRefundReasonInput");
            if (idEl) idEl.value = trigger.getAttribute("data-refund-id") || "";
            if (supplierEl) supplierEl.value = trigger.getAttribute("data-return-supplier-id") || "";
            if (returnToEl) returnToEl.value = trigger.getAttribute("data-return-to") || "";
            if (numberEl) numberEl.textContent = trigger.getAttribute("data-refund-number") || "";
            if (reasonEl) reasonEl.value = "";
        });
    }

    function initVoidSupplierPaymentModal() {
        var modal = document.getElementById("voidSupplierPaymentModal");
        if (!modal) return;
        modal.addEventListener("show.bs.modal", function (event) {
            var trigger = event.relatedTarget;
            if (!trigger) return;
            var idEl = document.getElementById("voidPaymentId");
            var returnInvoiceEl = document.getElementById("voidPaymentReturnInvoiceId");
            var numberEl = document.getElementById("voidPaymentNumber");
            var confirmEl = document.getElementById("voidPaymentConfirmMessage");
            var reasonEl = document.getElementById("voidPaymentReasonInput");
            if (idEl) idEl.value = trigger.getAttribute("data-payment-id") || "";
            if (returnInvoiceEl) returnInvoiceEl.value = trigger.getAttribute("data-return-invoice-id") || "";
            if (numberEl) numberEl.textContent = trigger.getAttribute("data-payment-number") || "";
            if (confirmEl) {
                confirmEl.textContent = trigger.getAttribute("data-confirm-message")
                    || confirmEl.getAttribute("data-default-message")
                    || "";
            }
            if (reasonEl) reasonEl.value = "";
        });
    }

    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll(".js-invoice-form").forEach(initInvoiceForm);
        document.querySelectorAll(".js-purchase-return-form").forEach(initPurchaseReturnForm);
        document.querySelectorAll(".js-payment-form").forEach(initPaymentReferenceToggle);
        document.querySelectorAll("[data-settle-credit-form]").forEach(initSettleCreditForm);
        document.querySelectorAll("[data-create-payment-form]").forEach(initCreatePaymentForm);
        document.querySelectorAll('form[method="post" i]').forEach(initDuplicateSubmitGuard);
        initVoidSupplierRefundModal();
        initVoidSupplierPaymentModal();
    });
})();
