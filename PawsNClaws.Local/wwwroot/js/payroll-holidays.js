(() => {
    const form = document.getElementById("payroll-form");
    if (!form) return;

    // National dates in Proclamations 1006 (s. 2025) and 1427 (s. 2026).
    // Separate proclamations and individual work schedules remain manual.
    const calendar = {
        "2026": {
            regular: ["01-01", "04-02", "04-03", "04-09", "05-01", "06-12", "08-31", "11-30", "12-25", "12-30"],
            special: ["02-17", "04-04", "08-21", "11-01", "11-02", "12-08", "12-24", "12-31"]
        },
        "2027": {
            regular: ["01-01", "03-25", "03-26", "04-09", "05-01", "06-12", "08-30", "11-30", "12-25", "12-30"],
            special: ["02-06", "03-27", "08-21", "11-01", "11-02", "12-08", "12-24", "12-31"]
        }
    };

    function update(row) {
        const date = row.querySelector("input[type='date']").value;
        const dates = calendar[date.slice(0, 4)];
        const day = date.slice(5);
        const regular = dates?.regular.includes(day);
        const special = dates?.special.includes(day);
        const message = row.querySelector("[data-holiday-message]");
        const apply = row.querySelector("[data-apply-holiday]");
        apply.dataset.value = regular ? "4" : special ? "2" : "";
        apply.hidden = !apply.dataset.value;
        message.textContent = regular ? "Calendar suggestion: Regular holiday."
            : special ? "Calendar suggestion: Special non-working day." : "";
    }

    form.querySelectorAll("[data-premium-row]").forEach(update);
    form.addEventListener("input", event => {
        const row = event.target.closest("[data-premium-row]");
        if (row && event.target.matches("input[type='date']")) update(row);
    });
    form.addEventListener("click", event => {
        const apply = event.target.closest("[data-apply-holiday]");
        if (!apply?.dataset.value) return;
        const select = apply.closest("[data-premium-row]").querySelector("select");
        select.value = apply.dataset.value;
        select.dispatchEvent(new Event("input", { bubbles: true }));
        select.focus();
    });
})();
