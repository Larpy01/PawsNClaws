(() => {
    const root = document.documentElement;
    const options = document.querySelectorAll("input[data-appearance]");
    const signInToggle = document.querySelector("[data-sign-in-theme-toggle]");

    function syncControls() {
        for (const option of options) {
            option.checked = option.value === root.dataset[option.dataset.appearance];
        }
        if (signInToggle) {
            const label = root.dataset.theme === "dark" ? "Switch to light mode" : "Switch to dark mode";
            signInToggle.setAttribute("aria-label", label);
            signInToggle.title = label;
        }
    }

    function savePreference(preference, value, cookieName) {
        root.dataset[preference] = value;
        if (preference === "theme") {
            root.dataset.bsTheme = value;
        }
        if (cookieName) {
            const secure = location.protocol === "https:" ? "; Secure" : "";
            document.cookie = `${cookieName}=${value}; Path=/; SameSite=Lax${secure}`;
        }
        syncControls();
    }

    for (const option of options) {
        option.addEventListener("change", () => {
            const preference = option.dataset.appearance;
            const scope = root.dataset.appearanceScope;
            savePreference(preference, option.value, scope ? `paws_${preference}_${scope}` : null);
        });
    }
    if (signInToggle) {
        signInToggle.addEventListener("click", () => {
            savePreference("theme", root.dataset.theme === "dark" ? "light" : "dark", "paws_sign_in_theme");
        });
        signInToggle.hidden = false;
    }
    syncControls();
})();
