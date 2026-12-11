(() => {
    const trigger = document.querySelector("[data-walk-in-open]");
    const entry = document.getElementById("add-walk-in");
    const dialog = document.getElementById("walk-in-entry-dialog");
    const search = document.querySelector("[data-pet-search]");
    const input = search.querySelector('input[type="search"]');
    const picker = document.querySelector("[data-walk-in-picker]");
    const pets = picker.querySelector("select");
    const status = document.querySelector("[data-pet-status]");
    const customers = document.querySelector("[data-walk-in-customers]");
    const customerResults = document.querySelector("[data-walk-in-customer-results]");
    const currentCustomer = document.querySelector("[data-walk-in-customer]");
    const closeButton = entry.querySelector("[data-close-walk-in]");
    if (typeof dialog.showModal === "function") {
        const reopen = !entry.hidden;
        entry.classList.remove("module-panel");
        dialog.append(entry);
        entry.hidden = false;
        closeButton.hidden = false;
        trigger.setAttribute("aria-haspopup", "dialog");
        trigger.addEventListener("click", event => {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            dialog.showModal();
            input.focus();
        });
        closeButton.addEventListener("click", () => dialog.close());
        dialog.addEventListener("close", () => trigger.focus());
        if (reopen) {
            dialog.showModal();
            if (pets.value) pets.focus();
            else input.focus();
        }
    }
    let timeout;
    let pending;
    input.addEventListener("input", () => {
        clearTimeout(timeout);
        pending?.abort();
        picker.hidden = true;
        customers.hidden = true;
        if (currentCustomer) currentCustomer.hidden = true;
        picker.elements.namedItem("ownerId").value = "";
        pets.value = "";
        status.textContent = "";
        const term = input.value.trim();
        picker.elements.namedItem("query").value = term;
        if (term.length < 2) return;
        status.textContent = "Searching for pets and customers…";
        timeout = setTimeout(async () => {
            const request = new AbortController();
            pending = request;
            try {
                const url = new URL(search.dataset.petSearch, location.href);
                url.searchParams.set("query", term);
                const response = await fetch(url, { signal: request.signal });
                if (!response.ok || response.redirected) throw new Error();
                const matches = await response.json();
                if (request.signal.aborted) return;
                pets.replaceChildren(new Option("Choose a pet", ""), ...matches.pets.map(pet =>
                    new Option(`${pet.name} · ${pet.owner}`, pet.id)));
                customerResults.replaceChildren(...matches.customers.map(customer => {
                    const row = document.createElement("li");
                    const link = document.createElement("a");
                    link.href = customer.href;
                    link.textContent = customer.name;
                    row.append(link);
                    return row;
                }));
                picker.hidden = matches.pets.length === 0;
                customers.hidden = matches.customers.length === 0;
                status.textContent = picker.hidden && customers.hidden ? "No matching pets or customers." :
                    `Pets found: ${matches.pets.length}. Customers found: ${matches.customers.length}.`;
            } catch {
                if (!request.signal.aborted) status.textContent = "Use Search to retry.";
            }
        }, 250);
    });

    const board = document.querySelector("[data-queue-board]");
    const updated = document.querySelector("[data-queue-updated]");
    const refreshToggle = document.querySelector("[data-queue-refresh-toggle]");
    const announcement = document.querySelector("[data-queue-announcement]");
    const live = board.querySelector("[data-queue-live]");
    const recent = board.querySelector("[data-queue-recent]");
    const recentContent = section => [...section.querySelectorAll("tbody tr")].map(row => row.textContent).join("\n");
    const liveContent = section => {
        const copy = section.cloneNode(true);
        copy.querySelectorAll("[data-wait-since]").forEach(wait => wait.remove());
        return copy.textContent;
    };
    let lastRecent = recentContent(recent);
    let lastLive = liveContent(live);
    const clock = new Intl.DateTimeFormat("en-PH", { hour: "numeric", minute: "2-digit", timeZone: "Asia/Manila" });
    let refreshRequest;
    let paused = false;
    let lastUpdated = updated.textContent.trim();
    const isEditing = () => document.hidden || board.contains(document.activeElement) ||
        board.querySelector("details[open]") || document.querySelector("dialog[open]") ||
        [...board.querySelectorAll('input[name="reason"]')].some(field => field.value !== field.defaultValue);

    async function refreshQueue() {
        if (paused || refreshRequest || isEditing()) return;

        for (const wait of board.querySelectorAll("[data-wait-since]")) {
            const minutes = Math.max(0, Math.floor((Date.now() - Date.parse(wait.dataset.waitSince)) / 60000));
            wait.textContent = `Waiting ${minutes} min`;
        }

        const request = new AbortController();
        refreshRequest = request;
        try {
            const response = await fetch(board.dataset.queueBoard, { signal: request.signal });
            if (!response.ok || response.redirected) throw new Error();
            const html = await response.text();
            if (paused || request.signal.aborted || isEditing()) return;
            const incoming = new DOMParser().parseFromString(html, "text/html");
            const incomingLive = incoming.querySelector("[data-queue-live]");
            const incomingRecent = incoming.querySelector("[data-queue-recent]");
            if (!incomingLive || !incomingRecent) throw new Error();
            const nextLive = liveContent(incomingLive);
            const nextRecent = recentContent(incomingRecent);
            const changed = nextLive !== lastLive || nextRecent !== lastRecent;
            live.replaceChildren(...incomingLive.childNodes);
            lastLive = nextLive;
            if (nextRecent !== lastRecent) {
                recent.replaceChildren(...incomingRecent.childNodes);
                recent.dispatchEvent(new Event("table-content-updated", { bubbles: true }));
                lastRecent = nextRecent;
            }
            lastUpdated = `updated ${clock.format(new Date())}`;
            updated.textContent = lastUpdated;
            if (changed && announcement.textContent !== "Walk-in queue updated.") announcement.textContent = "Walk-in queue updated.";
            else if (!changed) announcement.textContent = "";
        } catch {
            if (!request.signal.aborted) updated.textContent = "could not refresh. Reload to see the latest activity.";
        } finally {
            if (refreshRequest === request) refreshRequest = undefined;
        }
    }

    refreshToggle.addEventListener("click", () => {
        paused = !paused;
        refreshToggle.textContent = paused ? "Resume live updates" : "Pause live updates";
        if (paused) {
            refreshRequest?.abort();
            refreshRequest = undefined;
            updated.textContent = `${lastUpdated} · live updates paused`;
            announcement.textContent = "Walk-in queue live updates paused.";
        } else {
            updated.textContent = lastUpdated;
            announcement.textContent = "Walk-in queue live updates resumed.";
            void refreshQueue();
        }
    });
    refreshToggle.hidden = false;
    setInterval(refreshQueue, 20000);
})();
