document.querySelectorAll("[data-password-toggle]").forEach((toggle) => {
    const passwordInput = document.getElementById(toggle.getAttribute("aria-controls"));
    if (!(passwordInput instanceof HTMLInputElement)) {
        return;
    }

    toggle.addEventListener("click", () => {
        const shouldShowPassword = passwordInput.type === "password";
        passwordInput.type = shouldShowPassword ? "text" : "password";
        toggle.setAttribute("aria-pressed", String(shouldShowPassword));
        toggle.setAttribute("aria-label", shouldShowPassword ? "Hide password" : "Show password");
        toggle.textContent = shouldShowPassword ? "Hide" : "Show";
    });
});
