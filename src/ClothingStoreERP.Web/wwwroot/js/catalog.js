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
    }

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
