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
