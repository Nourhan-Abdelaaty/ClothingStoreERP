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
            var rejected = Math.min(qtyMilli, Math.max(0, parseScaled(rejectedEl.value, 3)));
            acceptedEl.value = formatScaled3Trimmed(qtyMilli - rejected);
        } else if (target.matches(".js-accepted-qty")) {
            var accepted = Math.min(qtyMilli, Math.max(0, parseScaled(acceptedEl.value, 3)));
            rejectedEl.value = formatScaled3Trimmed(qtyMilli - accepted);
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

    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll(".js-invoice-form").forEach(initInvoiceForm);
        document.querySelectorAll(".js-payment-form").forEach(initPaymentReferenceToggle);
        document.querySelectorAll("[data-settle-credit-form]").forEach(initSettleCreditForm);
        document.querySelectorAll('form[method="post" i]').forEach(initDuplicateSubmitGuard);
    });
})();
