(() => {
    const scope = document.documentElement.dataset.appearanceScope;
    if (!scope || !/^[a-f0-9]{32}$/i.test(scope)) return;

    const prefix = 'paws:staff-draft:' + scope + ':';
    const submissionKey = prefix + 'submission';
    const ttl = 8 * 60 * 60 * 1000;
    const path = location.pathname.toLowerCase().replace(/\/$/, '');
    const guid = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

    function read(key) {
        try { return JSON.parse(sessionStorage.getItem(key)); }
        catch { return null; }
    }

    function remove(key) {
        try { sessionStorage.removeItem(key); }
        catch { /* Draft storage is optional. */ }
    }

    function write(key, value) {
        try {
            sessionStorage.setItem(key, JSON.stringify(value));
            return true;
        } catch {
            return false;
        }
    }

    const submitted = read(submissionKey);
    if (submitted && typeof submitted.key === 'string' && submitted.key.startsWith(prefix)) {
        const landedOnPayroll = submitted.kind === 'payroll' && /^\/payroll\/[0-9a-f-]{36}$/i.test(path);
        const landedOnEstimate = submitted.kind === 'estimate' &&
            /^\/(?:groomingplanning\/history|onlinebookings\/confirm)\/[0-9a-f-]{36}$/i.test(path);
        if (Date.now() - submitted.at < 30000 && (landedOnPayroll || landedOnEstimate)) remove(submitted.key);
        remove(submissionKey);
    }

    const payroll = document.getElementById('payroll-form');
    const estimate = path.startsWith('/groomingplanning/quote')
        ? document.getElementById('TargetId')?.form : null;
    const form = payroll ?? estimate;
    if (!form) return;

    const context = new URLSearchParams(location.search);
    const contextIds = ['petId', 'websiteRequestId'].map(name => {
        const value = context.get(name) ?? '';
        return guid.test(value) ? value.toLowerCase() : '';
    });
    const kind = payroll ? 'payroll' : 'estimate';
    const key = prefix + kind + ':' + path + ':' + contextIds.join(':');
    const names = new Set(payroll
        ? ['Input.EmployeeId', 'Input.Month', 'Input.Cutoff', 'Input.DaysWorked', 'Input.DaysAbsent', 'Input.OvertimeHours']
        : ['PetId', 'TargetId', 'AddOnIds', 'OverrideTotal']);
    const premiumRows = payroll?.querySelector('[data-premium-rows]');
    const premiumTemplate = payroll?.querySelector('[data-premium-template]');
    const isPremiumInput = name => /^Input\.PremiumWork\[(?:[0-9]|1[0-5])\]\.(?:Date|DayType|Hours)$/.test(name);
    const isIncluded = field => names.has(field.name) || isPremiumInput(field.name);
    const isEditable = field => !field.matches(':disabled') && !field.readOnly && field.type !== 'hidden';
    const includedFields = () => [...form.elements].filter(field => isIncluded(field) && isEditable(field));

    function capture() {
        return {
            rows: Math.min(premiumRows?.children.length ?? 0, 16),
            manual: payroll?.querySelector('[data-payroll-manual-figures]')?.disabled === false,
            values: includedFields().filter(field => field.type !== 'checkbox' || field.checked)
                .map(field => [field.name, field.value])
        };
    }

    const panel = document.createElement('section');
    panel.className = 'module-panel';
    panel.hidden = true;
    const status = document.createElement('p');
    status.className = 'mb-2';
    status.setAttribute('role', 'status');
    const restore = document.createElement('button');
    restore.type = 'button';
    restore.className = 'btn btn-outline-primary me-2';
    restore.textContent = 'Restore draft';
    const discard = document.createElement('button');
    discard.type = 'button';
    discard.className = 'btn btn-outline-secondary';
    discard.textContent = 'Discard saved draft';
    panel.append(status, restore, discard);
    form.prepend(panel);

    function savedDraft() {
        const saved = read(key);
        if (!saved) return null;
        if (!Number.isFinite(saved.at) || Date.now() - saved.at > ttl || !Array.isArray(saved.data?.values)) {
            remove(key);
            return null;
        }
        return saved.data;
    }

    function announce(message, offerRestore) {
        panel.hidden = false;
        status.textContent = message;
        restore.hidden = !offerRestore;
    }

    if (savedDraft()) announce('Draft available in this tab. Pay amounts on payroll and free-text notes need to be re-entered.', true);

    let timer;
    let dirty = false;
    let last = JSON.stringify(capture());

    function save() {
        clearTimeout(timer);
        if (!dirty) return;
        dirty = false;
        const data = capture();
        const serialized = JSON.stringify(data);
        if (serialized === last) return;
        last = serialized;
        if (write(key, { at: Date.now(), data }))
            announce('Draft saved in this tab. Pay amounts on payroll and free-text notes are excluded.', false);
    }

    function scheduleSave(event) {
        if (event.type !== 'click' && !isIncluded(event.target)) return;
        if (event.type === 'click' && !event.target.closest('[data-add-premium], [data-remove-premium], [data-manual-employee-inputs], [data-load-employee-inputs]')) return;
        dirty = true;
        clearTimeout(timer);
        timer = setTimeout(save, 1000);
    }

    restore.addEventListener('click', () => {
        const draft = savedDraft();
        if (!draft) { panel.hidden = true; return; }
        const manual = draft.manual === true || (draft.manual === undefined && draft.values.some(
            entry => Array.isArray(entry) && entry[0] === 'Input.DaysWorked'));
        payroll?.dispatchEvent(new CustomEvent('payroll:restore-draft', { detail: { manual } }));
        // Recreate dynamic controls from server-rendered markup, never from stored content.
        if (premiumRows && premiumTemplate && Number.isInteger(draft.rows) && draft.rows >= 0 && draft.rows <= 16) {
            while (premiumRows.children.length > draft.rows) premiumRows.lastElementChild.remove();
            while (premiumRows.children.length < draft.rows)
                premiumRows.insertAdjacentHTML('beforeend', premiumTemplate.innerHTML.replaceAll('TemplateIndex', premiumRows.children.length));
            if (draft.rows > 0) premiumRows.closest('details').open = true;
        }
        const values = new Map();
        for (const entry of draft.values.slice(0, 256)) {
            if (!Array.isArray(entry) || typeof entry[0] !== 'string' || typeof entry[1] !== 'string') continue;
            if (!values.has(entry[0])) values.set(entry[0], []);
            values.get(entry[0]).push(entry[1]);
        }
        for (const field of includedFields()) {
            const saved = values.get(field.name);
            if (field.type === 'checkbox') field.checked = saved?.includes(field.value) === true;
            else if (saved && (field.tagName !== 'SELECT' || [...field.options].some(option =>
                option.value === saved[0] && !option.disabled && !option.closest('optgroup[disabled]')))) field.value = saved[0];
        }
        (payroll?.querySelector('#Input_OvertimeHours') ?? estimate?.querySelector('#OverrideTotal'))
            ?.dispatchEvent(new Event('input', { bubbles: true }));
        payroll?.dispatchEvent(new Event('payroll:draft-restored'));
        dirty = false;
        last = JSON.stringify(capture());
        announce('Draft restored. Review the figures and complete the remaining fields before saving.', false);
        discard.focus();
    });

    discard.addEventListener('click', () => {
        clearTimeout(timer);
        dirty = false;
        last = JSON.stringify(capture());
        remove(key);
        panel.hidden = true;
        includedFields()[0]?.focus();
    });

    for (const eventName of ['input', 'change', 'click']) form.addEventListener(eventName, scheduleSave);
    form.addEventListener('submit', event => {
        queueMicrotask(() => {
            if (event.defaultPrevented || (payroll && event.submitter?.value !== 'save')) return;
            save();
            write(submissionKey, { key, kind, at: Date.now() });
        });
    });
    window.addEventListener('pagehide', save);
})();
