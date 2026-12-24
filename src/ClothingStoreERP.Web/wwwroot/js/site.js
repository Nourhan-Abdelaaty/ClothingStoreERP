const passwordToggleScript = document.currentScript;

document.querySelectorAll("[data-password-toggle]").forEach((toggle) => {
    const passwordInput = document.getElementById(toggle.getAttribute("aria-controls"));
    if (!(passwordInput instanceof HTMLInputElement)) {
        return;
    }

    toggle.addEventListener("click", () => {
        const shouldShowPassword = passwordInput.type === "password";
        passwordInput.type = shouldShowPassword ? "text" : "password";
        toggle.setAttribute("aria-pressed", String(shouldShowPassword));
        toggle.setAttribute("aria-label", shouldShowPassword
            ? passwordToggleScript?.dataset.passwordHideLabel ?? "Hide password"
            : passwordToggleScript?.dataset.passwordShowLabel ?? "Show password");
        toggle.textContent = shouldShowPassword
            ? passwordToggleScript?.dataset.passwordHide ?? "Hide"
            : passwordToggleScript?.dataset.passwordShow ?? "Show";
    });
});

const appSidebar = document.getElementById("app-sidebar");
const appShell = document.querySelector(".app-shell");
if (appSidebar instanceof HTMLElement) {
    const drawerQuery = window.matchMedia("(max-width: 991.98px)");
    const isRtl = document.documentElement.dir === "rtl";
    const expandedStorageKey = "nourerp.sidebar.expanded";

    // Mobile / tablet offcanvas state synchronization
    const offcanvasToggle = document.querySelector('[data-bs-toggle="offcanvas"][data-bs-target="#app-sidebar"]');
    if (offcanvasToggle instanceof HTMLElement) {
        const setExpanded = (value) => offcanvasToggle.setAttribute("aria-expanded", String(value));

        setExpanded(false);
        appSidebar.addEventListener("show.bs.offcanvas", () => setExpanded(true));
        appSidebar.addEventListener("hide.bs.offcanvas", () => setExpanded(false));
        appSidebar.addEventListener("hidden.bs.offcanvas", () => {
            setExpanded(false);
            if (drawerQuery.matches) {
                offcanvasToggle.focus();
            }
        });
    }

    // Desktop collapsible rail + Bootstrap tooltips when collapsed
    const collapseToggle = document.querySelector("[data-sidebar-collapse-toggle]");
    const tooltipTargets = Array.from(appSidebar.querySelectorAll('[data-sidebar-tooltip="true"]'));
    const tooltipInstances = [];

    if (typeof bootstrap !== "undefined" && typeof bootstrap.Tooltip === "function") {
        tooltipTargets.forEach((el) => {
            const instance = new bootstrap.Tooltip(el, {
                placement: isRtl ? "left" : "right",
                trigger: "hover focus",
                boundary: "viewport",
                container: "body"
            });
            instance.disable();
            tooltipInstances.push(instance);
        });
    }

    const hideTooltips = () => {
        tooltipInstances.forEach((instance) => instance.hide());
    };

    const syncTooltips = () => {
        const shouldEnable = !drawerQuery.matches
            && appShell instanceof HTMLElement
            && appShell.classList.contains("is-sidebar-collapsed");
        tooltipInstances.forEach((instance) => {
            if (shouldEnable) {
                instance.enable();
            } else {
                instance.hide();
                instance.disable();
            }
        });
    };

    const syncCollapseButton = () => {
        if (!(collapseToggle instanceof HTMLButtonElement) || !(appShell instanceof HTMLElement)) {
            return;
        }
        const isCollapsed = appShell.classList.contains("is-sidebar-collapsed");
        collapseToggle.setAttribute("aria-expanded", String(!isCollapsed));
        const label = isCollapsed
            ? collapseToggle.dataset.expandLabel
            : collapseToggle.dataset.collapseLabel;
        if (label) {
            collapseToggle.setAttribute("aria-label", label);
        }
    };

    const expandDesktopSidebar = () => {
        if (drawerQuery.matches || !(appShell instanceof HTMLElement)) {
            return false;
        }
        if (!appShell.classList.contains("is-sidebar-collapsed")) {
            return false;
        }
        hideTooltips();
        appShell.classList.remove("is-sidebar-collapsed");
        syncCollapseButton();
        syncTooltips();
        return true;
    };

    if (collapseToggle instanceof HTMLButtonElement && appShell instanceof HTMLElement) {
        syncCollapseButton();
        syncTooltips();

        collapseToggle.addEventListener("click", () => {
            if (drawerQuery.matches) {
                return;
            }
            hideTooltips();
            appShell.classList.toggle("is-sidebar-collapsed");
            syncCollapseButton();
            syncTooltips();
        });

        appSidebar.addEventListener("keydown", (event) => {
            if (event.key === "Escape") {
                hideTooltips();
            }
        });

        drawerQuery.addEventListener("change", (event) => {
            if (!event.matches && typeof bootstrap !== "undefined" && typeof bootstrap.Offcanvas === "function") {
                const offcanvasInstance = bootstrap.Offcanvas.getInstance(appSidebar);
                if (offcanvasInstance) {
                    offcanvasInstance.hide();
                }
            }
            syncTooltips();
        });
    }

    // ------------------------------------------------------------------
    // Collapsible module groups with safe sessionStorage persistence
    // ------------------------------------------------------------------
    const moduleElements = Array.from(appSidebar.querySelectorAll("[data-nav-module]"));

    const readExpandedSet = () => {
        try {
            const raw = window.sessionStorage.getItem(expandedStorageKey);
            if (!raw) {
                return new Set();
            }
            const parsed = JSON.parse(raw);
            return Array.isArray(parsed) ? new Set(parsed.filter((k) => typeof k === "string")) : new Set();
        } catch {
            return new Set();
        }
    };

    const writeExpandedSet = (expandedSet) => {
        try {
            window.sessionStorage.setItem(expandedStorageKey, JSON.stringify(Array.from(expandedSet)));
        } catch {
            // Ignore storage quota or privacy-mode errors gracefully
        }
    };

    const setModuleExpanded = (moduleEl, expanded) => {
        const toggleBtn = moduleEl.querySelector("[data-nav-group-toggle]");
        const panelEl = moduleEl.querySelector("[data-nav-group-panel]");
        moduleEl.classList.toggle("is-expanded", expanded);
        if (toggleBtn instanceof HTMLButtonElement) {
            toggleBtn.setAttribute("aria-expanded", String(expanded));
            const label = expanded ? toggleBtn.dataset.collapseLabel : toggleBtn.dataset.expandLabel;
            if (label) {
                toggleBtn.setAttribute("aria-label", label);
            }
        }
        if (panelEl instanceof HTMLElement) {
            panelEl.hidden = !expanded;
        }
    };

    if (moduleElements.length > 0) {
        const savedExpanded = readExpandedSet();
        let hasCurrentModule = false;

        moduleElements.forEach((moduleEl) => {
            const key = moduleEl.getAttribute("data-nav-module") ?? "";
            const isCurrent = moduleEl.getAttribute("data-is-current") === "true";
            if (isCurrent) {
                hasCurrentModule = true;
                setModuleExpanded(moduleEl, true);
                savedExpanded.add(key);
            } else if (savedExpanded.has(key)) {
                setModuleExpanded(moduleEl, true);
            } else {
                setModuleExpanded(moduleEl, false);
            }
        });

        if (hasCurrentModule) {
            writeExpandedSet(savedExpanded);
        }

        moduleElements.forEach((moduleEl) => {
            const key = moduleEl.getAttribute("data-nav-module") ?? "";
            const toggleBtn = moduleEl.querySelector("[data-nav-group-toggle]");
            if (!(toggleBtn instanceof HTMLButtonElement)) {
                return;
            }

            toggleBtn.addEventListener("click", () => {
                // In collapsed desktop rail mode, expand the rail and open this module
                if (expandDesktopSidebar()) {
                    setModuleExpanded(moduleEl, true);
                    savedExpanded.add(key);
                    writeExpandedSet(savedExpanded);
                    return;
                }

                const nextExpanded = !moduleEl.classList.contains("is-expanded");
                setModuleExpanded(moduleEl, nextExpanded);
                if (nextExpanded) {
                    savedExpanded.add(key);
                } else {
                    savedExpanded.delete(key);
                }
                writeExpandedSet(savedExpanded);
            });
        });
    }

    // ------------------------------------------------------------------
    // Bilingual (EN / AR) Sidebar Search built from authorized DOM nodes
    // ------------------------------------------------------------------
    const searchRoot = appSidebar.querySelector("[data-sidebar-search-root]");
    const searchInput = appSidebar.querySelector("[data-sidebar-search-input]");
    const searchField = appSidebar.querySelector(".app-sidebar-search-field");
    const searchClearBtn = appSidebar.querySelector("[data-sidebar-search-clear]");
    const searchRailBtn = appSidebar.querySelector("[data-sidebar-search-trigger]");
    const searchStatus = appSidebar.querySelector("[data-sidebar-search-status]");
    const searchPanel = appSidebar.querySelector("[data-sidebar-search-panel]");
    const searchList = appSidebar.querySelector("[data-sidebar-search-list]");
    const searchEmpty = appSidebar.querySelector("[data-sidebar-search-empty]");
    const navTree = appSidebar.querySelector("[data-sidebar-nav-tree]");

    if (searchRoot instanceof HTMLElement
        && searchInput instanceof HTMLInputElement
        && searchPanel instanceof HTMLElement
        && searchList instanceof HTMLUListElement
        && searchEmpty instanceof HTMLElement
        && navTree instanceof HTMLElement) {

        const normalizeWithMap = (value) => {
            let normalized = "";
            const indexMap = [];
            let previousWasSpace = true;

            for (let i = 0; i < value.length; i += 1) {
                const ch = value[i];
                const code = ch.charCodeAt(0);

                // Skip Arabic diacritics (harakat/tashkeel), superscript alef, and tatweel
                if ((code >= 0x064B && code <= 0x065F) || code === 0x0670 || code === 0x0640) {
                    continue;
                }

                if (/\s/.test(ch)) {
                    if (!previousWasSpace) {
                        normalized += " ";
                        indexMap.push(i);
                        previousWasSpace = true;
                    }
                    continue;
                }

                let mapped = ch;
                if (ch === "أ" || ch === "إ" || ch === "آ" || ch === "ٱ") {
                    mapped = "ا";
                } else if (ch === "ى") {
                    mapped = "ي";
                } else if (ch === "ة") {
                    mapped = "ه";
                } else if (ch === "ؤ") {
                    mapped = "و";
                } else if (ch === "ئ") {
                    mapped = "ي";
                } else {
                    mapped = ch.toLowerCase();
                }

                normalized += mapped;
                indexMap.push(i);
                previousWasSpace = false;
            }

            if (normalized.endsWith(" ")) {
                normalized = normalized.slice(0, -1);
                indexMap.pop();
            }

            return { text: normalized, map: indexMap };
        };

        const normalizeSearch = (value) => normalizeWithMap(String(value ?? "")).text;

        const appendHighlightedText = (container, text, tokens) => {
            if (!text || tokens.length === 0) {
                container.appendChild(document.createTextNode(text));
                return;
            }

            const { text: norm, map } = normalizeWithMap(text);
            const ranges = [];

            tokens.forEach((token) => {
                if (!token) {
                    return;
                }
                let startIndex = 0;
                while (startIndex <= norm.length - token.length) {
                    const hit = norm.indexOf(token, startIndex);
                    if (hit === -1) {
                        break;
                    }
                    const origStart = map[hit];
                    const lastNormIdx = hit + token.length - 1;
                    const origEnd = map[lastNormIdx] + 1;
                    ranges.push([origStart, origEnd]);
                    startIndex = hit + token.length;
                }
            });

            if (ranges.length === 0) {
                container.appendChild(document.createTextNode(text));
                return;
            }

            ranges.sort((a, b) => a[0] - b[0] || b[1] - a[1]);
            const merged = [ranges[0]];
            for (let i = 1; i < ranges.length; i += 1) {
                const prev = merged[merged.length - 1];
                const curr = ranges[i];
                if (curr[0] <= prev[1]) {
                    prev[1] = Math.max(prev[1], curr[1]);
                } else {
                    merged.push(curr);
                }
            }

            let cursor = 0;
            merged.forEach(([start, end]) => {
                if (start > cursor) {
                    container.appendChild(document.createTextNode(text.slice(cursor, start)));
                }
                const mark = document.createElement("mark");
                mark.className = "app-search-mark";
                mark.textContent = text.slice(start, end);
                container.appendChild(mark);
                cursor = end;
            });

            if (cursor < text.length) {
                container.appendChild(document.createTextNode(text.slice(cursor)));
            }
        };

        // Build index exclusively from already-authorized rendered links
        const searchIndex = Array.from(navTree.querySelectorAll("[data-nav-search-item]")).map((linkEl, order) => {
            const href = linkEl.getAttribute("href") ?? "#";
            const itemLabel = linkEl.dataset.itemLabel ?? linkEl.textContent?.trim() ?? "";
            const moduleLabel = linkEl.dataset.moduleLabel ?? "";
            const sectionLabel = linkEl.dataset.sectionLabel ?? "";
            const iconSvg = linkEl.querySelector(".app-nav-icon svg");
            const normEn = normalizeSearch(linkEl.dataset.searchEn ?? "");
            const normAr = normalizeSearch(linkEl.dataset.searchAr ?? "");
            const normDisplay = normalizeSearch(itemLabel);
            const haystack = normalizeSearch([
                linkEl.dataset.searchEn ?? "",
                linkEl.dataset.searchAr ?? "",
                linkEl.dataset.moduleEn ?? "",
                linkEl.dataset.moduleAr ?? "",
                linkEl.dataset.sectionEn ?? "",
                linkEl.dataset.sectionAr ?? "",
                itemLabel,
                moduleLabel,
                sectionLabel
            ].join(" "));

            return {
                href,
                itemLabel,
                moduleLabel,
                sectionLabel,
                iconSvg,
                normEn,
                normAr,
                normDisplay,
                haystack,
                order,
                isDirect: linkEl.dataset.groupKey === "main"
            };
        });

        const resultsCountTemplate = searchRoot.dataset.resultsCountTemplate ?? "{0}";
        const noResultsText = searchRoot.dataset.noResultsText ?? "No matching screens found";
        let activeResultIndex = -1;

        const getResultLinks = () => Array.from(searchList.querySelectorAll(".app-search-result-link"));

        const setFocusedResult = (index) => {
            const links = getResultLinks();
            if (links.length === 0) {
                activeResultIndex = -1;
                searchInput.removeAttribute("aria-activedescendant");
                return;
            }

            const bounded = ((index % links.length) + links.length) % links.length;
            activeResultIndex = bounded;

            links.forEach((link, idx) => {
                const isFocused = idx === bounded;
                link.classList.toggle("is-focused", isFocused);
                link.setAttribute("aria-selected", String(isFocused));
                if (isFocused) {
                    searchInput.setAttribute("aria-activedescendant", link.id);
                    link.scrollIntoView({ block: "nearest" });
                }
            });
        };

        const announceStatus = (message) => {
            if (searchStatus instanceof HTMLElement) {
                searchStatus.textContent = message;
            }
        };

        const closeSearch = () => {
            searchPanel.hidden = true;
            navTree.hidden = false;
            searchInput.setAttribute("aria-expanded", "false");
            searchInput.removeAttribute("aria-activedescendant");
            searchList.textContent = "";
            searchEmpty.hidden = true;
            activeResultIndex = -1;
            announceStatus("");
        };

        const renderSearch = () => {
            const rawQuery = searchInput.value;
            const hasValue = rawQuery.trim().length > 0;

            if (searchField instanceof HTMLElement) {
                searchField.classList.toggle("has-value", hasValue);
            }
            if (searchClearBtn instanceof HTMLButtonElement) {
                searchClearBtn.hidden = !hasValue;
            }

            if (!hasValue) {
                closeSearch();
                return;
            }

            const normalizedQuery = normalizeSearch(rawQuery);
            const tokens = normalizedQuery.split(" ").filter(Boolean);
            const matches = searchIndex
                .filter((entry) => tokens.every((token) => entry.haystack.includes(token)))
                .map((entry) => {
                    let rank = 3;
                    if (entry.normDisplay === normalizedQuery || entry.normEn === normalizedQuery || entry.normAr === normalizedQuery) {
                        rank = 0;
                    } else if (
                        entry.normDisplay.startsWith(normalizedQuery)
                        || entry.normEn.startsWith(normalizedQuery)
                        || entry.normAr.startsWith(normalizedQuery)
                    ) {
                        rank = 1;
                    } else if (
                        tokens.every((token) => entry.normEn.includes(token))
                        || tokens.every((token) => entry.normAr.includes(token))
                    ) {
                        rank = 2;
                    }
                    return { entry, rank };
                })
                .sort((a, b) => a.rank - b.rank || a.entry.order - b.entry.order)
                .map((item) => item.entry);

            navTree.hidden = true;
            searchPanel.hidden = false;
            searchInput.setAttribute("aria-expanded", "true");
            searchList.textContent = "";
            activeResultIndex = -1;
            searchInput.removeAttribute("aria-activedescendant");

            if (matches.length === 0) {
                searchEmpty.hidden = false;
                announceStatus(noResultsText);
                return;
            }

            searchEmpty.hidden = true;
            const fragment = document.createDocumentFragment();

            matches.forEach((entry, idx) => {
                const li = document.createElement("li");
                li.setAttribute("role", "none");

                const a = document.createElement("a");
                a.href = entry.href;
                a.id = `app-search-result-${idx}`;
                a.className = "app-search-result-link";
                a.setAttribute("role", "option");
                a.setAttribute("aria-selected", "false");

                const iconWrap = document.createElement("span");
                iconWrap.className = "app-search-result-icon";
                iconWrap.setAttribute("aria-hidden", "true");
                if (entry.iconSvg) {
                    iconWrap.appendChild(entry.iconSvg.cloneNode(true));
                }
                a.appendChild(iconWrap);

                const body = document.createElement("span");
                body.className = "app-search-result-body";

                const titleEl = document.createElement("span");
                titleEl.className = "app-search-result-title";
                appendHighlightedText(titleEl, entry.itemLabel, tokens);
                body.appendChild(titleEl);

                if (!entry.isDirect && entry.moduleLabel) {
                    const metaText = entry.sectionLabel
                        ? `${entry.moduleLabel} · ${entry.sectionLabel}`
                        : entry.moduleLabel;
                    const metaEl = document.createElement("span");
                    metaEl.className = "app-search-result-meta";
                    appendHighlightedText(metaEl, metaText, tokens);
                    body.appendChild(metaEl);
                }

                a.appendChild(body);
                li.appendChild(a);
                fragment.appendChild(li);
            });

            searchList.appendChild(fragment);
            announceStatus(resultsCountTemplate.replace("{0}", String(matches.length)));
        };

        const clearAndFocus = () => {
            searchInput.value = "";
            renderSearch();
            searchInput.focus();
        };

        const focusSidebarSearch = () => {
            if (drawerQuery.matches && typeof bootstrap !== "undefined" && typeof bootstrap.Offcanvas === "function") {
                const instance = bootstrap.Offcanvas.getOrCreateInstance(appSidebar);
                const onShown = () => {
                    appSidebar.removeEventListener("shown.bs.offcanvas", onShown);
                    searchInput.focus();
                    searchInput.select();
                };
                appSidebar.addEventListener("shown.bs.offcanvas", onShown);
                instance.show();
                return;
            }

            expandDesktopSidebar();
            searchInput.focus();
            searchInput.select();
        };

        searchInput.addEventListener("input", renderSearch);

        searchInput.addEventListener("keydown", (event) => {
            if (event.key === "ArrowDown") {
                if (!searchPanel.hidden && getResultLinks().length > 0) {
                    event.preventDefault();
                    setFocusedResult(activeResultIndex + 1);
                }
            } else if (event.key === "ArrowUp") {
                if (!searchPanel.hidden && getResultLinks().length > 0) {
                    event.preventDefault();
                    setFocusedResult(activeResultIndex <= 0 ? getResultLinks().length - 1 : activeResultIndex - 1);
                }
            } else if (event.key === "Enter") {
                if (!searchPanel.hidden) {
                    const links = getResultLinks();
                    if (links.length > 0) {
                        event.preventDefault();
                        const target = activeResultIndex >= 0 ? links[activeResultIndex] : links[0];
                        target.click();
                    }
                }
            } else if (event.key === "Escape") {
                if (searchInput.value.length > 0) {
                    event.preventDefault();
                    event.stopPropagation();
                    searchInput.value = "";
                    renderSearch();
                } else {
                    searchInput.blur();
                }
            }
        });

        if (searchClearBtn instanceof HTMLButtonElement) {
            searchClearBtn.addEventListener("click", clearAndFocus);
        }

        if (searchRailBtn instanceof HTMLButtonElement) {
            searchRailBtn.addEventListener("click", () => {
                expandDesktopSidebar();
                searchInput.focus();
            });
        }

        // Non-intrusive global shortcuts: Ctrl+K / Cmd+K, or '/' outside form inputs
        document.addEventListener("keydown", (event) => {
            const isCmdOrCtrlK = (event.ctrlKey || event.metaKey)
                && !event.altKey
                && !event.shiftKey
                && event.key.toLowerCase() === "k";

            if (isCmdOrCtrlK) {
                event.preventDefault();
                focusSidebarSearch();
                return;
            }

            if (event.key === "/"
                && !event.ctrlKey
                && !event.metaKey
                && !event.altKey) {
                const active = document.activeElement;
                const isEditable = active instanceof HTMLElement && (
                    active.tagName === "INPUT"
                    || active.tagName === "TEXTAREA"
                    || active.tagName === "SELECT"
                    || active.isContentEditable
                );
                if (!isEditable) {
                    event.preventDefault();
                    focusSidebarSearch();
                }
            }
        });
    }
}

