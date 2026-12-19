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
    if (collapseToggle instanceof HTMLButtonElement && appShell instanceof HTMLElement) {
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
            const shouldEnable = !drawerQuery.matches && appShell.classList.contains("is-sidebar-collapsed");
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
            const isCollapsed = appShell.classList.contains("is-sidebar-collapsed");
            collapseToggle.setAttribute("aria-expanded", String(!isCollapsed));
            const label = isCollapsed
                ? collapseToggle.dataset.expandLabel
                : collapseToggle.dataset.collapseLabel;
            if (label) {
                collapseToggle.setAttribute("aria-label", label);
            }
        };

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
