(() => {
    const form = document.getElementById("payroll-form");
    const cutoff = document.getElementById("Input_Cutoff");
    const month = document.getElementById("Input_Month");
    const daysWorked = document.getElementById("Input_DaysWorked");
    const daysAbsent = document.getElementById("Input_DaysAbsent");
    const overtime = document.getElementById("Input_OvertimeHours");
    const monthlySalary = document.getElementById("Input_MonthlyBasicSalary");
    const advance = document.getElementById("Input_CashAdvance");
    const advanceReference = document.getElementById("Input_AdvanceAuthorization");
    const shortage = document.getElementById("Input_Shortage");
    const actual = document.getElementById("Input_ActualShortage");
    const weekly = document.getElementById("Input_WeeklyWage");
    const other = document.getElementById("Input_OtherWeeklyLossDeductions");
    const shortageReference = document.getElementById("Input_ShortageReference");
    const reviewed = document.getElementById("Input_ShortageReviewed");
    const totals = form.querySelectorAll("[data-payroll-total]");
    const calculationStatus = document.getElementById("payroll-calculation-status");
    const calculationFields = [cutoff, month, daysWorked, daysAbsent, overtime, monthlySalary, advance, shortage];
    const premium = document.getElementById("payroll-premium-work");
    const premiumRows = premium.querySelector("[data-premium-rows]");
    const addPremium = premium.querySelector("[data-add-premium]");
    const premiumTemplate = premium.querySelector("[data-premium-template]");
    let timer;
    let pending;

    function updateValidation() {
        const [year, monthNumber] = month.value.split("-").map(Number);
        const cutoffDays = cutoff.value === "1" ? 15 : new Date(Date.UTC(year, monthNumber, 0)).getUTCDate() - 15;
        const attendanceExceedsCutoff = Number(daysWorked.value) + Number(daysAbsent.value) > cutoffDays;
        daysAbsent.setCustomValidity(attendanceExceedsCutoff
            ? "Days worked and days absent must fit within the selected cutoff." : "");
        const dates = new Set();
        const premiumCount = premiumRows.children.length;
        daysWorked.setCustomValidity(premiumCount > Number(daysWorked.value)
            ? "Include each holiday or rest day worked in the Days worked total." : "");
        for (const date of premiumRows.querySelectorAll('input[type="date"]')) {
            const dateCutoff = Number(date.value.slice(8)) <= 15 ? "1" : "2";
            const invalidDate = date.value && (date.value.slice(0, 7) !== month.value ||
                dateCutoff !== cutoff.value || dates.has(date.value));
            date.setCustomValidity(invalidDate ? "Enter a unique work date within this cutoff." : "");
            dates.add(date.value);
        }
        overtime.setCustomValidity(Number(overtime.value) > Math.max(0, Number(daysWorked.value) - premiumCount) * 16
            ? "Ordinary overtime hours must fit within the ordinary days worked." : "");
        advanceReference.required = Number(advance.value) > 0;
        const hasShortage = Number(shortage.value) > 0;
        shortageReference.required = hasShortage;
        reviewed.required = hasShortage;
        const limit = Math.floor(Math.round(Number(weekly.value) * 100) / 5) - Math.round(Number(other.value) * 100);
        const overLimit = Math.round(Number(shortage.value) * 100) > limit;
        shortage.setCustomValidity(hasShortage && (Number(shortage.value) > Number(actual.value) || overLimit)
            ? "A shortage deduction cannot exceed the documented loss or the available 20% weekly wage limit." : "");
    }

    async function calculate() {
        const request = new AbortController();
        pending = request;
        const amounts = new URLSearchParams();
        amounts.set("__RequestVerificationToken", form.elements.namedItem("__RequestVerificationToken").value);
        for (const field of calculationFields) {
            amounts.set(field.name, field.value || "0");
        }
        for (const field of premiumRows.querySelectorAll("input, select")) {
            amounts.set(field.name, field.value);
        }
        try {
            const response = await fetch(form.dataset.calculationUrl, {
                method: "POST", body: amounts, signal: request.signal, headers: { Accept: "application/json" }
            });
            if (!response.ok || !response.headers.get("Content-Type")?.includes("application/json"))
                throw new Error("Payroll calculation unavailable.");

            const values = await response.json();
            if (request.signal.aborted) return;
            for (const field of totals) field.value = values[field.dataset.payrollTotal];
            calculationStatus.textContent = "Amounts updated.";
        } catch {
            if (!request.signal.aborted)
                calculationStatus.textContent = "Use Calculate preview to check these amounts.";
        }
    }

    function refresh() {
        clearTimeout(timer);
        pending?.abort();
        for (const field of totals) field.value = "—";
        const fields = [...calculationFields, ...premiumRows.querySelectorAll("input, select")];
        if (fields.some(field => !field.validity.valid)) {
            calculationStatus.textContent = "Enter valid attendance, salary, and deduction amounts.";
            return;
        }
        calculationStatus.textContent = "Calculating…";
        timer = setTimeout(calculate, 250);
    }

    form.addEventListener("input", event => {
        updateValidation();
        if (calculationFields.includes(event.target) || [actual, weekly, other].includes(event.target) ||
            premiumRows.contains(event.target)) refresh();
    });
    addPremium.addEventListener("click", () => {
        premiumRows.insertAdjacentHTML("beforeend", premiumTemplate.innerHTML.replaceAll("TemplateIndex", premiumRows.children.length));
        premiumRows.lastElementChild.querySelector("input").focus();
        updateValidation();
        refresh();
    });
    premiumRows.addEventListener("click", event => {
        const button = event.target.closest("[data-remove-premium]");
        if (!button) return;
        button.closest("[data-premium-row]").remove();
        Array.from(premiumRows.children).forEach((row, index) => {
            for (const element of row.querySelectorAll("[name], [id], [for], [data-valmsg-for]")) {
                for (const attribute of ["name", "id", "for", "data-valmsg-for"]) {
                    const value = element.getAttribute(attribute);
                    if (!value) continue;
                    element.setAttribute(attribute, value.replace(/PremiumWork\[\d+\]/, `PremiumWork[${index}]`)
                        .replace(/PremiumWork_\d+__/, `PremiumWork_${index}__`));
                }
            }
        });
        addPremium.focus();
        updateValidation();
        refresh();
    });
    premium.addEventListener("invalid", () => { premium.open = true; }, true);
    const deductions = document.getElementById("payroll-deductions");
    deductions.addEventListener("invalid", () => { deductions.open = true; }, true);
    updateValidation();
    refresh();
})();
