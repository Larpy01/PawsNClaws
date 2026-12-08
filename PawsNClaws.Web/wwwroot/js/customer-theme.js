(() => {
    const key = "paws-customer-theme";
    const root = document.documentElement;
    const system = window.matchMedia("(prefers-color-scheme: dark)");
    try {
        const selected = localStorage.getItem(key);
        if (selected === "light" || selected === "dark") root.dataset.theme = selected;
    } catch {
        // The toggle still works for the current page if browser storage is blocked.
    }

    document.addEventListener("DOMContentLoaded", () => {
        const toggle = document.querySelector("[data-theme-toggle]");
        if (!toggle) return;
        const icon = toggle.querySelector("[data-theme-icon]");
        const isDark = () => root.dataset.theme === "dark" ||
            (root.dataset.theme !== "light" && system.matches);
        function update() {
            const dark = isDark();
            const label = dark ? "Switch to light mode" : "Switch to dark mode";
            icon.textContent = dark ? "☀" : "☾";
            toggle.setAttribute("aria-label", label);
            toggle.title = label;
        }
        toggle.addEventListener("click", () => {
            const theme = isDark() ? "light" : "dark";
            root.dataset.theme = theme;
            try { localStorage.setItem(key, theme); } catch { }
            update();
        });
        system.addEventListener("change", update);
        document.querySelector("[data-save-theme]")?.addEventListener("submit", () => {
            try { localStorage.removeItem(key); } catch { }
        });
        update();
        toggle.hidden = false;
    });
})();