document.querySelectorAll("[data-skip-link]").forEach((link) => {
    link.addEventListener("click", (event) => {
        const href = link.getAttribute("href");
        if (!href || !href.startsWith("#")) {
            return;
        }

        const target = document.querySelector(href);
        if (!(target instanceof HTMLElement)) {
            return;
        }

        event.preventDefault();
        target.focus({ preventScroll: true });
        target.scrollIntoView({ block: "start" });
    });
});

// Global searchable dropdowns powered by Tom Select
(function () {
    if (typeof window.TomSelect !== "function") {
        return;
    }

    const searchPlaceholder = passwordToggleScript?.dataset.selectSearchPlaceholder ?? "Search...";
    const noResultsText = passwordToggleScript?.dataset.selectNoResults ?? "No results found";

    function shouldEnhance(select) {
        if (!(select instanceof HTMLSelectElement)) {
            return false;
        }
        if (!select.isConnected || select.tomselect || select.classList.contains("tomselected")) {
            return false;
        }
        if (select.hasAttribute("data-no-search") || select.dataset.noSearch === "true") {
            return false;
        }
        if (select.multiple || select.hasAttribute("data-erp-multiselect")) {
            return false;
        }
        if (select.closest("template")) {
            return false;
        }
        return true;
    }

    function syncWrapperSizeClasses(select, wrapper) {
        if (!wrapper) {
            return;
        }
        if (select.classList.contains("form-select-sm")) {
            wrapper.classList.add("form-select-sm", "ts-sm");
        }
        if (select.classList.contains("form-select-lg")) {
            wrapper.classList.add("form-select-lg", "ts-lg");
        }
        if (select.classList.contains("w-auto")) {
            wrapper.classList.add("ts-w-auto");
        }
        if (select.classList.contains("is-invalid")) {
            wrapper.classList.add("is-invalid");
        }
        if (select.classList.contains("is-valid")) {
            wrapper.classList.add("is-valid");
        }
        if (select.classList.contains("d-none")) {
            wrapper.classList.add("d-none");
        }
    }

    function enhanceSelect(select) {
        if (!shouldEnhance(select)) {
            return null;
        }

        const inModal = Boolean(select.closest(".modal"));
        const emptyOpt = Array.from(select.options).find((o) => o.value === "");
        const placeholder = select.getAttribute("data-placeholder")
            || select.getAttribute("placeholder")
            || (emptyOpt ? emptyOpt.text.trim() : "")
            || searchPlaceholder;

        const instance = new window.TomSelect(select, {
            plugins: ["dropdown_input"],
            create: false,
            allowEmptyOption: true,
            maxOptions: null,
            closeAfterSelect: true,
            hideSelected: false,
            dropdownParent: inModal ? undefined : "body",
            placeholder: placeholder,
            sortField: { field: "$order" },
            render: {
                no_results: function (_data, escape) {
                    return `<div class="no-results">${escape(noResultsText)}</div>`;
                }
            },
            onChange: function () {
                if (typeof window.jQuery === "function") {
                    const $el = window.jQuery(select);
                    if ($el.data("validator") || select.form && window.jQuery(select.form).data("validator")) {
                        $el.valid();
                    }
                }
            }
        });

        if (instance.control_input instanceof HTMLInputElement) {
            instance.control_input.setAttribute("placeholder", searchPlaceholder);
        }

        syncWrapperSizeClasses(select, instance.wrapper);

        // Keep disabled state in sync if scripts toggle select.disabled directly
        const stateObserver = new MutationObserver(() => {
            if (!select.tomselect) {
                stateObserver.disconnect();
                return;
            }
            if (select.disabled && !instance.isDisabled) {
                instance.disable();
            } else if (!select.disabled && instance.isDisabled) {
                instance.enable();
            }
            instance.wrapper.classList.toggle("is-invalid", select.classList.contains("is-invalid"));
            instance.wrapper.classList.toggle("is-valid", select.classList.contains("is-valid"));
            instance.wrapper.classList.toggle("d-none", select.classList.contains("d-none"));
        });
        stateObserver.observe(select, { attributes: true, attributeFilter: ["disabled", "class"] });

        return instance;
    }

    function enhanceAll(root) {
        const scope = root && typeof root.querySelectorAll === "function" ? root : document;
        scope.querySelectorAll("select").forEach(enhanceSelect);
    }

    function refreshSelect(select) {
        if (!(select instanceof HTMLSelectElement)) {
            return;
        }
        if (select.tomselect) {
            select.tomselect.sync();
            syncWrapperSizeClasses(select, select.tomselect.wrapper);
        } else {
            enhanceSelect(select);
        }
    }

    // Handle native form resets cleanly
    document.addEventListener("reset", (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) {
            return;
        }
        setTimeout(() => {
            form.querySelectorAll("select.tomselected").forEach((select) => {
                if (select.tomselect) {
                    select.tomselect.setValue(select.value, true);
                }
            });
        }, 0);
    });

    // Enhance existing selects once DOM is ready
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", () => enhanceAll(document));
    } else {
        enhanceAll(document);
    }

    // Automatically enhance dynamically added selects (invoice lines, journal lines, etc.)
    const pendingRoots = new Set();
    let flushScheduled = false;

    const flushPending = () => {
        flushScheduled = false;
        const roots = Array.from(pendingRoots);
        pendingRoots.clear();
        roots.forEach((node) => {
            if (node instanceof HTMLSelectElement) {
                enhanceSelect(node);
            } else if (node instanceof Element) {
                enhanceAll(node);
            }
        });
    };

    const domObserver = new MutationObserver((mutations) => {
        for (const mutation of mutations) {
            for (const node of mutation.addedNodes) {
                if (!(node instanceof Element)) {
                    continue;
                }
                if (node.tagName === "SELECT" || node.querySelector("select")) {
                    pendingRoots.add(node);
                }
            }
        }
        if (pendingRoots.size > 0 && !flushScheduled) {
            flushScheduled = true;
            queueMicrotask(flushPending);
        }
    });

    if (document.body) {
        domObserver.observe(document.body, { childList: true, subtree: true });
    } else {
        document.addEventListener("DOMContentLoaded", () => {
            domObserver.observe(document.body, { childList: true, subtree: true });
        });
    }

    window.erpSearchableSelect = {
        init: enhanceSelect,
        initAll: enhanceAll,
        refresh: refreshSelect
    };
})();

