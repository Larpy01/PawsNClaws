(() => {
    const fields = "input, select, textarea";
    const feedback = new WeakMap();
    const firstInvalid = new WeakMap();
    let nextId = 0;

    function canValidate(field) {
        return field.matches?.(fields) && field.form && field.willValidate &&
            !field.closest("[hidden], [data-table-page-hidden]");
    }

    function validationMessage(field) {
        const { validity, dataset, value } = field;
        if (/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]/u.test(value)) {
            return "Remove unsupported control characters.";
        }
        if (validity.customError || validity.badInput) return field.validationMessage;
        const isChoice = field.type === "radio" || field.type === "checkbox";
        if (validity.valueMissing || (!isChoice && (field.required || dataset.valRequired) &&
            field.type !== "file" && !value.trim())) {
            return dataset.valRequired || (field instanceof HTMLSelectElement ? "Choose an option." :
                field.type === "checkbox" ? "Check this box to continue." :
                field.type === "radio" ? "Choose an option to continue." :
                field.type === "file" ? "Choose a file." : "Fill in this field.");
        }
        if (!value) return "";

        if (validity.typeMismatch && field.type === "email") return dataset.valEmail || "Enter a valid email address.";
        if (validity.patternMismatch) return dataset.validationPatternMessage || dataset.valRegex || "Use the requested format.";
        if (validity.rangeUnderflow) return dataset.validationRangeUnderflow || dataset.valRange || `Enter a value of at least ${field.min}.`;
        if (validity.rangeOverflow) return dataset.valRange || `Enter a value no greater than ${field.max}.`;
        if (validity.stepMismatch) return field.step === "1" ? "Enter a whole number." :
            field.step === "0.01" ? "Enter no more than two decimal places." : field.validationMessage;

        const maximum = field.getAttribute("maxlength") ?? dataset.valLengthMax ?? dataset.valMaxlengthMax;
        if (maximum !== undefined && maximum !== null && value.length > Number(maximum)) {
            return dataset.valLength || dataset.valMaxlength || `Enter no more than ${maximum} characters.`;
        }
        if (dataset.valRange && field.type === "number") {
            const number = field.valueAsNumber;
            if (number < Number(dataset.valRangeMin) || number > Number(dataset.valRangeMax)) {
                return dataset.valRange;
            }
        }
        if (validity.tooShort) return `Enter at least ${field.minLength} characters.`;
        if (dataset.valEqualtoOther) {
            const prefix = field.name.slice(0, field.name.lastIndexOf(".") + 1);
            const otherName = dataset.valEqualtoOther.replace(/^\*\./, prefix);
            const other = field.form.elements.namedItem(otherName);
            if (other && value !== other.value) return dataset.valEqualto || "The values must match.";
        }
        if (dataset.validationMatch && value !== field.form.elements.namedItem(dataset.validationMatch)?.value) {
            return "The values must match.";
        }
        if (field.type === "file") {
            const maximumFiles = Number(dataset.validationMaxFiles);
            if (maximumFiles > 0 && field.files.length > maximumFiles) return `Choose no more than ${maximumFiles} files.`;
            const formats = field.accept.split(",").map(format => format.trim().toLowerCase()).filter(Boolean);
            if (formats.length && [...field.files].some(file =>
                !formats.some(format => format.startsWith(".") ? file.name.toLowerCase().endsWith(format) :
                    format.endsWith("/*") ? file.type.startsWith(format.slice(0, -1)) :
                    file.type === format || (!file.type && file.name.toLowerCase().endsWith("." + format.split("/").at(-1)))))) {
                return "Choose a file in an accepted format.";
            }
        }
        return validity.valid ? "" : field.validationMessage;
    }

    function showError(field, message) {
        let error = feedback.get(field);
        if (message && !error) {
            error = document.createElement("span");
            error.id = `inline-field-error-${++nextId}`;
            error.className = "inline-field-error";
            error.setAttribute("aria-live", "polite");
            const wrapper = field.closest("label, .input-group") ?? field;
            wrapper.after(error);
            feedback.set(field, error);
            const describedBy = field.getAttribute("aria-describedby");
            field.setAttribute("aria-describedby", describedBy ? `${describedBy} ${error.id}` : error.id);
        }
        if (error) {
            error.hidden = !message;
            if (error.textContent !== message) error.textContent = message;
            field.toggleAttribute("data-inline-invalid", Boolean(message));
            if (message) field.setAttribute("aria-invalid", "true");
            else if (!field.classList.contains("input-validation-error")) field.removeAttribute("aria-invalid");
        }
    }

    document.addEventListener("focusout", event => {
        const field = event.target;
        if (!canValidate(field) || field.type === "radio") return;
        if (field.id && event.relatedTarget?.dataset?.validatesField === field.id) return;
        showError(field, validationMessage(field));
    });
    for (const type of ["input", "change"]) {
        document.addEventListener(type, event => {
            const field = event.target;
            if (canValidate(field) && feedback.has(field)) showError(field, validationMessage(field));
            if (field.type === "radio" && field.form) {
                for (const option of field.form.elements) {
                    if (option.type === "radio" && option.name === field.name && feedback.has(option)) {
                        showError(option, validationMessage(option));
                    }
                }
            }
        });
    }

    document.addEventListener("invalid", event => {
        const field = event.target;
        if (!canValidate(field)) return;
        event.preventDefault();
        const form = field.form;
        const first = firstInvalid.get(form);
        if (field.type !== "radio" || field.name !== first?.name) showError(field, validationMessage(field));
        if (first) return;
        firstInvalid.set(form, field);
        queueMicrotask(() => {
            firstInvalid.delete(form);
            field.focus();
        });
    }, true);

    document.addEventListener("submit", event => {
        if (event.submitter?.formNoValidate || !(event.target instanceof HTMLFormElement)) return;
        let first;
        const radioGroups = new Set();
        for (const field of event.target.elements) {
            if (!canValidate(field) || (field.type === "radio" && radioGroups.has(field.name))) continue;
            if (field.type === "radio") radioGroups.add(field.name);
            const message = validationMessage(field);
            showError(field, message);
            if (message) first ??= field;
        }
        if (first) {
            event.preventDefault();
            event.stopImmediatePropagation();
            first.focus();
        }
    }, true);
})();
