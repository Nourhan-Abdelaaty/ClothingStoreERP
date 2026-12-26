(() => {
    const form = document.getElementById('posForm');
    if (!form) return;

    const lookupUrl = form.dataset.lookupUrl;
    const searchUrl = form.dataset.searchUrl;
    const msgDuplicate = form.dataset.msgDuplicate || 'This item has already been added to the invoice.';
    const msgNotFound = form.dataset.msgNotfound || 'Variant not found.';
    const msgInactive = form.dataset.msgInactive || 'Variant is inactive.';
    const msgNoItems = form.dataset.msgNoitems || 'No items added yet.';
    const msgNoMatches = form.dataset.msgNomatches || 'No matching active products found.';
    const lblEgp = form.dataset.lblEgp || 'EGP';
    const lblOnHand = form.dataset.lblOnhand || 'On hand';

    const errorAlert = document.getElementById('posErrorAlert');
    const searchInput = document.getElementById('posSearchInput');
    const addProductBtn = document.getElementById('posAddProductBtn');
    const variantSelect = document.getElementById('posVariantSelect');
    const pickerSearchInput = document.getElementById('posPickerSearchInput');
    const pickerResults = document.getElementById('posPickerResults');
    const linesBody = document.getElementById('posLinesBody');
    const customerSelect = document.getElementById('posCustomerSelect');
    const walkInHint = document.getElementById('posWalkInHint');
    const creditCard = document.getElementById('posCustomerCreditCard');
    const saleTypeSelect = document.getElementById('posSaleTypeSelect');
    const discountTypeEl = document.getElementById('posDiscountType');
    const discountValueEl = document.getElementById('posDiscountValue');
    const discountUnitEl = document.getElementById('posDiscountUnit');
    const paymentsContainer = document.getElementById('posPaymentsContainer');
    const addPaymentBtn = document.getElementById('posAddPaymentBtn');
    let pickerSearchTimer = null;

    function syncDiscountControl(typeEl, valueEl, unitEl) {
        if (!typeEl || !valueEl) return;
        const val = String(typeEl.value);
        const isNone = val === '0' || val === 'None';
        const isPct = val === '2' || val === 'Percentage';
        if (isNone) {
            valueEl.value = '0';
            valueEl.disabled = true;
        } else {
            valueEl.disabled = false;
        }
        if (unitEl) {
            unitEl.textContent = isNone ? '\u2014' : (isPct ? '%' : lblEgp);
        }
    }

    const addedVariantIds = new Set(
        [...linesBody.querySelectorAll('tr[data-variant-id]')].map(tr => tr.dataset.variantId));
    let paymentIndex = 0;

    function showError(message) {
        errorAlert.textContent = message;
        errorAlert.classList.remove('d-none');
    }

    function clearError() {
        errorAlert.textContent = '';
        errorAlert.classList.add('d-none');
    }

    function round2(n) {
        return Math.round((Number(n) || 0) * 100) / 100;
    }

    function reindexLines() {
        const rows = linesBody.querySelectorAll('tr[data-variant-id]');
        rows.forEach((tr, idx) => {
            tr.querySelectorAll('[data-field]').forEach(el => {
                el.name = `Lines[${idx}].${el.dataset.field}`;
            });
        });
    }

    function reindexPayments() {
        const rows = paymentsContainer.querySelectorAll('.pos-payment-row');
        rows.forEach((row, idx) => {
            row.querySelectorAll('[data-pfield]').forEach(el => {
                el.name = `Payments[${idx}].${el.dataset.pfield}`;
            });
        });
        paymentIndex = rows.length;
    }

    function recalc() {
        let subtotal = 0;
        let lineDiscounts = 0;

        linesBody.querySelectorAll('tr[data-variant-id]').forEach(tr => {
            const priceEl = tr.querySelector('[data-field="UnitPrice"]');
            const price = parseFloat(priceEl ? priceEl.value : tr.dataset.price) || 0;
            const qty = parseFloat(tr.querySelector('[data-field="Quantity"]').value) || 0;
            const dTypeEl = tr.querySelector('[data-field="LineDiscountType"]');
            const dValEl = tr.querySelector('[data-field="LineDiscountValue"]');
            const dUnitEl = tr.querySelector('.pos-line-disc-unit');
            syncDiscountControl(dTypeEl, dValEl, dUnitEl);
            const dType = parseInt(dTypeEl.value, 10) || 0;
            const dVal = parseFloat(dValEl.value) || 0;
            const gross = round2(price * qty);
            let lDisc = 0;
            if (dType === 1) lDisc = Math.min(gross, Math.max(0, dVal));
            else if (dType === 2) lDisc = round2(gross * Math.min(100, Math.max(0, dVal)) / 100);
            const net = Math.max(0, round2(gross - lDisc));
            subtotal += gross;
            lineDiscounts += lDisc;
            tr.querySelector('.pos-line-net').textContent = net.toFixed(2);
        });

        syncDiscountControl(discountTypeEl, discountValueEl, discountUnitEl);
        const netSub = Math.max(0, round2(subtotal - lineDiscounts));
        const invDType = parseInt(discountTypeEl.value, 10) || 0;
        const invDVal = parseFloat(discountValueEl.value) || 0;
        let invDisc = 0;
        if (invDType === 1) invDisc = Math.min(netSub, Math.max(0, invDVal));
        else if (invDType === 2) invDisc = round2(netSub * Math.min(100, Math.max(0, invDVal)) / 100);

        const totalDisc = round2(lineDiscounts + invDisc);
        const finalTotal = Math.max(0, round2(subtotal - totalDisc));

        let paid = 0;
        paymentsContainer.querySelectorAll('[data-pfield="Amount"]').forEach(el => {
            paid += parseFloat(el.value) || 0;
        });
        paid = round2(paid);

        document.getElementById('posSubtotal').textContent = subtotal.toFixed(2);
        document.getElementById('posDiscounts').textContent = totalDisc.toFixed(2);
        document.getElementById('posFinalTotal').textContent = finalTotal.toFixed(2);
        document.getElementById('posPaidTotal').textContent = paid.toFixed(2);
        document.getElementById('posRemaining').textContent = Math.max(0, round2(finalTotal - paid)).toFixed(2);
    }

    function updateCustomerGuidance() {
        const opt = customerSelect.selectedOptions[0];
        const isWalkIn = !customerSelect.value;

        walkInHint.classList.toggle('d-none', !isWalkIn);
        creditCard.classList.toggle('d-none', isWalkIn);

        const creditSaleOpt = saleTypeSelect.querySelector('option[value="2"]');
        if (creditSaleOpt) {
            creditSaleOpt.disabled = isWalkIn;
            if (isWalkIn && saleTypeSelect.value === '2') saleTypeSelect.value = '1';
        }

        if (!isWalkIn && opt) {
            document.getElementById('posCustLimit').textContent = opt.dataset.limit || '0.00';
            document.getElementById('posCustOutstanding').textContent = opt.dataset.outstanding || '0.00';
            document.getElementById('posCustAvailable').textContent = opt.dataset.available || '0.00';
            document.getElementById('posCustCreditBal').textContent = opt.dataset.creditbalance || '0.00';
        }

        paymentsContainer.querySelectorAll('[data-pfield="PaymentMethod"]').forEach(sel => {
            const creditPayOpt = sel.querySelector('option[value="4"]');
            if (creditPayOpt) {
                creditPayOpt.disabled = isWalkIn;
                if (isWalkIn && sel.value === '4') sel.value = '1';
            }
        });
    }

    function bindLineRow(tr, variantId) {
        tr.querySelectorAll('input, select').forEach(el => {
            el.addEventListener('input', recalc);
            el.addEventListener('change', recalc);
        });
        tr.querySelector('.pos-remove-line').addEventListener('click', () => {
            addedVariantIds.delete(variantId);
            tr.remove();
            if (linesBody.children.length === 0) {
                const emptyTr = document.createElement('tr');
                emptyTr.id = 'posEmptyRow';
                const emptyTd = document.createElement('td');
                emptyTd.colSpan = 6;
                emptyTd.className = 'text-center text-muted py-5';
                emptyTd.textContent = msgNoItems;
                emptyTr.appendChild(emptyTd);
                linesBody.appendChild(emptyTr);
            }
            reindexLines();
            recalc();
        });
    }

    function addLine(variant) {
        if (!variant.isActive) {
            showError(msgInactive);
            return;
        }

        // UD-08: Reject duplicate SKU/variant; never auto-merge.
        if (addedVariantIds.has(variant.productVariantId)) {
            showError(msgDuplicate);
            return;
        }

        clearError();
        const emptyRow = document.getElementById('posEmptyRow');
        if (emptyRow) emptyRow.remove();

        addedVariantIds.add(variant.productVariantId);
        const tr = document.createElement('tr');
        tr.dataset.variantId = variant.productVariantId;
        tr.dataset.price = variant.sellingPrice;

        // MAJOR-01: Build DOM nodes with textContent so catalog-controlled strings are never parsed as HTML.
        const tdSku = document.createElement('td');
        tdSku.className = 'pos-col-item';
        const addHidden = (field, val) => {
            const h = document.createElement('input');
            h.type = 'hidden';
            h.dataset.field = field;
            h.value = val ?? '';
            tdSku.appendChild(h);
        };
        addHidden('ProductVariantId', variant.productVariantId);
        addHidden('Sku', variant.sku);
        addHidden('ProductName', variant.productName);
        addHidden('QuantityOnHand', Number(variant.quantityOnHand).toFixed(3));

        const nameDiv = document.createElement('div');
        nameDiv.className = 'fw-semibold pos-item-name';
        nameDiv.textContent = variant.productName;
        const metaDiv = document.createElement('div');
        metaDiv.className = 'pos-item-meta d-flex flex-wrap align-items-center gap-2 mt-1';
        const skuSpan = document.createElement('span');
        skuSpan.className = 'pos-sku-chip';
        skuSpan.dir = 'ltr';
        skuSpan.textContent = variant.sku;
        const stockSpan = document.createElement('span');
        stockSpan.className = 'small text-muted text-nowrap';
        stockSpan.textContent = `${lblOnHand}: `;
        const stockVal = document.createElement('span');
        stockVal.dir = 'ltr';
        stockVal.textContent = Number(variant.quantityOnHand).toFixed(3);
        stockSpan.appendChild(stockVal);
        metaDiv.appendChild(skuSpan);
        metaDiv.appendChild(stockSpan);
        tdSku.appendChild(nameDiv);
        tdSku.appendChild(metaDiv);

        const units = Array.isArray(variant.availableUnits) && variant.availableUnits.length > 0
            ? variant.availableUnits
            : ((window.__variantUnitsMap && window.__variantUnitsMap[variant.productVariantId]) || []);
        if (units.length > 0) {
            const unitSel = document.createElement('select');
            unitSel.dataset.field = 'UnitOfMeasureId';
            unitSel.dataset.noSearch = 'true';
            unitSel.className = 'form-select form-select-sm mt-1 js-pos-unit-select';
            const selectedUnitId = variant.matchedUnitOfMeasureId
                || (units.find(u => u.isDefaultSalesUnit) || units.find(u => u.isBaseUnit) || units[0]).unitOfMeasureId;
            units.forEach(u => {
                const opt = document.createElement('option');
                opt.value = u.unitOfMeasureId;
                opt.dataset.price = Number(u.sellingPrice).toFixed(2);
                const factor = Number(u.conversionFactor);
                opt.textContent = u.unitName + (factor !== 1 ? ` (×${factor})` : '');
                if (u.unitOfMeasureId === selectedUnitId) opt.selected = true;
                unitSel.appendChild(opt);
            });
            unitSel.addEventListener('change', () => {
                const opt = unitSel.options[unitSel.selectedIndex];
                if (opt && opt.dataset.price !== undefined) {
                    priceInput.value = Number(opt.dataset.price).toFixed(2);
                    tr.dataset.price = opt.dataset.price;
                    recalc();
                }
            });
            tdSku.appendChild(unitSel);
        }
        tr.appendChild(tdSku);

        const tdPrice = document.createElement('td');
        tdPrice.className = 'pos-col-price';
        const priceInput = document.createElement('input');
        priceInput.type = 'number';
        priceInput.step = '0.01';
        priceInput.min = '0';
        priceInput.value = Number(variant.sellingPrice).toFixed(2);
        priceInput.dataset.field = 'UnitPrice';
        priceInput.className = 'form-control form-control-sm text-end pos-price-input';
        priceInput.dir = 'ltr';
        tdPrice.appendChild(priceInput);
        tr.appendChild(tdPrice);

        const tdQty = document.createElement('td');
        tdQty.className = 'pos-col-qty';
        const qtyInput = document.createElement('input');
        qtyInput.type = 'number';
        qtyInput.step = '0.001';
        qtyInput.min = '0.001';
        qtyInput.value = '1';
        qtyInput.dataset.field = 'Quantity';
        qtyInput.className = 'form-control form-control-sm text-center pos-qty-input';
        qtyInput.dir = 'ltr';
        tdQty.appendChild(qtyInput);
        tr.appendChild(tdQty);

        const tdDisc = document.createElement('td');
        tdDisc.className = 'pos-col-discount';
        const discStack = document.createElement('div');
        discStack.className = 'd-flex flex-column gap-1 pos-discount-stack';
        const discSelect = document.createElement('select');
        discSelect.dataset.field = 'LineDiscountType';
        discSelect.dataset.noSearch = 'true';
        discSelect.className = 'form-select form-select-sm';
        [['0', form.dataset.lblNone], ['1', form.dataset.lblFixed], ['2', form.dataset.lblPct]].forEach(([val, lbl]) => {
            const opt = document.createElement('option');
            opt.value = val;
            opt.textContent = lbl;
            discSelect.appendChild(opt);
        });
        const discGroup = document.createElement('div');
        discGroup.className = 'input-group input-group-sm';
        const discValInput = document.createElement('input');
        discValInput.type = 'number';
        discValInput.step = '0.01';
        discValInput.min = '0';
        discValInput.value = '0';
        discValInput.disabled = true;
        discValInput.dataset.field = 'LineDiscountValue';
        discValInput.className = 'form-control text-end';
        discValInput.dir = 'ltr';
        const discUnit = document.createElement('span');
        discUnit.className = 'input-group-text pos-line-disc-unit';
        discUnit.textContent = '\u2014';
        discGroup.appendChild(discValInput);
        discGroup.appendChild(discUnit);
        discStack.appendChild(discSelect);
        discStack.appendChild(discGroup);
        tdDisc.appendChild(discStack);
        tr.appendChild(tdDisc);

        const tdNet = document.createElement('td');
        tdNet.className = 'text-end pos-line-net fw-semibold text-nowrap pos-col-total';
        tdNet.dir = 'ltr';
        tdNet.textContent = '0.00';
        tr.appendChild(tdNet);

        const tdAct = document.createElement('td');
        tdAct.className = 'text-center pos-col-actions';
        const removeBtn = document.createElement('button');
        removeBtn.type = 'button';
        removeBtn.className = 'btn btn-sm btn-outline-danger pos-remove-line pos-remove-btn';
        removeBtn.setAttribute('aria-label', 'Remove');
        removeBtn.textContent = '\u00D7';
        tdAct.appendChild(removeBtn);
        tr.appendChild(tdAct);

        linesBody.appendChild(tr);
        bindLineRow(tr, variant.productVariantId);
        reindexLines();
        recalc();
    }

    async function lookupAndAdd() {
        const query = searchInput.value.trim();
        if (!query) return;

        try {
            const whSelect = document.getElementById('posWarehouseSelect');
            const whParam = whSelect && whSelect.value ? `&warehouseId=${encodeURIComponent(whSelect.value)}` : '';
            const resp = await fetch(`${lookupUrl}?query=${encodeURIComponent(query)}${whParam}`);
            if (!resp.ok) {
                const err = await resp.json().catch(() => ({}));
                showError(err.message || msgNotFound);
                return;
            }
            const variant = await resp.json();
            addLine(variant);
            searchInput.value = '';
            searchInput.focus();
        } catch {
            showError(msgNotFound);
        }
    }

    function togglePaymentRowReference(row) {
        const methodSel = row.querySelector('[data-pfield="PaymentMethod"]');
        const refWrap = row.querySelector('.pos-ref-wrap');
        const refInput = row.querySelector('[data-pfield="ReferenceNumber"]');
        if (!methodSel || !refWrap || !refInput) return;
        const showRef = methodSel.value === '2' || methodSel.value === '3';
        refWrap.classList.toggle('d-none', !showRef);
        if (!showRef) refInput.value = '';
    }

    function addPaymentRow(defaultMethod = '1', defaultAmount = '') {
        const isWalkIn = !customerSelect.value;
        const row = document.createElement('div');
        row.className = 'pos-payment-row border rounded p-2 mb-2';

        const grid = document.createElement('div');
        grid.className = 'row g-2 align-items-center';

        const colMethod = document.createElement('div');
        colMethod.className = 'col-6';
        const methodSel = document.createElement('select');
        methodSel.dataset.pfield = 'PaymentMethod';
        methodSel.className = 'form-select form-select-sm';
        [
            ['1', form.dataset.lblCash],
            ['2', form.dataset.lblBank],
            ['3', form.dataset.lblVf],
            ['4', form.dataset.lblCredit]
        ].forEach(([val, lbl]) => {
            const opt = document.createElement('option');
            opt.value = val;
            opt.textContent = lbl;
            if (val === defaultMethod) opt.selected = true;
            if (val === '4' && isWalkIn) opt.disabled = true;
            methodSel.appendChild(opt);
        });
        colMethod.appendChild(methodSel);

        const colAmt = document.createElement('div');
        colAmt.className = 'col-4';
        const amtInput = document.createElement('input');
        amtInput.type = 'number';
        amtInput.step = '0.01';
        amtInput.min = '0.01';
        amtInput.value = defaultAmount;
        amtInput.dataset.pfield = 'Amount';
        amtInput.className = 'form-control form-control-sm text-end';
        amtInput.dir = 'ltr';
        amtInput.placeholder = '0.00';
        colAmt.appendChild(amtInput);

        const colAct = document.createElement('div');
        colAct.className = 'col-2 text-center';
        const rmBtn = document.createElement('button');
        rmBtn.type = 'button';
        rmBtn.className = 'btn btn-sm btn-outline-danger pos-remove-pay';
        rmBtn.textContent = '\u00D7';
        colAct.appendChild(rmBtn);

        const colRef = document.createElement('div');
        colRef.className = 'col-12 pos-ref-wrap d-none';
        const refInput = document.createElement('input');
        refInput.type = 'text';
        refInput.maxLength = 100;
        refInput.dataset.pfield = 'ReferenceNumber';
        refInput.className = 'form-control form-control-sm';
        refInput.dir = 'ltr';
        refInput.placeholder = form.dataset.lblRef || '';
        colRef.appendChild(refInput);

        grid.append(colMethod, colAmt, colAct, colRef);
        row.appendChild(grid);
        paymentsContainer.appendChild(row);

        methodSel.addEventListener('change', () => togglePaymentRowReference(row));
        amtInput.addEventListener('input', recalc);
        rmBtn.addEventListener('click', () => {
            row.remove();
            reindexPayments();
            recalc();
        });
        togglePaymentRowReference(row);
        reindexPayments();
        recalc();
    }

    if (variantSelect) {
        const markVariantDropdown = () => {
            if (variantSelect.tomselect && variantSelect.tomselect.dropdown) {
                variantSelect.tomselect.dropdown.classList.add('pos-variant-dropdown');
            }
        };
        markVariantDropdown();
        window.requestAnimationFrame(markVariantDropdown);

        variantSelect.addEventListener('change', () => {
            const opt = variantSelect.selectedOptions[0];
            if (!opt || !opt.value) return;
            addLine({
                productVariantId: opt.value,
                productName: opt.dataset.name,
                sku: opt.dataset.sku,
                sellingPrice: parseFloat(opt.dataset.price || '0') || 0,
                quantityOnHand: parseFloat(opt.dataset.stock || '0') || 0,
                isActive: true
            });
            if (variantSelect.tomselect) {
                variantSelect.tomselect.clear(true);
            } else {
                variantSelect.value = '';
            }
            searchInput.focus();
        });
    }

    if (pickerSearchInput && pickerResults && searchUrl) {
        pickerSearchInput.addEventListener('input', () => {
            clearTimeout(pickerSearchTimer);
            const term = pickerSearchInput.value.trim();
            if (term.length < 2) {
                pickerResults.classList.add('d-none');
                pickerResults.replaceChildren();
                return;
            }
            pickerSearchTimer = setTimeout(async () => {
                try {
                    const resp = await fetch(`${searchUrl}?query=${encodeURIComponent(term)}`);
                    if (!resp.ok) return;
                    const items = await resp.json();
                    pickerResults.replaceChildren();
                    if (!items || items.length === 0) {
                        const empty = document.createElement('div');
                        empty.className = 'list-group-item small text-muted';
                        empty.textContent = msgNoMatches;
                        pickerResults.appendChild(empty);
                    } else {
                        items.forEach(item => {
                            const btn = document.createElement('button');
                            btn.type = 'button';
                            btn.className = 'list-group-item list-group-item-action d-flex justify-content-between align-items-center py-2';
                            const left = document.createElement('div');
                            const title = document.createElement('div');
                            title.className = 'fw-semibold small';
                            const meta = [item.size, item.color].filter(Boolean).join(' / ');
                            title.textContent = meta ? `${item.productName} (${meta})` : item.productName;
                            const sub = document.createElement('div');
                            sub.className = 'small text-muted';
                            sub.dir = 'ltr';
                            sub.textContent = item.sku;
                            left.appendChild(title);
                            left.appendChild(sub);
                            const right = document.createElement('div');
                            right.className = 'text-end small';
                            right.dir = 'ltr';
                            right.textContent = `${Number(item.sellingPrice).toFixed(2)} ${lblEgp} | ${Number(item.quantityOnHand || 0).toFixed(3)}`;
                            btn.appendChild(left);
                            btn.appendChild(right);
                            btn.addEventListener('click', () => {
                                addLine(item);
                                pickerResults.classList.add('d-none');
                                pickerSearchInput.value = '';
                                searchInput.focus();
                            });
                            pickerResults.appendChild(btn);
                        });
                    }
                    pickerResults.classList.remove('d-none');
                } catch {
                    pickerResults.classList.add('d-none');
                }
            }, 250);
        });

        document.addEventListener('click', e => {
            if (!pickerResults.contains(e.target) && e.target !== pickerSearchInput) {
                pickerResults.classList.add('d-none');
            }
        });
    }

    addProductBtn.addEventListener('click', lookupAndAdd);
    searchInput.addEventListener('keydown', e => {
        if (e.key === 'Enter') {
            e.preventDefault();
            lookupAndAdd();
        }
    });
    customerSelect.addEventListener('change', updateCustomerGuidance);
    discountTypeEl.addEventListener('change', recalc);
    discountValueEl.addEventListener('input', recalc);
    addPaymentBtn.addEventListener('click', () => addPaymentRow());

    let isSubmitting = false;
    form.addEventListener('submit', e => {
        if (isSubmitting) {
            e.preventDefault();
            return;
        }
        if (e.defaultPrevented) {
            return;
        }
        if (window.jQuery && window.jQuery.fn.valid && window.jQuery(form).data('validator') && !window.jQuery(form).valid()) {
            return;
        }
        isSubmitting = true;
        form.setAttribute('aria-busy', 'true');
        form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(btn => {
            btn.disabled = true;
        });
    });
    window.addEventListener('pageshow', e => {
        if (e.persisted) {
            isSubmitting = false;
            form.removeAttribute('aria-busy');
            form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(btn => {
                btn.disabled = false;
            });
        }
    });

    linesBody.querySelectorAll('tr[data-variant-id]').forEach(tr => {
        bindLineRow(tr, tr.dataset.variantId);
    });
    updateCustomerGuidance();
    addPaymentRow('1', '');
    recalc();
})();
