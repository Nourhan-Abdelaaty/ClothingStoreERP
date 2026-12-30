(() => {
    "use strict";

    // Dynamic initial variants repeater on Create Product page
    const variantList = document.querySelector("[data-variant-list]");
    const addVariantBtn = document.querySelector("[data-add-variant]");
    const variantTemplate = document.getElementById("initial-variant-template");

    if (variantList instanceof HTMLElement && addVariantBtn instanceof HTMLButtonElement && variantTemplate instanceof HTMLTemplateElement) {
        const numberPattern = variantList.dataset.variantLabelPattern || "Variant #{0}";
        const rebindValidation = () => {
            if (typeof window.jQuery === "undefined") {
                return;
            }
            const form = variantList.closest("form");
            if (!form) {
                return;
            }
            const $form = window.jQuery(form);
            $form.removeData("validator");
            $form.removeData("unobtrusiveValidation");
            if (window.jQuery.validator && window.jQuery.validator.unobtrusive) {
                window.jQuery.validator.unobtrusive.parse($form);
            }
        };

        const reindexAdditionalVariants = () => {
            const extraCards = Array.from(variantList.querySelectorAll("[data-variant-card][data-extra='true']"));
            extraCards.forEach((card, idx) => {
                const displayNumber = idx + 2;
                const title = card.querySelector("[data-variant-title]");
                if (title) {
                    title.textContent = numberPattern.replace("{0}", String(displayNumber));
                }

                card.querySelectorAll("input, select, label, span[data-valmsg-for], span[id]").forEach((el) => {
                    ["name", "id", "for", "data-valmsg-for", "aria-describedby", "value"].forEach((attr) => {
                        if (attr === "value" && el.getAttribute("name") !== "__Invariant") {
                            return;
                        }
                        const val = el.getAttribute(attr);
                        if (!val) {
                            return;
                        }
                        const updated = val
                            .replace(/AdditionalVariants\[\d+\]/g, `AdditionalVariants[${idx}]`)
                            .replace(/AdditionalVariants_\d+__/g, `AdditionalVariants_${idx}__`);
                        if (updated !== val) {
                            el.setAttribute(attr, updated);
                        }
                    });
                });
            });

            const countBadge = document.querySelector("[data-variant-count]");
            if (countBadge) {
                countBadge.textContent = String(extraCards.length + 1);
            }
        };

        addVariantBtn.addEventListener("click", () => {
            const wrapper = document.createElement("div");
            wrapper.innerHTML = variantTemplate.innerHTML.trim();
            const newCard = wrapper.firstElementChild;
            if (!newCard) {
                return;
            }

            variantList.appendChild(newCard);
            reindexAdditionalVariants();
            rebindValidation();

            const firstInput = newCard.querySelector("input:not([disabled])");
            if (firstInput instanceof HTMLInputElement) {
                firstInput.focus();
            }
        });

        variantList.addEventListener("click", (event) => {
            const target = event.target;
            if (!(target instanceof Element)) {
                return;
            }
            const removeBtn = target.closest("[data-remove-variant]");
            if (!(removeBtn instanceof HTMLButtonElement)) {
                return;
            }
            const card = removeBtn.closest("[data-variant-card][data-extra='true']");
            if (!card) {
                return;
            }
            card.remove();
            reindexAdditionalVariants();
            rebindValidation();
            addVariantBtn.focus();
        });

        reindexAdditionalVariants();

        // Quick Size x Color Matrix Generator
        const matrixContainer = document.querySelector("[data-variant-matrix]");
        if (matrixContainer instanceof HTMLElement) {
            const sizesInput = matrixContainer.querySelector("[data-matrix-sizes]");
            const colorsInput = matrixContainer.querySelector("[data-matrix-colors]");
            const generateBtn = matrixContainer.querySelector("[data-matrix-generate]");

            const parseTokens = (el) => {
                if (!(el instanceof HTMLInputElement)) {
                    return [];
                }
                const seen = new Set();
                return el.value
                    .split(/[,،\n]+/)
                    .map((s) => s.trim())
                    .filter((s) => {
                        if (!s) return false;
                        const key = s.toLowerCase();
                        if (seen.has(key)) return false;
                        seen.add(key);
                        return true;
                    });
            };

            if (generateBtn instanceof HTMLButtonElement) {
                generateBtn.addEventListener("click", () => {
                    const sizes = parseTokens(sizesInput);
                    const colors = parseTokens(colorsInput);
                    if (sizes.length === 0 && colors.length === 0) {
                        return;
                    }

                    const combinations = [];
                    if (sizes.length > 0 && colors.length > 0) {
                        sizes.forEach((size) => colors.forEach((color) => combinations.push({ size, color })));
                    } else if (sizes.length > 0) {
                        sizes.forEach((size) => combinations.push({ size, color: "" }));
                    } else {
                        colors.forEach((color) => combinations.push({ size: "", color }));
                    }

                    const initialPrice = document.getElementById("InitialSellingPrice")?.value || "";
                    const initialPurchasePrice = document.getElementById("InitialDefaultPurchasePrice")?.value || "";
                    const initialBaseUnit = document.getElementById("InitialBaseUnitId")?.value || "";
                    const initialSizeEl = document.getElementById("InitialSize");
                    const initialColorEl = document.getElementById("InitialColor");

                    // Clear existing extra cards so matrix stays clean
                    variantList.querySelectorAll("[data-variant-card][data-extra='true']").forEach((el) => el.remove());

                    combinations.forEach((combo, index) => {
                        if (index === 0) {
                            if (initialSizeEl instanceof HTMLInputElement) initialSizeEl.value = combo.size;
                            if (initialColorEl instanceof HTMLInputElement) initialColorEl.value = combo.color;
                            return;
                        }

                        const wrapper = document.createElement("div");
                        wrapper.innerHTML = variantTemplate.innerHTML.trim();
                        const newCard = wrapper.firstElementChild;
                        if (!newCard) return;

                        const priceEl = newCard.querySelector("input[name$='.SellingPrice']");
                        if (priceEl instanceof HTMLInputElement && initialPrice) priceEl.value = initialPrice;

                        const purchaseEl = newCard.querySelector("input[name$='.DefaultPurchasePrice']");
                        if (purchaseEl instanceof HTMLInputElement && initialPurchasePrice) purchaseEl.value = initialPurchasePrice;

                        const unitEl = newCard.querySelector("select[name$='.BaseUnitId']");
                        if (unitEl instanceof HTMLSelectElement && initialBaseUnit) unitEl.value = initialBaseUnit;

                        const sizeEl = newCard.querySelector("input[name$='.Size']");
                        if (sizeEl instanceof HTMLInputElement) sizeEl.value = combo.size;

                        const colorEl = newCard.querySelector("input[name$='.Color']");
                        if (colorEl instanceof HTMLInputElement) colorEl.value = combo.color;

                        variantList.appendChild(newCard);
                    });

                    reindexAdditionalVariants();
                    rebindValidation();
                });
            }
        }
    }

    // Live image preview before upload
    document.addEventListener("change", (event) => {
        const input = event.target;
        if (!(input instanceof HTMLInputElement) || input.type !== "file") {
            return;
        }
        const previewKey = input.getAttribute("data-image-input");
        if (!previewKey) {
            return;
        }
        const previewImg = document.querySelector(`[data-image-preview="${previewKey}"]`);
        if (!(previewImg instanceof HTMLImageElement)) {
            return;
        }
        const file = input.files && input.files[0];
        if (!file) {
            return;
        }
        const objectUrl = URL.createObjectURL(file);
        previewImg.src = objectUrl;
        previewImg.classList.remove("d-none");
    });

    // Optional internal EAN-13 barcode generator (prefix 200 reserved for in-store use)
    const generateEan13 = () => {
        let body = "200";
        for (let i = 0; i < 9; i += 1) {
            body += String(Math.floor(Math.random() * 10));
        }
        let sum = 0;
        for (let i = 0; i < 12; i += 1) {
            const digit = Number(body[i]);
            sum += i % 2 === 0 ? digit : digit * 3;
        }
        const checkDigit = (10 - (sum % 10)) % 10;
        return body + String(checkDigit);
    };

    document.addEventListener("click", (event) => {
        const target = event.target;
        if (!(target instanceof Element)) {
            return;
        }
        const btn = target.closest("[data-generate-barcode]");
        if (!(btn instanceof HTMLButtonElement)) {
            return;
        }
        const group = btn.closest(".input-group");
        const input = group ? group.querySelector("input[type='text'], input:not([type])") : null;
        if (input instanceof HTMLInputElement) {
            input.value = generateEan13();
            input.dispatchEvent(new Event("input", { bubbles: true }));
            input.dispatchEvent(new Event("change", { bubbles: true }));
        }
    });

    // Instant client-side filtering for Categories and Brands tables
    document.querySelectorAll("[data-catalog-filter-input]").forEach((input) => {
        if (!(input instanceof HTMLInputElement)) {
            return;
        }
        const tableSelector = input.dataset.catalogFilterInput;
        if (!tableSelector) {
            return;
        }
        const table = document.querySelector(tableSelector);
        if (!(table instanceof HTMLElement)) {
            return;
        }
        const emptyRow = table.querySelector("[data-filter-empty]");
        const rows = Array.from(table.querySelectorAll("tbody tr[data-filter-text]"));
        const counter = input.dataset.filterCounter ? document.querySelector(input.dataset.filterCounter) : null;

        const applyFilter = () => {
            const query = input.value.trim().toLowerCase();
            let visibleCount = 0;

            rows.forEach((row) => {
                const text = (row.getAttribute("data-filter-text") || "").toLowerCase();
                const isMatch = query.length === 0 || text.includes(query);
                row.classList.toggle("d-none", !isMatch);
                if (isMatch) {
                    visibleCount += 1;
                }
            });

            if (emptyRow) {
                emptyRow.classList.toggle("d-none", visibleCount > 0 || rows.length === 0);
            }
            if (counter) {
                counter.textContent = String(visibleCount);
            }
        };

        input.addEventListener("input", applyFilter);
    });

    // Confirmation modal binding for Brand and Category soft delete
    const deleteModal = document.getElementById("catalog-delete-modal");
    if (deleteModal instanceof HTMLElement) {
        const messageEl = deleteModal.querySelector("[data-delete-message]");
        const idInput = deleteModal.querySelector("[data-delete-id-input]");
        const messagePattern = deleteModal.dataset.deleteMessagePattern || 'Are you sure you want to delete "{0}"?';

        deleteModal.addEventListener("show.bs.modal", (event) => {
            const trigger = event.relatedTarget;
            if (!(trigger instanceof Element)) {
                return;
            }
            const id = trigger.getAttribute("data-delete-id") || "";
            const name = trigger.getAttribute("data-delete-name") || "";

            if (idInput instanceof HTMLInputElement) {
                idInput.value = id;
            }
            if (messageEl) {
                messageEl.textContent = messagePattern.replace("{0}", name);
            }
        });
    }
})();
