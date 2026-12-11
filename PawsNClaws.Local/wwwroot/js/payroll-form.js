(() => {
    const form = document.getElementById("payroll-form");
    const cutoff = document.getElementById("Input_Cutoff");
    const month = document.getElementById("Input_Month");
    const daysWorked = document.getElementById("Input_DaysWorked");
    const daysAbsent = document.getElementById("Input_DaysAbsent");
    const overtime = document.getElementById("Input_OvertimeHours");
    const employee = form.querySelector("select[name='Input.EmployeeId']");
    const useEmployeeRecords = document.getElementById("Input_UseEmployeeRecords");
    const loadEmployeeInputs = form.querySelector("[data-load-employee-inputs]");
    const useManualInputs = form.querySelector("[data-manual-employee-inputs]");
    const employeeInputsStatus = form.querySelector("[data-employee-inputs-status]");
    const manualFigures = form.querySelector("[data-payroll-manual-figures]");
    const contributionNote = form.querySelector("[data-payroll-contribution-note]");
    let employeeRequest;
    let compensationReady = false;
    let attendanceReady = false;
    const automatic = () => useEmployeeRecords.value.toLowerCase() === "true";
    const advance = document.getElementById("Input_CashAdvance");
    const advanceReference = document.getElementById("Input_AdvanceAuthorization");
    const shortage = document.getElementById("Input_Shortage");
    const actual = document.getElementById("Input_ActualShortage");
    const weekly = document.getElementById("Input_WeeklyWage");
    const other = document.getElementById("Input_OtherWeeklyLossDeductions");
    const shortageReference = document.getElementById("Input_ShortageReference");
    const reviewed = document.getElementById("Input_ShortageReviewed");
    const totals = form.querySelectorAll("[data-payroll-total]");
    const serverPreview = form.querySelector("[data-payroll-server-preview]");
    const calculationStatus = document.getElementById("payroll-calculation-status");
    const adjustmentFields = [daysWorked, daysAbsent, overtime, advance, advanceReference, shortage, actual, weekly, other, shortageReference, reviewed];
    const premium = document.getElementById("payroll-premium-work");
    const premiumRows = premium.querySelector("[data-premium-rows]");
    const addPremium = premium.querySelector("[data-add-premium]");
    const premiumTemplate = premium.querySelector("[data-premium-template]");
    let timer;
    let pending;

    function setEmployeeSource(useRecords) {
        useEmployeeRecords.value = String(useRecords);
        manualFigures.hidden = useRecords;
        manualFigures.disabled = useRecords;
        useManualInputs.setAttribute("aria-expanded", String(!useRecords));
        useManualInputs.textContent = useRecords ? "Enter figures manually" : "Hide manual figures";
    }

    function showContributionStatus(result) {
        if (cutoff.value === "1") {
            contributionNote.textContent = "Employee contribution deductions are applied on the second cutoff.";
            return;
        }
        const applicable = [
            result?.sssApplies && "SSS",
            result?.philHealthApplies && "PhilHealth",
            result?.pagIbigApplies && "Pag-IBIG"
        ].filter(Boolean);
        contributionNote.textContent = !compensationReady ? "Contribution settings are loaded from the employee’s compensation profile."
            : applicable.length ? `Second-cutoff deductions: ${applicable.join(", ")}.`
                : "The employee’s compensation profile lists no applicable contributions.";
    }

    async function loadEmployeeRecord() {
        employeeRequest?.abort();
        compensationReady = false;
        attendanceReady = false;
        showContributionStatus();
        if (!employee.value || !month.value) {
            employeeInputsStatus.textContent = "Choose the employee and payroll period first.";
            refresh();
            return;
        }
        const request = new AbortController();
        employeeRequest = request;
        const url = new URL(form.dataset.employeeInputsUrl, location.href);
        url.search = new URLSearchParams({ employeeId: employee.value, month: month.value, cutoff: cutoff.value });
        employeeInputsStatus.textContent = "Loading employee records…";
        refresh();
        try {
            const response = await fetch(url, { signal: request.signal, headers: { Accept: "application/json" } });
            if (!response.ok) throw new Error();
            const result = await response.json();
            if (request.signal.aborted) return;
            compensationReady = !result.compensationError;
            attendanceReady = !result.error;
            const grade = result.payGrade ? ` (${result.payGrade})` : "";
            if (automatic() && attendanceReady) {
                daysWorked.value = result.daysWorked;
                daysAbsent.value = result.daysAbsent;
            }
            employeeInputsStatus.textContent = result.compensationError || (automatic()
                ? result.error || `Recorded attendance: ${result.daysWorked} days worked, ${result.daysAbsent} unpaid absences. Compensation loaded${grade}.`
                : `Using manually entered figures. Compensation loaded${grade}.`);
            showContributionStatus(result);
            updateValidation();
            refresh();
        } catch {
            if (!request.signal.aborted)
                employeeInputsStatus.textContent = "Could not load employee records. Try again or use Calculate preview.";
        }
    }

    function clearEstimate() {
        for (const field of totals) field.textContent = "—";
    }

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
        const amounts = new URLSearchParams(new FormData(form));
        try {
            const response = await fetch(form.dataset.calculationUrl, {
                method: "POST", body: amounts, signal: request.signal, headers: { Accept: "application/json" }
            });
            if (!response.ok || !response.headers.get("Content-Type")?.includes("application/json"))
                throw new Error("Payroll calculation unavailable.");

            const values = await response.json();
            if (request.signal.aborted) return;
            for (const field of totals) field.textContent = values[field.dataset.payrollTotal];
            calculationStatus.textContent = `Take-home pay estimate updated: ${values.netPay}.`;
        } catch {
            if (!request.signal.aborted) {
                clearEstimate();
                calculationStatus.textContent = "The live estimate is unavailable. Use Calculate preview to check these amounts.";
            }
        }
    }

    function refresh() {
        clearTimeout(timer);
        pending?.abort();
        if (serverPreview) serverPreview.hidden = true;
        if (!compensationReady || (automatic() && !attendanceReady)) {
            clearEstimate();
            calculationStatus.textContent = "The estimate needs compensation and attendance for the selected employee and pay period.";
            return;
        }
        const fields = [...adjustmentFields, ...premiumRows.querySelectorAll("input, select")];
        if (!automatic() && fields.some(field => !field.validity.valid)) {
            clearEstimate();
            calculationStatus.textContent = "Check the attendance, holiday or rest-day work, and deduction amounts.";
            return;
        }
        calculationStatus.textContent = "Updating the estimate…";
        timer = setTimeout(calculate, 250);
    }

    form.addEventListener("input", event => {
        updateValidation();
        if (adjustmentFields.includes(event.target) || premiumRows.contains(event.target)) refresh();
    });
    loadEmployeeInputs.addEventListener("click", () => {
        setEmployeeSource(true);
        loadEmployeeRecord();
    });
    useManualInputs.addEventListener("click", () => {
        const openManual = automatic();
        setEmployeeSource(!openManual);
        if (openManual) daysWorked.focus();
        loadEmployeeRecord();
    });
    for (const field of [employee, month, cutoff]) field.addEventListener("change", loadEmployeeRecord);
    form.addEventListener("payroll:restore-draft", event => {
        setEmployeeSource(!event.detail.manual);
    });
    form.addEventListener("payroll:draft-restored", loadEmployeeRecord);
    setEmployeeSource(automatic());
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
    if (!serverPreview) loadEmployeeRecord();
})();
