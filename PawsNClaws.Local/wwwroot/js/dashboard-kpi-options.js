(() => {
    const dialog = document.querySelector("#dashboard-kpi-options");
    const cards = document.querySelector("[data-kpi-cards]");
    const opener = document.querySelector("[data-kpi-customize]");
    if (!dialog?.dataset.kpiAccount || !cards || !opener) return;

    const form = dialog.querySelector("[data-kpi-form]");
    const order = form.querySelector("[data-kpi-order]");
    const status = form.querySelector("[data-kpi-status]");
    const options = new Map(Array.from(order.children, row => [row.dataset.kpiOption, row]));
    const cardElements = new Map(Array.from(cards.children, card => [card.dataset.kpiChoice, card]));
    const defaults = Array.from(options.values()).filter(row => row.querySelector("input").checked)
        .map(row => row.dataset.kpiOption);
    const key = `paws-dashboard-kpis:${dialog.dataset.kpiAccount}`;
    let selected = defaults;

    try {
        const saved = JSON.parse(localStorage.getItem(key) ?? "null");
        if (Array.isArray(saved) && saved.length === defaults.length &&
            new Set(saved).size === defaults.length && saved.every(item => options.has(item))) selected = saved;
    } catch {
        // A missing browser preference leaves the standard dashboard cards visible.
    }

    function renderCards() {
        for (const [id, card] of cardElements) card.hidden = !selected.includes(id);
        for (const id of selected) cards.append(cardElements.get(id));
    }

    function updateMoveButtons() {
        const rows = Array.from(order.children);
        rows.forEach((row, index) => {
            row.querySelector("[data-kpi-move='up']").disabled = index === 0;
            row.querySelector("[data-kpi-move='down']").disabled = index === rows.length - 1;
        });
    }

    function restoreOptions() {
        for (const [id, row] of options) row.querySelector("input").checked = selected.includes(id);
        for (const id of [...selected, ...Array.from(options.keys()).filter(id => !selected.includes(id))]) {
            order.append(options.get(id));
        }
        status.textContent = "";
        updateMoveButtons();
    }

    order.addEventListener("click", event => {
        const button = event.target.closest("[data-kpi-move]");
        if (!button) return;
        const row = button.closest("[data-kpi-option]");
        const earlier = button.dataset.kpiMove === "up";
        const neighbor = earlier ? row.previousElementSibling : row.nextElementSibling;
        if (!neighbor) return;
        if (earlier) neighbor.before(row);
        else neighbor.after(row);
        updateMoveButtons();
        (button.disabled ? row.querySelector(`[data-kpi-move='${earlier ? "down" : "up"}']`) : button).focus();
    });
    form.addEventListener("submit", event => {
        event.preventDefault();
        const picked = Array.from(order.children).filter(row => row.querySelector("input").checked)
            .map(row => row.dataset.kpiOption);
        if (picked.length !== defaults.length) {
            status.textContent = "Select exactly four cards before saving.";
            return;
        }
        selected = picked;
        try {
            localStorage.setItem(key, JSON.stringify(selected));
        } catch {
            renderCards();
            status.textContent = "Cards updated for this page. This browser could not save the preference.";
            return;
        }
        renderCards();
        dialog.close();
    });
    dialog.addEventListener("close", restoreOptions);
    renderCards();
    restoreOptions();
    opener.hidden = false;
})();
