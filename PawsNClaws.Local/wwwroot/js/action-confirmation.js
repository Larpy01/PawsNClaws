(() => {
    const dialog = document.getElementById("action-confirmation");
    const message = document.getElementById("action-confirmation-message");
    const accept = dialog.querySelector("[data-confirmation-accept]");
    const cancel = dialog.querySelector("[data-confirmation-cancel]");
    let pending;
    let confirmedForm;

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || event.defaultPrevented || form === confirmedForm) return;

        const submitter = event.submitter;
        const danger = submitter?.matches(".btn-danger, .btn-outline-danger");
        const prompt = submitter?.dataset.confirm ?? form.dataset.confirm;
        if (!prompt && !danger) return;

        event.preventDefault();
        if (dialog.open) return;

        const label = (submitter?.getAttribute("aria-label") || submitter?.textContent?.trim() ||
            submitter?.value || "this action").replace(/\s+/g, " ");
        message.textContent = prompt || `Do you want to continue with “${label}”?`;
        const confirmDanger = Boolean(danger) || form.hasAttribute("data-confirm-danger");
        accept.classList.toggle("btn-danger", confirmDanger);
        accept.classList.toggle("btn-primary", !confirmDanger);
        pending = { form, submitter };
        dialog.showModal();
    });

    accept.addEventListener("click", () => {
        if (!pending) return;
        const { form, submitter } = pending;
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