// ======================================================================
// Global Styled Confirmation Modal (replaces native window.confirm)
// ======================================================================
(() => {
    const scriptEl = passwordToggleScript || document.querySelector('script[src*="site.js"]');
    const defaults = {
        title: scriptEl?.dataset.confirmTitle || "Confirm Action",
        okText: scriptEl?.dataset.confirmOk || "Confirm",
        cancelText: scriptEl?.dataset.confirmCancel || "Cancel"
    };

    const icons = {
        primary: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3"/><line x1="12" y1="17" x2="12.01" y2="17"/></svg>',
        success: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"/><polyline points="22 4 12 14.01 9 11.01"/></svg>',
        danger: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/></svg>',
        warning: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9"/><line x1="12" y1="8" x2="12" y2="12"/><line x1="12" y1="16" x2="12.01" y2="16"/></svg>'
    };

    const buttonClasses = {
        primary: "btn btn-primary",
        success: "btn btn-success",
        danger: "btn btn-danger",
        warning: "btn btn-warning"
    };

    let modalEl = null;
    let bsModal = null;
    let iconEl = null;
    let titleEl = null;
    let messageEl = null;
    let okBtn = null;
    let cancelBtn = null;
    let activeResolve = null;
    let pendingResult = false;
    let lastTriggerEl = null;

    const ensureModal = () => {
        if (modalEl) {
            return true;
        }
        if (typeof bootstrap === "undefined" || typeof bootstrap.Modal !== "function") {
            return false;
        }

        modalEl = document.createElement("div");
        modalEl.className = "modal fade erp-confirm-modal";
        modalEl.id = "erpConfirmModal";
        modalEl.tabIndex = -1;
        modalEl.setAttribute("role", "alertdialog");
        modalEl.setAttribute("aria-modal", "true");
        modalEl.setAttribute("aria-labelledby", "erpConfirmModalTitle");
        modalEl.setAttribute("aria-describedby", "erpConfirmModalMessage");
        modalEl.setAttribute("data-variant", "primary");

        modalEl.innerHTML = [
            '<div class="modal-dialog modal-dialog-centered">',
            '  <div class="modal-content">',
            '    <div class="modal-body">',
            '      <div class="erp-confirm-icon" data-confirm-icon></div>',
            '      <h5 class="erp-confirm-title" id="erpConfirmModalTitle" data-confirm-title></h5>',
            '      <p class="erp-confirm-message" id="erpConfirmModalMessage" data-confirm-message></p>',
            '    </div>',
            '    <div class="modal-footer">',
            '      <button type="button" class="btn btn-primary" data-confirm-ok></button>',
            '      <button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal" data-confirm-cancel></button>',
            '    </div>',
            '  </div>',
            '</div>'
        ].join("");

        document.body.appendChild(modalEl);

        iconEl = modalEl.querySelector("[data-confirm-icon]");
        titleEl = modalEl.querySelector("[data-confirm-title]");
        messageEl = modalEl.querySelector("[data-confirm-message]");
        okBtn = modalEl.querySelector("[data-confirm-ok]");
        cancelBtn = modalEl.querySelector("[data-confirm-cancel]");

        bsModal = new bootstrap.Modal(modalEl, {
            backdrop: true,
            keyboard: true,
            focus: true
        });

        okBtn.addEventListener("click", () => {
            pendingResult = true;
            bsModal.hide();
        });

        modalEl.addEventListener("shown.bs.modal", () => {
            // Ensure stacked backdrop sits cleanly above any underlying Bootstrap modal
            const backdrops = document.querySelectorAll(".modal-backdrop");
            if (backdrops.length > 1) {
                backdrops[backdrops.length - 1].classList.add("erp-confirm-backdrop");
            }
            if (okBtn instanceof HTMLButtonElement) {
                okBtn.focus();
            }
        });

        modalEl.addEventListener("hidden.bs.modal", () => {
            const resolve = activeResolve;
            const confirmed = pendingResult;
            const trigger = lastTriggerEl;

            activeResolve = null;
            pendingResult = false;
            lastTriggerEl = null;

            // Keep body scroll lock intact if another Bootstrap modal is still open underneath
            if (document.querySelector(".modal.show")) {
                document.body.classList.add("modal-open");
            }

            if (!confirmed && trigger instanceof HTMLElement && document.contains(trigger)) {
                trigger.focus();
            }

            if (typeof resolve === "function") {
                resolve(confirmed);
            }
        });

        return true;
    };

    const normalizeVariant = (variant) => {
        if (variant && Object.prototype.hasOwnProperty.call(icons, variant)) {
            return variant;
        }
        return "primary";
    };

    const inferVariantFromElement = (el) => {
        if (!(el instanceof Element)) {
            return "primary";
        }
        const explicit = el.getAttribute("data-confirm-variant");
        if (explicit) {
            return normalizeVariant(explicit);
        }
        const cls = el.classList;
        if (cls.contains("btn-danger") || cls.contains("btn-outline-danger")) {
            return "danger";
        }
        if (cls.contains("btn-success") || cls.contains("btn-outline-success")) {
            return "success";
        }
        if (cls.contains("btn-warning") || cls.contains("btn-outline-warning")) {
            return "warning";
        }
        return "primary";
    };

    const showConfirm = (options) => {
        const opts = typeof options === "string" ? { message: options } : (options || {});
        const message = opts.message || "";
        if (!message) {
            return Promise.resolve(true);
        }

        if (!ensureModal()) {
            return Promise.resolve(window.confirm(message));
        }

        if (activeResolve) {
            const prevResolve = activeResolve;
            activeResolve = null;
            prevResolve(false);
        }

        const variant = normalizeVariant(opts.variant);
        modalEl.setAttribute("data-variant", variant);
        iconEl.innerHTML = icons[variant];
        titleEl.textContent = opts.title || defaults.title;
        messageEl.textContent = message;
        okBtn.textContent = opts.okText || defaults.okText;
        okBtn.className = buttonClasses[variant];
        cancelBtn.textContent = opts.cancelText || defaults.cancelText;

        pendingResult = false;
        lastTriggerEl = opts.trigger instanceof HTMLElement ? opts.trigger : document.activeElement;

        return new Promise((resolve) => {
            activeResolve = resolve;
            bsModal.show();
        });
    };

    const submitFormConfirmed = (form, submitter) => {
        form.dataset.erpConfirmed = "true";
        if (typeof form.requestSubmit === "function") {
            if (submitter instanceof HTMLElement && form.contains(submitter)) {
                form.requestSubmit(submitter);
            } else {
                form.requestSubmit();
            }
        } else {
            form.submit();
        }
        delete form.dataset.erpConfirmed;
    };

    document.addEventListener("submit", (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) {
            return;
        }
        if (form.dataset.erpConfirmed === "true") {
            return;
        }

        const submitter = event.submitter instanceof HTMLElement ? event.submitter : null;
        const message = (submitter && submitter.getAttribute("data-confirm-message"))
            || form.getAttribute("data-confirm-message");

        if (!message) {
            return;
        }

        // Let HTML5 validation run first before prompting for confirmation
        if (!form.noValidate && !submitter?.hasAttribute("formnovalidate") && !form.checkValidity()) {
            return;
        }

        event.preventDefault();

        const title = (submitter && submitter.getAttribute("data-confirm-title"))
            || form.getAttribute("data-confirm-title")
            || defaults.title;
        const okText = (submitter && submitter.getAttribute("data-confirm-ok-text"))
            || form.getAttribute("data-confirm-ok-text")
            || defaults.okText;
        const cancelText = (submitter && submitter.getAttribute("data-confirm-cancel-text"))
            || form.getAttribute("data-confirm-cancel-text")
            || defaults.cancelText;
        const explicitVariant = (submitter && submitter.getAttribute("data-confirm-variant"))
            || form.getAttribute("data-confirm-variant");
        const variant = explicitVariant
            ? normalizeVariant(explicitVariant)
            : inferVariantFromElement(submitter || form.querySelector('button[type="submit"], input[type="submit"]'));

        showConfirm({
            message,
            title,
            variant,
            okText,
            cancelText,
            trigger: submitter || form
        }).then((confirmed) => {
            if (confirmed) {
                submitFormConfirmed(form, submitter);
            }
        });
    });

    document.addEventListener("click", (event) => {
        const link = event.target instanceof Element ? event.target.closest("a[data-confirm-message]") : null;
        if (!(link instanceof HTMLAnchorElement)) {
            return;
        }
        const message = link.getAttribute("data-confirm-message");
        if (!message) {
            return;
        }
        event.preventDefault();
        showConfirm({
            message,
            title: link.getAttribute("data-confirm-title") || defaults.title,
            variant: inferVariantFromElement(link),
            okText: link.getAttribute("data-confirm-ok-text") || defaults.okText,
            cancelText: link.getAttribute("data-confirm-cancel-text") || defaults.cancelText,
            trigger: link
        }).then((confirmed) => {
            if (confirmed && link.href) {
                window.location.href = link.href;
            }
        });
    });

    window.erpConfirm = showConfirm;
})();
