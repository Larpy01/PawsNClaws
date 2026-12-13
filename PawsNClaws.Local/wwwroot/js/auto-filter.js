for (const form of document.querySelectorAll("[data-auto-filter]")) {
    const input = form.querySelector("[data-filter-input]");
    if (typeof form.requestSubmit !== "function" ||
        (input instanceof HTMLInputElement && input.type === "text")) continue;

    const hint = form.querySelector("[data-filter-hint]");
    form.querySelector("[data-filter-submit]").hidden = true;
    hint.hidden = false;
    input.setAttribute("aria-describedby", hint.id);

    const initialValue = input.value;
    let keyboardEditing = false;
    function applyFilter() {
        if (input.value !== initialValue && input.validity.valid) form.requestSubmit();
    }

    input.addEventListener("pointerdown", () => { keyboardEditing = false; });
    input.addEventListener("keydown", () => { keyboardEditing = true; });
    input.addEventListener("change", () => {
        if (!keyboardEditing) applyFilter();
    });
    // Native controls can emit several changes while the keyboard user edits a date or option.
    input.addEventListener("blur", () => {
        if (!keyboardEditing) return;
        keyboardEditing = false;
        applyFilter();
    });
}
