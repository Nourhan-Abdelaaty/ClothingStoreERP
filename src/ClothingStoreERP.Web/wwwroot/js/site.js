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
if (appSidebar instanceof HTMLElement) {
    const toggle = document.querySelector('[data-bs-toggle="offcanvas"][data-bs-target="#app-sidebar"]');
    if (toggle instanceof HTMLElement) {
        const drawerQuery = window.matchMedia("(max-width: 991.98px)");
        const setExpanded = (value) => toggle.setAttribute("aria-expanded", String(value));

        setExpanded(false);
        appSidebar.addEventListener("show.bs.offcanvas", () => setExpanded(true));
        appSidebar.addEventListener("hide.bs.offcanvas", () => setExpanded(false));
        appSidebar.addEventListener("hidden.bs.offcanvas", () => {
            setExpanded(false);
            if (drawerQuery.matches) {
                toggle.focus();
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
