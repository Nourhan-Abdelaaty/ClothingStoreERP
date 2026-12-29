(() => {
    "use strict";

    // Opening Balance dynamic line repeater
    const obBody = document.querySelector("[data-ob-lines-body]");
    const obAddBtn = document.querySelector("[data-ob-add-line]");
    const obTemplate = document.getElementById("ob-line-template");

    if (obBody instanceof HTMLElement && obAddBtn instanceof HTMLButtonElement && obTemplate instanceof HTMLTemplateElement) {
        const recalcOpeningBalanceRow = (row) => {
            if (!(row instanceof Element)) {
                return;
            }
            const qtyInput = row.querySelector("[data-ob-qty]");
            const unitCostInput = row.querySelector("[data-ob-unit-cost]");
            const totalInput = row.querySelector("[data-ob-total-value]");
            if (!(qtyInput instanceof HTMLInputElement)
                || !(unitCostInput instanceof HTMLInputElement)
                || !(totalInput instanceof HTMLInputElement)) {
                return;
            }

            const qtyText = qtyInput.value.trim();
            const unitCostText = unitCostInput.value.trim();
            if (qtyText === "" || unitCostText === "") {
                totalInput.value = "";
                return;
            }

            const qty = parseFloat(qtyText);
            const unitCost = parseFloat(unitCostText);
            if (!Number.isFinite(qty) || !Number.isFinite(unitCost) || qty < 0 || unitCost < 0) {
                totalInput.value = "";
                return;
            }

            totalInput.value = (qty * unitCost).toFixed(2);
        };

        const reindexOpeningBalanceLines = () => {
            const rows = Array.from(obBody.querySelectorAll("[data-ob-line-row]"));
            rows.forEach((row, index) => {
                row.querySelectorAll("[name]").forEach((el) => {
                    const name = el.getAttribute("name");
                    if (!name) {
                        return;
                    }
                    el.setAttribute("name", name.replace(/Lines\[[^\]]+\]/g, `Lines[${index}]`));
                });
                row.querySelectorAll('input[type="hidden"][name="__Invariant"]').forEach((el) => {
                    const value = el.getAttribute("value");
                    if (!value) {
                        return;
                    }
                    el.setAttribute("value", value.replace(/Lines\[[^\]]+\]/g, `Lines[${index}]`));
                });
            });
        };

        obBody.querySelectorAll("[data-ob-line-row]").forEach(recalcOpeningBalanceRow);

        obBody.addEventListener("input", (event) => {
            const target = event.target;
            if (!(target instanceof Element)) {
                return;
            }
            if (!target.matches("[data-ob-qty], [data-ob-unit-cost]")) {
                return;
            }
            recalcOpeningBalanceRow(target.closest("[data-ob-line-row]"));
        });

        obAddBtn.addEventListener("click", () => {
            const index = obBody.querySelectorAll("[data-ob-line-row]").length;
            const html = obTemplate.innerHTML.replace(/__index__/g, String(index));
            const temp = document.createElement("tbody");
            temp.innerHTML = html.trim();
            const row = temp.firstElementChild;
            if (!row) {
                return;
            }
            obBody.appendChild(row);
            reindexOpeningBalanceLines();
        });

        obBody.addEventListener("click", (event) => {
            const target = event.target;
            if (!(target instanceof Element)) {
                return;
            }
            const removeBtn = target.closest("[data-ob-remove-line]");
            if (!(removeBtn instanceof HTMLButtonElement)) {
                return;
            }
            const rows = obBody.querySelectorAll("[data-ob-line-row]");
            if (rows.length <= 1) {
                return;
            }
            const row = removeBtn.closest("[data-ob-line-row]");
            if (row) {
                row.remove();
                reindexOpeningBalanceLines();
            }
        });
    }

    // Manual Adjustment progressive toggle (Increase -> TotalValue, Decrease -> AdjustmentCategory)
    const adjustSkuSelect = document.querySelector("[data-adjust-sku-select]");
    const adjustProductIdInput = document.getElementById("ProductId");
    if (adjustSkuSelect instanceof HTMLSelectElement && adjustProductIdInput instanceof HTMLInputElement) {
        const syncAdjustProductId = () => {
            const opt = adjustSkuSelect.options[adjustSkuSelect.selectedIndex];
            adjustProductIdInput.value = opt?.getAttribute("data-product-id") || "";
        };
        adjustSkuSelect.addEventListener("change", syncAdjustProductId);
    }

    const adjustDirectionSelect = document.querySelector("[data-adjust-direction-select]");
    const adjustTotalValueGroup = document.querySelector("[data-adjust-total-value-group]");
    const adjustTotalValueInput = document.querySelector("[data-adjust-total-value-input]");
    const adjustCategoryGroup = document.querySelector("[data-adjust-category-group]");
    const adjustCategorySelect = document.querySelector("[data-adjust-category-select]");

    if (adjustDirectionSelect instanceof HTMLSelectElement) {
        const updateAdjustFields = () => {
            const isIncrease = adjustDirectionSelect.value === "Increase" || adjustDirectionSelect.value === "1";

            if (adjustTotalValueGroup instanceof HTMLElement) {
                adjustTotalValueGroup.classList.toggle("d-none", !isIncrease);
            }
            if (adjustTotalValueInput instanceof HTMLInputElement) {
                adjustTotalValueInput.disabled = !isIncrease;
                adjustTotalValueInput.required = isIncrease;
            }
            if (adjustCategoryGroup instanceof HTMLElement) {
                adjustCategoryGroup.classList.toggle("d-none", isIncrease);
            }
            if (adjustCategorySelect instanceof HTMLSelectElement) {
                adjustCategorySelect.disabled = isIncrease;
            }
        };

        adjustDirectionSelect.addEventListener("change", updateAdjustFields);
        updateAdjustFields();
    }

    // Create Stocktake scope toggle
    const scopeSelect = document.querySelector("[data-stocktake-scope-select]");
    const subsetPanel = document.querySelector("[data-stocktake-subset-panel]");
    if (scopeSelect instanceof HTMLSelectElement && subsetPanel instanceof HTMLElement) {
        const updateScopeVisibility = () => {
            const isSubset = scopeSelect.value === "Subset" || scopeSelect.value === "2";
            subsetPanel.classList.toggle("d-none", !isSubset);
        };
        scopeSelect.addEventListener("change", updateScopeVisibility);
        updateScopeVisibility();
    }

    // Searchable multi-select controls (Create Stocktake subset selection)
    const multiSelects = Array.from(document.querySelectorAll("[data-erp-multiselect]"));
    multiSelects.forEach((root) => {
        if (!(root instanceof HTMLElement)) {
            return;
        }

        const searchInput = root.querySelector("[data-ms-search]");
        const listEl = root.querySelector("[data-ms-list]");
        const emptyNoMatchesEl = root.querySelector("[data-ms-empty-matches]");
        const emptyNoOptionsEl = root.querySelector("[data-ms-empty-options]");
        const chipsEl = root.querySelector("[data-ms-chips]");
        const countEl = root.querySelector("[data-ms-count]");
        const clearBtn = root.querySelector("[data-ms-clear]");

        const countTemplate = root.getAttribute("data-count-template") || "{0}";
        const removeTemplate = root.getAttribute("data-remove-label") || "Remove {0}";

        const options = Array.from(root.querySelectorAll("[data-ms-option]")).filter(
            (el) => el instanceof HTMLElement
        );

        const getCheckbox = (optionEl) => {
            const cb = optionEl.querySelector("[data-ms-checkbox]");
            return cb instanceof HTMLInputElement ? cb : null;
        };

        const getVisibleCheckboxes = () =>
            options
                .filter((opt) => !opt.classList.contains("d-none"))
                .map((opt) => getCheckbox(opt))
                .filter((cb) => cb instanceof HTMLInputElement);

        const updateFilter = () => {
            if (options.length === 0) {
                if (emptyNoOptionsEl instanceof HTMLElement) {
                    emptyNoOptionsEl.classList.remove("d-none");
                }
                if (emptyNoMatchesEl instanceof HTMLElement) {
                    emptyNoMatchesEl.classList.add("d-none");
                }
                return;
            }

            const query =
                searchInput instanceof HTMLInputElement
                    ? searchInput.value.trim().toLowerCase()
                    : "";

            let visibleCount = 0;
            options.forEach((opt) => {
                const text = (opt.getAttribute("data-search-text") || opt.textContent || "").toLowerCase();
                const matches = query === "" || text.includes(query);
                opt.classList.toggle("d-none", !matches);
                if (matches) {
                    visibleCount += 1;
                }
            });

            if (emptyNoOptionsEl instanceof HTMLElement) {
                emptyNoOptionsEl.classList.add("d-none");
            }
            if (emptyNoMatchesEl instanceof HTMLElement) {
                emptyNoMatchesEl.classList.toggle("d-none", visibleCount > 0);
            }
        };

        const syncSelectionUi = (focusValueAfterRemove = null) => {
            const selected = [];
            options.forEach((opt) => {
                const cb = getCheckbox(opt);
                const isChecked = cb !== null && cb.checked;
                opt.classList.toggle("is-selected", isChecked);
                if (isChecked) {
                    selected.push({
                        value: cb.value,
                        label: cb.getAttribute("data-label") || opt.textContent?.trim() || cb.value,
                        checkbox: cb
                    });
                }
            });

            if (countEl instanceof HTMLElement) {
                countEl.textContent = countTemplate.replace("{0}", String(selected.length));
                countEl.classList.toggle("has-selection", selected.length > 0);
            }

            if (clearBtn instanceof HTMLButtonElement) {
                clearBtn.classList.toggle("d-none", selected.length === 0);
            }

            if (chipsEl instanceof HTMLElement) {
                chipsEl.textContent = "";
                chipsEl.classList.toggle("d-none", selected.length === 0);

                selected.forEach((item) => {
                    const chip = document.createElement("span");
                    chip.className = "erp-multiselect-chip";

                    const textSpan = document.createElement("span");
                    textSpan.className = "erp-multiselect-chip-text";
                    textSpan.textContent = item.label;
                    textSpan.setAttribute("title", item.label);

                    const removeBtn = document.createElement("button");
                    removeBtn.type = "button";
                    removeBtn.className = "erp-multiselect-chip-remove";
                    removeBtn.setAttribute("aria-label", removeTemplate.replace("{0}", item.label));
                    removeBtn.setAttribute("data-ms-chip-value", item.value);
                    removeBtn.textContent = "×";

                    removeBtn.addEventListener("click", () => {
                        const buttons = Array.from(chipsEl.querySelectorAll("[data-ms-chip-value]"));
                        const currentIndex = buttons.indexOf(removeBtn);
                        const nextFocusTarget =
                            buttons[currentIndex + 1] || buttons[currentIndex - 1] || null;
                        const nextFocusValue =
                            nextFocusTarget instanceof HTMLElement
                                ? nextFocusTarget.getAttribute("data-ms-chip-value")
                                : null;

                        item.checkbox.checked = false;
                        item.checkbox.dispatchEvent(new Event("change", { bubbles: true }));

                        if (nextFocusValue) {
                            const restored = chipsEl.querySelector(
                                `[data-ms-chip-value="${CSS.escape(nextFocusValue)}"]`
                            );
                            if (restored instanceof HTMLButtonElement) {
                                restored.focus();
                                return;
                            }
                        }
                        if (searchInput instanceof HTMLInputElement) {
                            searchInput.focus();
                        }
                    });

                    chip.appendChild(textSpan);
                    chip.appendChild(removeBtn);
                    chipsEl.appendChild(chip);
                });

                if (focusValueAfterRemove) {
                    const restored = chipsEl.querySelector(
                        `[data-ms-chip-value="${CSS.escape(focusValueAfterRemove)}"]`
                    );
                    if (restored instanceof HTMLButtonElement) {
                        restored.focus();
                    }
                }
            }
        };

        if (searchInput instanceof HTMLInputElement) {
            searchInput.addEventListener("input", updateFilter);
            searchInput.addEventListener("keydown", (event) => {
                if (event.key === "ArrowDown") {
                    const visible = getVisibleCheckboxes();
                    if (visible.length > 0) {
                        event.preventDefault();
                        visible[0].focus();
                    }
                } else if (event.key === "Escape" && searchInput.value !== "") {
                    event.preventDefault();
                    searchInput.value = "";
                    updateFilter();
                } else if (event.key === "Enter") {
                    event.preventDefault();
                }
            });
        }

        if (listEl instanceof HTMLElement) {
            listEl.addEventListener("change", (event) => {
                if (event.target instanceof HTMLInputElement && event.target.hasAttribute("data-ms-checkbox")) {
                    syncSelectionUi();
                }
            });

            listEl.addEventListener("keydown", (event) => {
                const target = event.target;
                if (!(target instanceof HTMLInputElement) || !target.hasAttribute("data-ms-checkbox")) {
                    return;
                }

                const visible = getVisibleCheckboxes();
                const currentIndex = visible.indexOf(target);

                if (event.key === "ArrowDown") {
                    event.preventDefault();
                    if (currentIndex >= 0 && currentIndex < visible.length - 1) {
                        visible[currentIndex + 1].focus();
                    }
                } else if (event.key === "ArrowUp") {
                    event.preventDefault();
                    if (currentIndex > 0) {
                        visible[currentIndex - 1].focus();
                    } else if (searchInput instanceof HTMLInputElement) {
                        searchInput.focus();
                    }
                } else if (event.key === "Home") {
                    event.preventDefault();
                    if (visible.length > 0) {
                        visible[0].focus();
                    }
                } else if (event.key === "End") {
                    event.preventDefault();
                    if (visible.length > 0) {
                        visible[visible.length - 1].focus();
                    }
                } else if (event.key === "Enter") {
                    event.preventDefault();
                    target.checked = !target.checked;
                    syncSelectionUi();
                } else if (event.key === "Escape") {
                    event.preventDefault();
                    if (searchInput instanceof HTMLInputElement) {
                        searchInput.focus();
                    }
                }
            });
        }

        if (clearBtn instanceof HTMLButtonElement) {
            clearBtn.addEventListener("click", () => {
                options.forEach((opt) => {
                    const cb = getCheckbox(opt);
                    if (cb) {
                        cb.checked = false;
                    }
                });
                syncSelectionUi();
                if (searchInput instanceof HTMLInputElement) {
                    searchInput.focus();
                }
            });
        }

        updateFilter();
        syncSelectionUi();
    });

    // Stocktake live variance and product-total preview
    const stocktakeRows = Array.from(document.querySelectorAll("[data-st-line]"));
    if (stocktakeRows.length > 0) {
        const recalcStocktakeTotals = () => {
            const productAggregates = new Map();

            stocktakeRows.forEach((row) => {
                const productId = row.getAttribute("data-product-id") || "";
                const sysQty = parseFloat(row.getAttribute("data-system-qty") || "0");
                const input = row.querySelector("[data-st-physical-input]");
                const varianceCell = row.querySelector("[data-st-variance]");
                const totalValueWrap = row.querySelector("[data-st-total-value-wrap]");
                const totalValueInput = row.querySelector("[data-st-total-value-input]");
                const totalValueNa = row.querySelector("[data-st-total-value-na]");

                if (!productAggregates.has(productId)) {
                    productAggregates.set(productId, { sys: 0, phys: 0, hasPhys: false });
                }
                const agg = productAggregates.get(productId);
                agg.sys += isNaN(sysQty) ? 0 : sysQty;

                let hasZeroStockSurplus = false;
                if (input instanceof HTMLInputElement && input.value.trim() !== "") {
                    const physQty = parseFloat(input.value);
                    if (!isNaN(physQty)) {
                        hasZeroStockSurplus = sysQty === 0 && physQty > 0;
                        const variance = physQty - sysQty;
                        if (varianceCell) {
                            const formatted = variance.toFixed(3);
                            varianceCell.textContent = variance > 0 ? `+${formatted}` : formatted;
                        }
                        agg.phys += physQty;
                        agg.hasPhys = true;
                    } else if (varianceCell) {
                        varianceCell.textContent = "-";
                    }
                } else if (varianceCell && input instanceof HTMLInputElement) {
                    varianceCell.textContent = "-";
                }

                if (totalValueWrap instanceof HTMLElement && totalValueInput instanceof HTMLInputElement) {
                    totalValueWrap.classList.toggle("d-none", !hasZeroStockSurplus);
                    totalValueInput.disabled = !hasZeroStockSurplus;
                    totalValueInput.required = hasZeroStockSurplus;
                    if (totalValueNa instanceof HTMLElement) {
                        totalValueNa.classList.toggle("d-none", hasZeroStockSurplus);
                    }
                }
            });

            productAggregates.forEach((agg, productId) => {
                const totalRow = document.querySelector(`[data-st-product-total="${productId}"]`);
                if (!totalRow) {
                    return;
                }
                const physCell = totalRow.querySelector("[data-st-prod-physical]");
                const varCell = totalRow.querySelector("[data-st-prod-variance]");
                if (physCell) {
                    physCell.textContent = agg.hasPhys ? agg.phys.toFixed(3) : "-";
                }
                if (varCell) {
                    const diff = agg.phys - agg.sys;
                    varCell.textContent = agg.hasPhys ? (diff > 0 ? `+${diff.toFixed(3)}` : diff.toFixed(3)) : "-";
                }
            });
        };

        stocktakeRows.forEach((row) => {
            const input = row.querySelector("[data-st-physical-input]");
            if (input instanceof HTMLInputElement) {
                input.addEventListener("input", recalcStocktakeTotals);
            }
        });
        recalcStocktakeTotals();
    }
})();
