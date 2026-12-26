(() => {
    "use strict";

    const form = document.getElementById("draftInvoiceForm");
    if (!form) return;

    const lookupUrl = form.dataset.lookupUrl;
    const searchUrl = form.dataset.searchUrl;
    const usesLiveSearch = form.dataset.usesLiveSearch === "true";
    const msgDuplicate = form.dataset.msgDuplicate || "This item has already been added to the invoice.";
    const msgNotFound = form.dataset.msgNotfound || "Variant not found.";
    const msgNoMatches = form.dataset.msgNomatches || "No matching active products found.";
    const lblNone = form.dataset.lblNone || "No Discount";
    const lblFixed = form.dataset.lblFixed || "Fixed Amount (EGP)";
    const lblPct = form.dataset.lblPct || "Percentage (%)";
    const lblEgp = form.dataset.lblEgp || "EGP";

    const body = document.getElementById("draftLinesBody");
    const err = document.getElementById("invErrorAlert");
    const searchInput = document.getElementById("draftSearchInput");
    const addBtn = document.getElementById("draftAddBtn");
    const pickerSelect = document.getElementById("draftVariantSelect");
    const pickerResults = document.getElementById("draftPickerResults");
    const invDiscountTypeEl = document.getElementById("DiscountType");
    const invDiscountValueEl = document.getElementById("DiscountValue");
    const invDiscountUnitEl = document.getElementById("invDiscountUnit");
    const customerSelect = document.getElementById("CustomerId");
    const payBody = document.getElementById("draftPaymentLinesBody");
    const addPayBtn = document.getElementById("draftAddPaymentBtn");
    const lblCash = form.dataset.lblCash || "Cash";
    const lblBank = form.dataset.lblBank || "Bank Transfer";
    const lblVf = form.dataset.lblVf || "Vodafone Cash";
    const lblCredit = form.dataset.lblCredit || "Customer Credit";
    const lblRef = form.dataset.lblRef || "Reference Number (optional)";

    const seen = new Set([...body.querySelectorAll("tr[data-variant-id]")].map(r => r.dataset.variantId));
    let searchTimer = null;

    function round2(n) {
        return Math.round((Number(n) || 0) * 100) / 100;
    }

    function showError(msg) {
        err.textContent = msg;
        err.classList.remove("d-none");
    }

    function clearError() {
        err.textContent = "";
        err.classList.add("d-none");
    }

    function reindex() {
        body.querySelectorAll("tr[data-variant-id]").forEach((tr, i) => {
            tr.querySelectorAll("[data-field]").forEach(el => {
                el.name = `Lines[${i}].${el.dataset.field}`;
            });
        });
    }

    function syncDiscountControl(typeSelect, valueInput, unitBadge) {
        if (!typeSelect || !valueInput) return;
        const val = String(typeSelect.value);
        const isNone = val === "0" || val === "None";
        const isPct = val === "2" || val === "Percentage";

        if (isNone) {
            valueInput.value = "0";
            valueInput.disabled = true;
        } else {
            valueInput.disabled = false;
        }

        if (unitBadge) {
            unitBadge.textContent = isNone ? "—" : (isPct ? "%" : lblEgp);
        }
    }

    function recalc() {
        let subtotal = 0;
        let lineDiscounts = 0;

        body.querySelectorAll("tr[data-variant-id]").forEach(tr => {
            const priceEl = tr.querySelector('[data-field="UnitPrice"]');
            const price = parseFloat(priceEl ? priceEl.value : tr.dataset.price) || 0;
            const qty = parseFloat(tr.querySelector('[data-field="Quantity"]')?.value) || 0;
            const dTypeEl = tr.querySelector('[data-field="LineDiscountType"]');
            const dValEl = tr.querySelector('[data-field="LineDiscountValue"]');
            const dUnitEl = tr.querySelector(".draft-line-disc-unit");
            syncDiscountControl(dTypeEl, dValEl, dUnitEl);

            const dType = dTypeEl ? String(dTypeEl.value) : "0";
            const dVal = parseFloat(dValEl?.value) || 0;
            const gross = round2(price * qty);
            let lDisc = 0;
            if (dType === "1" || dType === "FixedAmount") {
                lDisc = Math.min(gross, Math.max(0, dVal));
            } else if (dType === "2" || dType === "Percentage") {
                lDisc = round2(gross * Math.min(100, Math.max(0, dVal)) / 100);
            }
            const net = Math.max(0, round2(gross - lDisc));
            subtotal += gross;
            lineDiscounts += lDisc;

            const netCell = tr.querySelector(".draft-line-net");
            if (netCell) netCell.textContent = net.toFixed(2);
        });

        syncDiscountControl(invDiscountTypeEl, invDiscountValueEl, invDiscountUnitEl);

        const netSub = Math.max(0, round2(subtotal - lineDiscounts));
        const invType = invDiscountTypeEl ? String(invDiscountTypeEl.value) : "0";
        const invVal = parseFloat(invDiscountValueEl?.value) || 0;
        let invDisc = 0;
        if (invType === "1" || invType === "FixedAmount") {
            invDisc = Math.min(netSub, Math.max(0, invVal));
        } else if (invType === "2" || invType === "Percentage") {
            invDisc = round2(netSub * Math.min(100, Math.max(0, invVal)) / 100);
        }

        const finalTotal = Math.max(0, round2(netSub - invDisc));
        const set = (id, v) => {
            const el = document.getElementById(id);
            if (el) el.textContent = v.toFixed(2);
        };
        set("draftSubtotal", round2(subtotal));
        set("draftLineDiscounts", round2(lineDiscounts));
        set("draftInvoiceDiscount", round2(invDisc));
        set("draftFinalTotal", finalTotal);
        set("draftPayTotalDisplay", finalTotal);

        if (payBody) {
            let paid = 0;
            payBody.querySelectorAll(".js-dp-amount").forEach(el => {
                paid += parseFloat(el.value) || 0;
            });
            paid = round2(paid);
            const remaining = round2(finalTotal - paid);
            set("draftPayPaidDisplay", paid);
            const remEl = document.getElementById("draftPayRemainingDisplay");
            if (remEl) {
                remEl.textContent = remaining.toFixed(2);
                const isWalkIn = customerSelect && !customerSelect.value;
                const invalid = remaining < -0.001 || (isWalkIn && paid > 0 && Math.abs(remaining) > 0.001);
                remEl.classList.toggle("text-danger", invalid);
                remEl.classList.toggle("text-primary", !invalid);
            }
        }
    }

    function toggleDraftPayRef(row) {
        const methodSel = row.querySelector(".js-dp-method");
        const refInput = row.querySelector(".js-dp-ref");
        const refNa = row.querySelector(".js-dp-ref-na");
        if (!methodSel || !refInput || !refNa) return;
        const val = String(methodSel.value);
        const showRef = val === "BankTransfer" || val === "VodafoneCash" || val === "2" || val === "3";
        refInput.classList.toggle("d-none", !showRef);
        refNa.classList.toggle("d-none", showRef);
        if (!showRef) refInput.value = "";
    }

    function reindexDraftPayments() {
        if (!payBody) return;
        payBody.querySelectorAll(".js-draft-pay-row").forEach((row, idx) => {
            row.querySelector(".js-dp-method").name = `InitialPayments[${idx}].PaymentMethod`;
            row.querySelector(".js-dp-amount").name = `InitialPayments[${idx}].Amount`;
            row.querySelector(".js-dp-ref").name = `InitialPayments[${idx}].ReferenceNumber`;
        });
    }

    function syncCustomerCreditOption() {
        if (!payBody) return;
        const isWalkIn = customerSelect && !customerSelect.value;
        payBody.querySelectorAll(".js-dp-method").forEach(sel => {
            const opt = Array.from(sel.options).find(o => o.value === "CustomerCredit" || o.value === "4");
            if (opt) {
                opt.disabled = isWalkIn;
                if (isWalkIn && (sel.value === "CustomerCredit" || sel.value === "4")) {
                    sel.value = "Cash";
                    toggleDraftPayRef(sel.closest(".js-draft-pay-row"));
                }
                if (sel.tomselect) {
                    sel.tomselect.sync();
                }
            }
        });
    }

    function bindRow(tr) {
        tr.querySelectorAll("input, select").forEach(el => {
            el.addEventListener("input", recalc);
            el.addEventListener("change", recalc);
        });
        const rm = tr.querySelector(".draft-remove");
        if (rm) {
            rm.addEventListener("click", () => {
                seen.delete(tr.dataset.variantId);
                tr.remove();
                reindex();
                recalc();
            });
        }
    }

    function addVariantLine(v) {
        const variantId = v.productVariantId;
        if (seen.has(variantId)) {
            showError(msgDuplicate);
            return;
        }
        clearError();
        seen.add(variantId);

        const tr = document.createElement("tr");
        tr.dataset.variantId = variantId;
        tr.dataset.price = String(v.sellingPrice);

        const tdSku = document.createElement("td");
        const hiddenId = document.createElement("input");
        hiddenId.type = "hidden";
        hiddenId.dataset.field = "ProductVariantId";
        hiddenId.value = variantId;
        const hiddenSku = document.createElement("input");
        hiddenSku.type = "hidden";
        hiddenSku.dataset.field = "Sku";
        hiddenSku.value = v.sku || "";
        const hiddenName = document.createElement("input");
        hiddenName.type = "hidden";
        hiddenName.dataset.field = "ProductName";
        hiddenName.value = v.productName || "";
        const skuDiv = document.createElement("div");
        skuDiv.className = "fw-semibold";
        skuDiv.dir = "ltr";
        skuDiv.textContent = v.sku;
        const nameDiv = document.createElement("div");
        nameDiv.className = "small text-muted";
        nameDiv.textContent = v.productName;
        tdSku.append(hiddenId, hiddenSku, hiddenName, skuDiv, nameDiv);

        const units = Array.isArray(v.availableUnits) && v.availableUnits.length > 0
            ? v.availableUnits
            : ((window.__variantUnitsMap && window.__variantUnitsMap[variantId]) || []);
        if (units.length > 0) {
            const unitSel = document.createElement("select");
            unitSel.dataset.field = "UnitOfMeasureId";
            unitSel.dataset.noSearch = "true";
            unitSel.className = "form-select form-select-sm mt-1 js-inv-unit-select";
            const selectedUnitId = v.matchedUnitOfMeasureId
                || (units.find(u => u.isDefaultSalesUnit) || units.find(u => u.isBaseUnit) || units[0]).unitOfMeasureId;
            units.forEach(u => {
                const opt = document.createElement("option");
                opt.value = u.unitOfMeasureId;
                opt.dataset.price = Number(u.sellingPrice).toFixed(2);
                const factor = Number(u.conversionFactor);
                opt.textContent = u.unitName + (factor !== 1 ? ` (×${factor})` : "");
                if (u.unitOfMeasureId === selectedUnitId) opt.selected = true;
                unitSel.appendChild(opt);
            });
            unitSel.addEventListener("change", () => {
                const opt = unitSel.options[unitSel.selectedIndex];
                if (opt && opt.dataset.price !== undefined) {
                    priceInput.value = Number(opt.dataset.price).toFixed(2);
                    tr.dataset.price = opt.dataset.price;
                    recalc();
                }
            });
            tdSku.appendChild(unitSel);
        }

        const tdStock = document.createElement("td");
        tdStock.className = "text-end text-nowrap";
        tdStock.dir = "ltr";
        tdStock.textContent = Number(v.quantityOnHand || 0).toFixed(3);

        const tdPrice = document.createElement("td");
        const priceInput = document.createElement("input");
        priceInput.type = "number";
        priceInput.step = "0.01";
        priceInput.min = "0";
        priceInput.value = Number(v.sellingPrice).toFixed(2);
        priceInput.dataset.field = "UnitPrice";
        priceInput.className = "form-control form-control-sm text-end";
        priceInput.dir = "ltr";
        tdPrice.appendChild(priceInput);

        const tdQty = document.createElement("td");
        const qtyInput = document.createElement("input");
        qtyInput.type = "number";
        qtyInput.step = "0.001";
        qtyInput.min = "0.001";
        qtyInput.value = "1";
        qtyInput.dataset.field = "Quantity";
        qtyInput.className = "form-control form-control-sm text-end";
        qtyInput.dir = "ltr";
        tdQty.appendChild(qtyInput);

        const tdDiscType = document.createElement("td");
        const discSel = document.createElement("select");
        discSel.dataset.field = "LineDiscountType";
        discSel.className = "form-select form-select-sm";
        [["0", lblNone], ["1", lblFixed], ["2", lblPct]].forEach(([val, text]) => {
            const o = document.createElement("option");
            o.value = val;
            o.textContent = text;
            discSel.appendChild(o);
        });
        tdDiscType.appendChild(discSel);

        const tdDiscVal = document.createElement("td");
        const group = document.createElement("div");
        group.className = "input-group input-group-sm";
        const discInput = document.createElement("input");
        discInput.type = "number";
        discInput.step = "0.01";
        discInput.min = "0";
        discInput.value = "0";
        discInput.disabled = true;
        discInput.dataset.field = "LineDiscountValue";
        discInput.className = "form-control text-end";
        discInput.dir = "ltr";
        const unitSpan = document.createElement("span");
        unitSpan.className = "input-group-text draft-line-disc-unit";
        unitSpan.textContent = "—";
        group.append(discInput, unitSpan);
        tdDiscVal.appendChild(group);

        const tdNet = document.createElement("td");
        tdNet.className = "text-end text-nowrap fw-semibold draft-line-net";
        tdNet.dir = "ltr";
        tdNet.textContent = Number(v.sellingPrice).toFixed(2);

        const tdAct = document.createElement("td");
        tdAct.className = "text-center";
        const rmBtn = document.createElement("button");
        rmBtn.type = "button";
        rmBtn.className = "btn btn-sm btn-outline-danger draft-remove";
        rmBtn.textContent = "\u00D7";
        tdAct.appendChild(rmBtn);

        tr.append(tdSku, tdStock, tdPrice, tdQty, tdDiscType, tdDiscVal, tdNet, tdAct);
        body.appendChild(tr);
        bindRow(tr);
        reindex();
        recalc();
    }

    async function lookupAndAdd(query) {
        const q = (query || "").trim();
        if (!q) return;
        try {
            const resp = await fetch(`${lookupUrl}?query=${encodeURIComponent(q)}`);
            if (!resp.ok) {
                showError(msgNotFound);
                return;
            }
            const v = await resp.json();
            addVariantLine(v);
            if (searchInput) {
                searchInput.value = "";
                searchInput.focus();
            }
            if (pickerResults) pickerResults.classList.add("d-none");
        } catch {
            showError(msgNotFound);
        }
    }

    function filterPreloadedSelect() {
        if (!pickerSelect || !searchInput) return;
        const term = searchInput.value.trim().toLowerCase();
        Array.from(pickerSelect.options).forEach((opt, idx) => {
            if (idx === 0) return;
            const hay = (opt.dataset.search || opt.textContent || "").toLowerCase();
            opt.hidden = term.length > 0 && !hay.includes(term);
        });
    }

    async function runLiveSearch() {
        if (!pickerResults || !searchInput || !searchUrl) return;
        const term = searchInput.value.trim();
        if (term.length < 2) {
            pickerResults.classList.add("d-none");
            pickerResults.replaceChildren();
            return;
        }
        try {
            const resp = await fetch(`${searchUrl}?query=${encodeURIComponent(term)}`);
            if (!resp.ok) return;
            const items = await resp.json();
            pickerResults.replaceChildren();
            if (!items || items.length === 0) {
                const empty = document.createElement("div");
                empty.className = "list-group-item small text-muted";
                empty.textContent = msgNoMatches;
                pickerResults.appendChild(empty);
            } else {
                items.forEach(item => {
                    const btn = document.createElement("button");
                    btn.type = "button";
                    btn.className = "list-group-item list-group-item-action d-flex justify-content-between align-items-center py-2";
                    const left = document.createElement("div");
                    const title = document.createElement("div");
                    title.className = "fw-semibold small";
                    const meta = [item.size, item.color].filter(Boolean).join(" / ");
                    title.textContent = meta ? `${item.productName} (${meta})` : item.productName;
                    const sub = document.createElement("div");
                    sub.className = "small text-muted";
                    sub.dir = "ltr";
                    sub.textContent = item.sku;
                    left.append(title, sub);
                    const right = document.createElement("div");
                    right.className = "text-end small";
                    right.dir = "ltr";
                    right.textContent = `${Number(item.sellingPrice).toFixed(2)} ${lblEgp} | ${Number(item.quantityOnHand || 0).toFixed(3)}`;
                    btn.append(left, right);
                    btn.addEventListener("click", () => {
                        addVariantLine(item);
                        pickerResults.classList.add("d-none");
                        searchInput.value = "";
                        searchInput.focus();
                    });
                    pickerResults.appendChild(btn);
                });
            }
            pickerResults.classList.remove("d-none");
        } catch {
            pickerResults.classList.add("d-none");
        }
    }

    if (pickerSelect) {
        pickerSelect.addEventListener("change", () => {
            const opt = pickerSelect.selectedOptions[0];
            if (!opt || !opt.value) return;
            addVariantLine({
                productVariantId: opt.value,
                productName: opt.dataset.name,
                sku: opt.dataset.sku,
                sellingPrice: parseFloat(opt.dataset.price || "0") || 0,
                quantityOnHand: parseFloat(opt.dataset.stock || "0") || 0
            });
            pickerSelect.value = "";
        });
    }

    if (addBtn && searchInput) {
        addBtn.addEventListener("click", () => lookupAndAdd(searchInput.value));
    }

    if (searchInput) {
        searchInput.addEventListener("keydown", e => {
            if (e.key === "Enter") {
                e.preventDefault();
                lookupAndAdd(searchInput.value);
            }
        });
        searchInput.addEventListener("input", () => {
            if (usesLiveSearch) {
                clearTimeout(searchTimer);
                searchTimer = setTimeout(runLiveSearch, 250);
            } else {
                filterPreloadedSelect();
            }
        });
    }

    if (invDiscountTypeEl) invDiscountTypeEl.addEventListener("change", recalc);
    if (invDiscountValueEl) invDiscountValueEl.addEventListener("input", recalc);
    if (customerSelect) customerSelect.addEventListener("change", () => { syncCustomerCreditOption(); recalc(); });

    if (addPayBtn && payBody) {
        addPayBtn.addEventListener("click", () => {
            const isWalkIn = customerSelect && !customerSelect.value;
            const tr = document.createElement("tr");
            tr.className = "js-draft-pay-row";

            const tdMethod = document.createElement("td");
            const sel = document.createElement("select");
            sel.className = "form-select form-select-sm js-dp-method";
            [
                ["Cash", lblCash],
                ["BankTransfer", lblBank],
                ["VodafoneCash", lblVf],
                ["CustomerCredit", lblCredit]
            ].forEach(([val, text]) => {
                const o = document.createElement("option");
                o.value = val;
                o.textContent = text;
                if (val === "CustomerCredit" && isWalkIn) o.disabled = true;
                sel.appendChild(o);
            });
            tdMethod.appendChild(sel);

            const tdAmt = document.createElement("td");
            const amt = document.createElement("input");
            amt.type = "number";
            amt.step = "0.01";
            amt.min = "0";
            amt.value = "0.00";
            amt.className = "form-control form-control-sm text-end js-dp-amount";
            amt.dir = "ltr";
            tdAmt.appendChild(amt);

            const tdRef = document.createElement("td");
            const ref = document.createElement("input");
            ref.type = "text";
            ref.maxLength = 100;
            ref.placeholder = lblRef;
            ref.className = "form-control form-control-sm js-dp-ref d-none";
            ref.dir = "ltr";
            const na = document.createElement("span");
            na.className = "small text-muted js-dp-ref-na";
            na.textContent = "\u2014";
            tdRef.append(ref, na);

            const tdAct = document.createElement("td");
            tdAct.className = "text-center";
            const rm = document.createElement("button");
            rm.type = "button";
            rm.className = "btn btn-sm btn-outline-danger js-dp-remove";
            rm.textContent = "\u00D7";
            tdAct.appendChild(rm);

            tr.append(tdMethod, tdAmt, tdRef, tdAct);
            payBody.appendChild(tr);
            reindexDraftPayments();
            toggleDraftPayRef(tr);
            recalc();
        });
    }

    if (payBody) {
        payBody.addEventListener("change", e => {
            const row = e.target.closest(".js-draft-pay-row");
            if (row && e.target.classList.contains("js-dp-method")) toggleDraftPayRef(row);
            recalc();
        });
        payBody.addEventListener("input", recalc);
        payBody.addEventListener("click", e => {
            if (!e.target.classList.contains("js-dp-remove")) return;
            if (payBody.querySelectorAll(".js-draft-pay-row").length <= 1) {
                const row = e.target.closest(".js-draft-pay-row");
                row.querySelector(".js-dp-amount").value = "0.00";
                row.querySelector(".js-dp-method").value = "Cash";
                toggleDraftPayRef(row);
                recalc();
                return;
            }
            e.target.closest(".js-draft-pay-row").remove();
            reindexDraftPayments();
            recalc();
        });
        payBody.querySelectorAll(".js-draft-pay-row").forEach(toggleDraftPayRef);
        syncCustomerCreditOption();
    }

    let isSubmitting = false;
    form.addEventListener("submit", e => {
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
        form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(btn => {
            btn.disabled = true;
        });
    });
    window.addEventListener("pageshow", e => {
        if (e.persisted) {
            isSubmitting = false;
            form.removeAttribute("aria-busy");
            form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(btn => {
                btn.disabled = false;
            });
        }
    });

    body.querySelectorAll("tr[data-variant-id]").forEach(bindRow);
    recalc();
})();
