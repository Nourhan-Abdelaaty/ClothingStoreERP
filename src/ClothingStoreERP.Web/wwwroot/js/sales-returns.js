(function () {
    "use strict";

    const form = document.getElementById("salesReturnForm");
    if (!form) return;

    const lookupUrl = form.dataset.lookupUrl || "/Sales/LookupVariant";
    const isRegistered = form.dataset.isRegistered === "true";
    const msgDuplicateSku = form.dataset.msgDuplicateSku || "This item has already been added to the invoice.";
    const msgVariantNotFound = form.dataset.msgVariantNotFound || "Variant not found.";
    const msgLookupError = form.dataset.msgLookupError || "Lookup failed.";
    const labelNone = form.dataset.labelDiscountNone || "None";
    const labelFixed = form.dataset.labelDiscountFixed || "Fixed Amount";
    const labelPct = form.dataset.labelDiscountPct || "Percentage (%)";
    const labelCash = form.dataset.labelMethodCash || "Cash";
    const labelBank = form.dataset.labelMethodBank || "Bank Transfer";
    const labelVodafone = form.dataset.labelMethodVodafone || "Vodafone Cash";
    const labelCredit = form.dataset.labelMethodCredit || "Customer Credit";

    const returnTypeSelect = document.getElementById("returnTypeSelect");
    const exchangeSection = document.getElementById("exchangeSection");
    const replacementLookupInput = document.getElementById("replacementLookupInput");
    const replacementLookupBtn = document.getElementById("replacementLookupBtn");
    const replacementLookupError = document.getElementById("replacementLookupError");
    const replacementLinesBody = document.getElementById("replacementLinesBody");
    const replacementDiscountType = document.getElementById("replacementDiscountType");
    const replacementDiscountValue = document.getElementById("replacementDiscountValue");
    const replacementPaymentsBody = document.getElementById("replacementPaymentsBody");
    const addReplacementPaymentBtn = document.getElementById("addReplacementPaymentBtn");

    function round2(n) {
        return Math.round((n + Number.EPSILON) * 100) / 100;
    }

    function showLookupError(msg) {
        if (!replacementLookupError) return;
        replacementLookupError.textContent = msg;
        replacementLookupError.classList.remove("d-none");
    }

    function clearLookupError() {
        if (!replacementLookupError) return;
        replacementLookupError.textContent = "";
        replacementLookupError.classList.add("d-none");
    }

    function createOption(value, text, selected) {
        const opt = document.createElement("option");
        opt.value = value;
        opt.textContent = text;
        if (selected) opt.selected = true;
        return opt;
    }

    function toggleExchangeSection() {
        if (!returnTypeSelect || !exchangeSection) return;
        const isExchange = returnTypeSelect.value === "Exchange";
        exchangeSection.classList.toggle("d-none", !isExchange);
        recalculatePreview();
    }

    function getReturnPreviewTotal() {
        let total = 0;
        document.querySelectorAll(".js-return-line").forEach(function (row) {
            const origQty = parseFloat(row.dataset.originalQty || "0") || 0;
            const effectiveTotal = parseFloat(row.dataset.effectiveTotal || "0") || 0;
            const qtyInput = row.querySelector(".js-return-qty");
            const qty = parseFloat(qtyInput ? qtyInput.value : "0") || 0;
            const lineEst = (origQty > 0 && qty > 0) ? round2(effectiveTotal * (qty / origQty)) : 0;
            const estEl = row.querySelector(".js-return-line-est");
            if (estEl) estEl.textContent = lineEst.toFixed(2);
            total += lineEst;
        });
        return round2(total);
    }

    function getReplacementPreviewTotal() {
        if (!returnTypeSelect || returnTypeSelect.value !== "Exchange" || !replacementLinesBody) return 0;
        let netSubtotal = 0;
        replacementLinesBody.querySelectorAll(".js-rep-line").forEach(function (row) {
            const price = parseFloat(row.dataset.unitPrice || "0") || 0;
            const qty = parseFloat(row.querySelector(".js-rep-qty")?.value || "0") || 0;
            const discType = row.querySelector(".js-rep-disc-type")?.value || "None";
            const discVal = parseFloat(row.querySelector(".js-rep-disc-val")?.value || "0") || 0;
            const gross = round2(price * qty);
            let discAmt = 0;
            if (discType === "FixedAmount") {
                discAmt = Math.min(gross, Math.max(0, discVal));
            } else if (discType === "Percentage") {
                discAmt = round2(gross * Math.min(100, Math.max(0, discVal)) / 100);
            }
            const net = Math.max(0, round2(gross - discAmt));
            const netEl = row.querySelector(".js-rep-net");
            if (netEl) netEl.textContent = net.toFixed(2);
            netSubtotal += net;
        });

        netSubtotal = round2(netSubtotal);
        const invDiscType = replacementDiscountType ? replacementDiscountType.value : "None";
        const invDiscVal = parseFloat(replacementDiscountValue ? replacementDiscountValue.value : "0") || 0;
        let invDiscAmt = 0;
        if (invDiscType === "FixedAmount") {
            invDiscAmt = Math.min(netSubtotal, Math.max(0, invDiscVal));
        } else if (invDiscType === "Percentage") {
            invDiscAmt = round2(netSubtotal * Math.min(100, Math.max(0, invDiscVal)) / 100);
        }
        return Math.max(0, round2(netSubtotal - invDiscAmt));
    }

    function recalculatePreview() {
        const retTotal = getReturnPreviewTotal();
        const isExchange = returnTypeSelect && returnTypeSelect.value === "Exchange";
        const repTotal = isExchange ? getReplacementPreviewTotal() : 0;
        const offset = isExchange ? Math.min(retTotal, repTotal) : 0;
        const diffDue = isExchange ? Math.max(0, round2(repTotal - retTotal)) : 0;
        const excess = isExchange ? Math.max(0, round2(retTotal - repTotal)) : retTotal;

        const setText = function (id, val) {
            const el = document.getElementById(id);
            if (el) el.textContent = val.toFixed(2);
        };

        setText("previewReturnTotal", retTotal);
        setText("previewReplacementTotal", repTotal);
        setText("previewExchangeOffset", offset);
        setText("previewDifferenceDue", diffDue);
        setText("previewExcessReturn", excess);
    }

    function reindexReplacementLines() {
        if (!replacementLinesBody) return;
        replacementLinesBody.querySelectorAll(".js-rep-line").forEach(function (row, idx) {
            row.querySelector(".js-rep-variant-id").name = `ReplacementLines[${idx}].ProductVariantId`;
            row.querySelector(".js-rep-sku-hidden").name = `ReplacementLines[${idx}].Sku`;
            row.querySelector(".js-rep-name-hidden").name = `ReplacementLines[${idx}].ProductName`;
            row.querySelector(".js-rep-price-hidden").name = `ReplacementLines[${idx}].UnitPrice`;
            row.querySelector(".js-rep-qty").name = `ReplacementLines[${idx}].Quantity`;
            row.querySelector(".js-rep-disc-type").name = `ReplacementLines[${idx}].LineDiscountType`;
            row.querySelector(".js-rep-disc-val").name = `ReplacementLines[${idx}].LineDiscountValue`;
        });
    }

    function addReplacementLine(variant) {
        if (!replacementLinesBody) return;

        // UD-08: Reject duplicate SKU/variant lines; never auto-merge.
        const existing = Array.from(replacementLinesBody.querySelectorAll(".js-rep-variant-id"))
            .some(function (input) { return input.value.toLowerCase() === String(variant.productVariantId).toLowerCase(); });
        if (existing) {
            showLookupError(msgDuplicateSku);
            return;
        }

        clearLookupError();
        const tr = document.createElement("tr");
        tr.className = "js-rep-line";
        tr.dataset.unitPrice = String(variant.sellingPrice);

        const tdItem = document.createElement("td");
        const skuDiv = document.createElement("div");
        skuDiv.className = "fw-semibold";
        skuDiv.dir = "ltr";
        skuDiv.textContent = variant.sku;
        const nameDiv = document.createElement("div");
        nameDiv.className = "small text-muted";
        nameDiv.textContent = variant.productName;

        const idHidden = document.createElement("input");
        idHidden.type = "hidden";
        idHidden.className = "js-rep-variant-id";
        idHidden.value = variant.productVariantId;

        const skuHidden = document.createElement("input");
        skuHidden.type = "hidden";
        skuHidden.className = "js-rep-sku-hidden";
        skuHidden.value = variant.sku;

        const nameHidden = document.createElement("input");
        nameHidden.type = "hidden";
        nameHidden.className = "js-rep-name-hidden";
        nameHidden.value = variant.productName;

        const priceHidden = document.createElement("input");
        priceHidden.type = "hidden";
        priceHidden.className = "js-rep-price-hidden";
        priceHidden.value = String(variant.sellingPrice);

        tdItem.append(skuDiv, nameDiv, idHidden, skuHidden, nameHidden, priceHidden);

        const tdPrice = document.createElement("td");
        tdPrice.className = "text-end";
        tdPrice.dir = "ltr";
        tdPrice.textContent = Number(variant.sellingPrice).toFixed(2);

        const tdQty = document.createElement("td");
        const qtyInput = document.createElement("input");
        qtyInput.type = "number";
        qtyInput.step = "0.001";
        qtyInput.min = "0.001";
        qtyInput.value = "1";
        qtyInput.className = "form-control form-control-sm js-rep-qty";
        qtyInput.dir = "ltr";
        qtyInput.required = true;
        tdQty.appendChild(qtyInput);

        const tdDiscType = document.createElement("td");
        const discTypeSel = document.createElement("select");
        discTypeSel.className = "form-select form-select-sm js-rep-disc-type";
        discTypeSel.append(
            createOption("None", labelNone, true),
            createOption("FixedAmount", labelFixed, false),
            createOption("Percentage", labelPct, false)
        );
        tdDiscType.appendChild(discTypeSel);

        const tdDiscVal = document.createElement("td");
        const discValInput = document.createElement("input");
        discValInput.type = "number";
        discValInput.step = "0.01";
        discValInput.min = "0";
        discValInput.value = "0";
        discValInput.className = "form-control form-control-sm js-rep-disc-val";
        discValInput.dir = "ltr";
        tdDiscVal.appendChild(discValInput);

        const tdNet = document.createElement("td");
        tdNet.className = "text-end fw-semibold js-rep-net";
        tdNet.dir = "ltr";
        tdNet.textContent = Number(variant.sellingPrice).toFixed(2);

        const tdAct = document.createElement("td");
        tdAct.className = "text-end";
        const removeBtn = document.createElement("button");
        removeBtn.type = "button";
        removeBtn.className = "btn btn-sm btn-outline-danger js-remove-rep-line";
        removeBtn.textContent = "\u00d7";
        tdAct.appendChild(removeBtn);

        tr.append(tdItem, tdPrice, tdQty, tdDiscType, tdDiscVal, tdNet, tdAct);
        replacementLinesBody.appendChild(tr);
        reindexReplacementLines();
        recalculatePreview();
    }

    async function lookupReplacementVariant() {
        if (!replacementLookupInput) return;
        const query = replacementLookupInput.value.trim();
        if (!query) return;

        clearLookupError();
        try {
            const resp = await fetch(`${lookupUrl}?query=${encodeURIComponent(query)}`, {
                headers: { "Accept": "application/json" }
            });
            if (!resp.ok) {
                let errMsg = msgVariantNotFound;
                try {
                    const data = await resp.json();
                    if (data && data.message) errMsg = data.message;
                } catch (_) { }
                showLookupError(errMsg);
                return;
            }
            const variant = await resp.json();
            addReplacementLine(variant);
            replacementLookupInput.value = "";
            replacementLookupInput.focus();
        } catch (_) {
            showLookupError(msgLookupError);
        }
    }

    function toggleRepPaymentRef(row) {
        const method = row.querySelector(".js-rep-pay-method").value;
        const refAllowed = method === "BankTransfer" || method === "VodafoneCash";
        const refInput = row.querySelector(".js-rep-pay-ref");
        const refNa = row.querySelector(".js-rep-pay-ref-na");
        if (refAllowed) {
            refInput.classList.remove("d-none");
            refNa.classList.add("d-none");
        } else {
            refInput.value = "";
            refInput.classList.add("d-none");
            refNa.classList.remove("d-none");
        }
    }

    function reindexReplacementPayments() {
        if (!replacementPaymentsBody) return;
        replacementPaymentsBody.querySelectorAll(".js-rep-pay-row").forEach(function (row, idx) {
            row.querySelector(".js-rep-pay-method").name = `ReplacementPayments[${idx}].PaymentMethod`;
            row.querySelector(".js-rep-pay-amount").name = `ReplacementPayments[${idx}].Amount`;
            row.querySelector(".js-rep-pay-ref").name = `ReplacementPayments[${idx}].ReferenceNumber`;
        });
    }

    function addReplacementPaymentRow() {
        if (!replacementPaymentsBody) return;
        const tr = document.createElement("tr");
        tr.className = "js-rep-pay-row";

        const tdMethod = document.createElement("td");
        const sel = document.createElement("select");
        sel.className = "form-select form-select-sm js-rep-pay-method";
        sel.append(
            createOption("Cash", labelCash, true),
            createOption("BankTransfer", labelBank, false),
            createOption("VodafoneCash", labelVodafone, false)
        );
        if (isRegistered) {
            sel.append(createOption("CustomerCredit", labelCredit, false));
        }
        tdMethod.appendChild(sel);

        const tdAmount = document.createElement("td");
        const amt = document.createElement("input");
        amt.type = "number";
        amt.step = "0.01";
        amt.min = "0.01";
        amt.className = "form-control form-control-sm js-rep-pay-amount";
        amt.dir = "ltr";
        tdAmount.appendChild(amt);

        const tdRef = document.createElement("td");
        const ref = document.createElement("input");
        ref.type = "text";
        ref.maxLength = 100;
        ref.className = "form-control form-control-sm js-rep-pay-ref d-none";
        ref.dir = "ltr";
        const refNa = document.createElement("span");
        refNa.className = "small text-muted js-rep-pay-ref-na";
        refNa.textContent = "\u2014";
        tdRef.append(ref, refNa);

        const tdAct = document.createElement("td");
        tdAct.className = "text-end";
        const rm = document.createElement("button");
        rm.type = "button";
        rm.className = "btn btn-sm btn-outline-danger js-remove-rep-pay";
        rm.textContent = "\u00d7";
        tdAct.appendChild(rm);

        tr.append(tdMethod, tdAmount, tdRef, tdAct);
        replacementPaymentsBody.appendChild(tr);
        reindexReplacementPayments();
        toggleRepPaymentRef(tr);
    }

    if (returnTypeSelect) {
        returnTypeSelect.addEventListener("change", toggleExchangeSection);
    }

    if (replacementLookupBtn) {
        replacementLookupBtn.addEventListener("click", lookupReplacementVariant);
    }

    if (replacementLookupInput) {
        replacementLookupInput.addEventListener("keydown", function (e) {
            if (e.key === "Enter") {
                e.preventDefault();
                lookupReplacementVariant();
            }
        });
    }

    if (replacementLinesBody) {
        replacementLinesBody.addEventListener("input", recalculatePreview);
        replacementLinesBody.addEventListener("change", recalculatePreview);
        replacementLinesBody.addEventListener("click", function (e) {
            if (!e.target.classList.contains("js-remove-rep-line")) return;
            e.target.closest(".js-rep-line").remove();
            reindexReplacementLines();
            recalculatePreview();
        });
    }

    if (replacementDiscountType) replacementDiscountType.addEventListener("change", recalculatePreview);
    if (replacementDiscountValue) replacementDiscountValue.addEventListener("input", recalculatePreview);

    if (addReplacementPaymentBtn) {
        addReplacementPaymentBtn.addEventListener("click", addReplacementPaymentRow);
    }

    if (replacementPaymentsBody) {
        replacementPaymentsBody.addEventListener("change", function (e) {
            const row = e.target.closest(".js-rep-pay-row");
            if (row && e.target.classList.contains("js-rep-pay-method")) {
                toggleRepPaymentRef(row);
            }
        });
        replacementPaymentsBody.addEventListener("click", function (e) {
            if (!e.target.classList.contains("js-remove-rep-pay")) return;
            e.target.closest(".js-rep-pay-row").remove();
            reindexReplacementPayments();
        });
        replacementPaymentsBody.querySelectorAll(".js-rep-pay-row").forEach(toggleRepPaymentRef);
    }

    form.addEventListener("input", function (e) {
        if (e.target.classList.contains("js-return-qty")) {
            recalculatePreview();
        }
    });

    let isSubmitting = false;
    form.addEventListener("submit", function (e) {
        if (isSubmitting) {
            e.preventDefault();
            return;
        }
        if (e.defaultPrevented) {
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

    toggleExchangeSection();
    recalculatePreview();
})();
