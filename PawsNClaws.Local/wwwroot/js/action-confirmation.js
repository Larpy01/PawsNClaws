(() => {
    const dialog = document.getElementById("action-confirmation");
    const message = document.getElementById("action-confirmation-message");
    const accept = dialog.querySelector("[data-confirmation-accept]");
    const acceptLabel = dialog.querySelector("[data-confirmation-label]");
    const cancel = dialog.querySelector("[data-confirmation-cancel]");
    const typed = dialog.querySelector("[data-confirmation-typed]");
    const typedWord = dialog.querySelector("[data-confirmation-word]");
    const typedInput = typed.querySelector("input");
    let pending;
    let confirmedForm;

    if (typeof dialog.showModal !== "function") return;
    for (const field of document.querySelectorAll("[data-confirmation-fallback]")) field.hidden = true;

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || event.defaultPrevented || form === confirmedForm) return;

        const submitter = event.submitter;
        const danger = submitter?.matches(".btn-danger, .btn-outline-danger");
        const onlyAction = form.dataset.confirmOnlyAction;
        const selectedAction = onlyAction && form.elements.namedItem("Action")?.value === onlyAction;
        const wordSource = form.dataset.confirmWordSource;
        const selectedWord = wordSource && form.elements.namedItem(wordSource)?.selectedOptions?.[0]?.dataset.confirmWord;
        const word = submitter?.dataset.confirmWord ?? (!onlyAction || selectedAction ? selectedWord : undefined);
        const prompt = selectedAction ? form.dataset.confirmTypedPrompt
            : submitter?.dataset.confirm ?? form.dataset.confirm;
        if (!prompt && !danger && !word) return;

        event.preventDefault();
        if (dialog.open) return;

        const label = (submitter?.getAttribute("aria-label") || submitter?.textContent?.trim() ||
            submitter?.value || "this action").replace(/\s+/g, " ");
        message.textContent = prompt || `Do you want to continue with “${label}”?`;
        acceptLabel.textContent = submitter?.dataset.confirmAcceptLabel ?? form.dataset.confirmAcceptLabel ?? "Confirm";
        const confirmDanger = Boolean(danger || word) || form.hasAttribute("data-confirm-danger");
        accept.classList.toggle("btn-danger", confirmDanger);
        accept.classList.toggle("btn-primary", !confirmDanger);
        typed.hidden = !word;
        typedWord.textContent = word ?? "";
        typedInput.value = "";
        accept.disabled = Boolean(word);
        pending = { form, submitter, word };
        dialog.showModal();
        if (word) typedInput.focus();
    });

    typedInput.addEventListener("input", () => {
        accept.disabled = Boolean(pending?.word) && typedInput.value.trim() !== pending.word;
    });
    typedInput.addEventListener("keydown", event => {
        if (event.key !== "Enter") return;
        event.preventDefault();
        if (!accept.disabled) accept.click();
    });

    accept.addEventListener("click", () => {
        if (!pending) return;
        const { form, submitter, word } = pending;
        if (word) {
            const input = form.querySelector("[data-confirmation-value]");
            if (!input || typedInput.value.trim() !== word) return;
            input.value = word;
        }
        dialog.close();
        if (!form.isConnected || (submitter && (submitter.form !== form || submitter.disabled))) return;

        // Preserve the original button's name, value, and form overrides.
        confirmedForm = form;
        try {
            if (submitter) form.requestSubmit(submitter);
            else form.requestSubmit();
        } finally {
            confirmedForm = null;
        }
    });

    cancel.addEventListener("click", () => dialog.close());
    dialog.addEventListener("close", () => {
        if (!dialog.open) pending = null;
    });
})();
