(() => {
    "use strict";

    function parseAmount(value) {
        if (value === null || value === undefined) {
            return 0;
        }
        const normalized = String(value).replace(/,/g, "").trim();
        if (!normalized) {
            return 0;
        }
        const parsed = Number.parseFloat(normalized);
        return Number.isFinite(parsed) ? parsed : 0;
    }

    function formatAmount(value) {
        return value.toFixed(2);
    }

    function initBalancedLinesForm(form) {
        const tbody = form.querySelector("[data-accounting-lines-body]");
        const template = form.querySelector("[data-accounting-line-template]");
        const addBtn = form.querySelector("[data-accounting-add-line]");
        const totalDebitEl = form.querySelector("[data-accounting-total-debit]");
        const totalCreditEl = form.querySelector("[data-accounting-total-credit]");
        const diffEl = form.querySelector("[data-accounting-diff]");
        const statusEl = form.querySelector("[data-accounting-balance-status]");
        const balancedText = form.getAttribute("data-label-balanced") || "Balanced";
        const unbalancedText = form.getAttribute("data-label-unbalanced") || "Unbalanced";
        const emptyText = form.getAttribute("data-label-empty") || "Enter amounts";
        const submitGuard = form.hasAttribute("data-accounting-require-balance");

        if (!tbody) {
            return;
        }

        function reindexRows() {
            const rows = tbody.querySelectorAll("[data-accounting-line-row]");
            rows.forEach((row, index) => {
                row.querySelectorAll("input, select, textarea").forEach((field) => {
                    const name = field.getAttribute("name");
                    if (name) {
                        field.setAttribute("name", name.replace(/Lines\[\d+\]/, `Lines[${index}]`));
                    }
                    const id = field.getAttribute("id");
                    if (id) {
                        field.setAttribute("id", id.replace(/Lines_\d+__/, `Lines_${index}__`));
                    }
                });
                const lineNo = row.querySelector("[data-accounting-line-number]");
                if (lineNo) {
                    lineNo.textContent = String(index + 1);
                }
            });
        }

        function updateTotals() {
            let debitTotal = 0;
            let creditTotal = 0;
            tbody.querySelectorAll(".js-acc-debit").forEach((el) => {
                debitTotal += parseAmount(el.value);
            });
            tbody.querySelectorAll(".js-acc-credit").forEach((el) => {
                creditTotal += parseAmount(el.value);
            });

            const roundedDebit = Math.round(debitTotal * 100) / 100;
            const roundedCredit = Math.round(creditTotal * 100) / 100;
            const diff = Math.round((roundedDebit - roundedCredit) * 100) / 100;

            if (totalDebitEl) {
                totalDebitEl.textContent = formatAmount(roundedDebit);
            }
            if (totalCreditEl) {
                totalCreditEl.textContent = formatAmount(roundedCredit);
            }
            if (diffEl) {
                diffEl.textContent = formatAmount(Math.abs(diff));
            }
            if (statusEl) {
                statusEl.classList.remove(
                    "bg-success-subtle", "text-success",
                    "bg-danger-subtle", "text-danger",
                    "bg-secondary-subtle", "text-secondary");
                if (roundedDebit === 0 && roundedCredit === 0) {
                    statusEl.textContent = emptyText;
                    statusEl.classList.add("bg-secondary-subtle", "text-secondary");
                } else if (diff === 0) {
                    statusEl.textContent = balancedText;
                    statusEl.classList.add("bg-success-subtle", "text-success");
                } else {
                    statusEl.textContent = unbalancedText;
                    statusEl.classList.add("bg-danger-subtle", "text-danger");
                }
            }
        }

        function syncReferencePicker(row, clearOnTypeChange) {
            const typeSelect = row.querySelector("[data-accounting-subledger-type]");
            const container = row.querySelector("[data-accounting-ref-container]");
            if (!typeSelect || !container) {
                return;
            }

            const hiddenInput = container.querySelector("[data-accounting-ref-value]");
            const noneLabel = container.querySelector("[data-accounting-ref-none]");
            const selectedType = typeSelect.value;

            if (clearOnTypeChange && hiddenInput) {
                hiddenInput.value = "";
            }

            container.querySelectorAll("[data-accounting-ref-select]").forEach((picker) => {
                const pickerType = picker.getAttribute("data-accounting-ref-select");
                const isMatch = pickerType === selectedType
                    || (pickerType === "Customer" && selectedType === "CustomerCredit")
                    || (pickerType === "Supplier" && selectedType === "SupplierCredit");
                picker.classList.toggle("d-none", !isMatch);

                if (isMatch) {
                    if (clearOnTypeChange) {
                        const nonEmptyOptions = Array.from(picker.options).filter((o) => o.value !== "");
                        if (pickerType === "Inventory" && nonEmptyOptions.length === 1 && !picker.disabled) {
                            picker.value = nonEmptyOptions[0].value;
                            if (hiddenInput) {
                                hiddenInput.value = picker.value;
                            }
                        } else {
                            picker.value = "";
                        }
                    } else if (hiddenInput && hiddenInput.value) {
                        picker.value = hiddenInput.value;
                    } else if (pickerType === "Inventory" && !picker.disabled) {
                        const nonEmptyOptions = Array.from(picker.options).filter((o) => o.value !== "");
                        if (nonEmptyOptions.length === 1 && picker.value === nonEmptyOptions[0].value && hiddenInput) {
                            hiddenInput.value = picker.value;
                        }
                    }
                    if (picker.tomselect) {
                        picker.tomselect.setValue(picker.value, true);
                    }
                }
            });

            if (noneLabel) {
                const isGl = selectedType !== "Customer"
                    && selectedType !== "CustomerCredit"
                    && selectedType !== "Supplier"
                    && selectedType !== "SupplierCredit"
                    && selectedType !== "Inventory";
                noneLabel.classList.toggle("d-none", !isGl);
            }
        }

        function getSubledgerLabel(subledgerType) {
            return form.getAttribute(`data-subledger-label-${subledgerType}`) || subledgerType;
        }

        function syncSubledgerFromAccount(row, clearOnAccountChange) {
            const accountSelect = row.querySelector("[data-accounting-account-select]");
            const typeInput = row.querySelector("[data-accounting-subledger-type]");
            const labelEl = row.querySelector("[data-accounting-subledger-label]");
            if (!accountSelect || !typeInput) {
                syncReferencePicker(row, clearOnAccountChange);
                return;
            }

            const selectedOption = accountSelect.options[accountSelect.selectedIndex];
            const derivedType = selectedOption?.getAttribute("data-subledger-type") || "GeneralLedger";
            const changed = typeInput.value !== derivedType;
            typeInput.value = derivedType;

            if (labelEl) {
                labelEl.textContent = getSubledgerLabel(derivedType);
                labelEl.classList.remove(
                    "bg-secondary-subtle", "text-secondary",
                    "bg-primary-subtle", "text-primary",
                    "bg-info-subtle", "text-info",
                    "bg-warning-subtle", "text-warning-emphasis");
                if (derivedType === "Customer" || derivedType === "CustomerCredit") {
                    labelEl.classList.add("bg-primary-subtle", "text-primary");
                } else if (derivedType === "Supplier" || derivedType === "SupplierCredit") {
                    labelEl.classList.add("bg-warning-subtle", "text-warning-emphasis");
                } else if (derivedType === "Inventory") {
                    labelEl.classList.add("bg-info-subtle", "text-info");
                } else {
                    labelEl.classList.add("bg-secondary-subtle", "text-secondary");
                }
            }

            syncReferencePicker(row, clearOnAccountChange && changed);
        }

        if (addBtn && template) {
            addBtn.addEventListener("click", () => {
                const clone = template.content.cloneNode(true);
                tbody.appendChild(clone);
                reindexRows();
                const rows = tbody.querySelectorAll("[data-accounting-line-row]");
                const addedRow = rows[rows.length - 1];
                if (addedRow) {
                    syncSubledgerFromAccount(addedRow, false);
                }
                updateTotals();
            });
        }

        tbody.addEventListener("change", (event) => {
            if (event.target.matches("[data-accounting-account-select]")) {
                const row = event.target.closest("[data-accounting-line-row]");
                if (row) {
                    syncSubledgerFromAccount(row, true);
                }
            } else if (event.target.matches("[data-accounting-subledger-type]")) {
                const row = event.target.closest("[data-accounting-line-row]");
                if (row) {
                    syncReferencePicker(row, true);
                }
            } else if (event.target.matches("[data-accounting-ref-select]")) {
                const container = event.target.closest("[data-accounting-ref-container]");
                const hiddenInput = container?.querySelector("[data-accounting-ref-value]");
                if (hiddenInput) {
                    hiddenInput.value = event.target.value || "";
                }
            }
        });

        tbody.addEventListener("click", (event) => {
            const removeBtn = event.target.closest("[data-accounting-remove-line]");
            if (!removeBtn) {
                return;
            }
            const rows = tbody.querySelectorAll("[data-accounting-line-row]");
            if (rows.length <= 2) {
                const row = removeBtn.closest("[data-accounting-line-row]");
                if (row) {
                    row.querySelectorAll("input, select").forEach((field) => {
                        if (field.type === "number") {
                            field.value = "0.00";
                        } else if (field.tagName === "SELECT") {
                            field.selectedIndex = 0;
                            if (field.tomselect) {
                                field.tomselect.setValue(field.value, true);
                            }
                        } else {
                            field.value = "";
                        }
                    });
                    syncSubledgerFromAccount(row, true);
                }
            } else {
                removeBtn.closest("[data-accounting-line-row]")?.remove();
                reindexRows();
            }
            updateTotals();
        });

        tbody.addEventListener("input", (event) => {
            if (event.target.matches(".js-acc-debit, .js-acc-credit")) {
                updateTotals();
            }
        });

        if (submitGuard) {
            form.addEventListener("submit", (event) => {
                let debitTotal = 0;
                let creditTotal = 0;
                tbody.querySelectorAll(".js-acc-debit").forEach((el) => {
                    debitTotal += parseAmount(el.value);
                });
                tbody.querySelectorAll(".js-acc-credit").forEach((el) => {
                    creditTotal += parseAmount(el.value);
                });
                const roundedDebit = Math.round(debitTotal * 100) / 100;
                const roundedCredit = Math.round(creditTotal * 100) / 100;
                if (roundedDebit <= 0 || roundedDebit !== roundedCredit) {
                    const msg = form.getAttribute("data-error-unbalanced");
                    if (msg) {
                        const alertBox = form.querySelector("[data-accounting-client-error]");
                        if (alertBox) {
                            alertBox.textContent = msg;
                            alertBox.classList.remove("d-none");
                        }
                    }
                    event.preventDefault();
                }
            });
        }

        tbody.querySelectorAll("[data-accounting-line-row]").forEach((row) => syncSubledgerFromAccount(row, false));
        updateTotals();
    }

    document.addEventListener("DOMContentLoaded", () => {
        document.querySelectorAll("[data-accounting-lines-form]").forEach(initBalancedLinesForm);

        document.querySelectorAll("[data-accounting-confirm]").forEach((form) => {
            form.addEventListener("submit", (event) => {
                if (form.dataset.erpConfirmed === "true") {
                    return;
                }
                const message = form.getAttribute("data-accounting-confirm");
                if (!message) {
                    return;
                }
                if (!form.noValidate && !form.checkValidity()) {
                    return;
                }
                event.preventDefault();
                const submitter = event.submitter instanceof HTMLElement ? event.submitter : null;
                const button = submitter || form.querySelector('button[type="submit"], input[type="submit"]');
                const confirmFn = typeof window.erpConfirm === "function"
                    ? window.erpConfirm
                    : (opts) => Promise.resolve(window.confirm(opts.message));

                let variant = "primary";
                if (button) {
                    if (button.classList.contains("btn-danger") || button.classList.contains("btn-outline-danger")) {
                        variant = "danger";
                    } else if (button.classList.contains("btn-success") || button.classList.contains("btn-outline-success")) {
                        variant = "success";
                    } else if (button.classList.contains("btn-warning") || button.classList.contains("btn-outline-warning")) {
                        variant = "warning";
                    }
                }

                confirmFn({
                    message,
                    variant,
                    trigger: button || form
                }).then((confirmed) => {
                    if (!confirmed) {
                        return;
                    }
                    form.dataset.erpConfirmed = "true";
                    if (typeof form.requestSubmit === "function") {
                        if (submitter && form.contains(submitter)) {
                            form.requestSubmit(submitter);
                        } else {
                            form.requestSubmit();
                        }
                    } else {
                        form.submit();
                    }
                    delete form.dataset.erpConfirmed;
                });
            });
        });
    });
})();
