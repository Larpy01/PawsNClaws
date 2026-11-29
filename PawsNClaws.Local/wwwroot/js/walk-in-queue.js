(() => {
    const search = document.querySelector("[data-pet-search]");
    const input = search.querySelector('input[type="search"]');
    const picker = document.querySelector("[data-walk-in-picker]");
    const pets = picker.querySelector("select");
    const status = document.querySelector("[data-pet-status]");
    let timeout;
    let pending;
    input.addEventListener("input", () => {
        clearTimeout(timeout);
        pending?.abort();
        picker.hidden = true;
        pets.value = "";
        status.textContent = "";
        const term = input.value.trim();
        if (term.length < 2) return;
        status.textContent = "Searching for pets…";
        timeout = setTimeout(async () => {
            const request = new AbortController();
            pending = request;
            try {
                const url = new URL(search.dataset.petSearch, location.href);
                url.searchParams.set("query", term);
                const response = await fetch(url, { signal: request.signal });
                if (!response.ok) throw new Error();
                const matches = await response.json();
                if (request.signal.aborted) return;
                pets.replaceChildren(new Option("Choose a pet", ""), ...matches.map(pet =>
                    new Option(`${pet.name} · ${pet.owner}`, pet.id)));
                picker.hidden = matches.length === 0;
                status.textContent = matches.length === 0 ? "No matching pets." : `${matches.length} matching pets.`;
            } catch {
                if (!request.signal.aborted) status.textContent = "Use Find pets to retry.";
            }
        }, 250);
    });

    const board = document.querySelector("[data-queue-board]");
    const updated = document.querySelector("[data-queue-updated]");
    const live = board.querySelector("[data-queue-live]");
    const recent = board.querySelector("[data-queue-recent]");
    const recentContent = () => [...recent.querySelectorAll("tbody tr")].map(row => row.textContent).join("\n");
    let lastRecent = recentContent();
    const clock = new Intl.DateTimeFormat("en-PH", { hour: "numeric", minute: "2-digit", timeZone: "Asia/Manila" });
    let refreshing = false;
    const isEditing = () => document.hidden || board.contains(document.activeElement) ||
        board.querySelector("details[open]") || document.querySelector("dialog[open]") ||
        [...board.querySelectorAll('input[name="reason"]')].some(field => field.value !== field.defaultValue);
    setInterval(async () => {
        for (const wait of board.querySelectorAll("[data-wait-since]")) {
            const minutes = Math.max(0, Math.floor((Date.now() - Date.parse(wait.dataset.waitSince)) / 60000));
            wait.textContent = `Waiting ${minutes} min`;
        }
        if (refreshing || isEditing()) return;
        refreshing = true;
        try {
            const response = await fetch(board.dataset.queueBoard);
            if (!response.ok || response.redirected) throw new Error();
            const html = await response.text();
            if (isEditing()) return;
            const incoming = new DOMParser().parseFromString(html, "text/html");
            const incomingLive = incoming.querySelector("[data-queue-live]");
            const incomingRecent = incoming.querySelector("[data-queue-recent]");
            if (!incomingLive || !incomingRecent) throw new Error();
            live.replaceChildren(...incomingLive.childNodes);
            const nextRecent = [...incomingRecent.querySelectorAll("tbody tr")].map(row => row.textContent).join("\n");
            if (nextRecent !== lastRecent) {
                recent.replaceChildren(...incomingRecent.childNodes);
                recent.dispatchEvent(new Event("table-content-updated", { bubbles: true }));
                lastRecent = nextRecent;
            }
            updated.textContent = `updated ${clock.format(new Date())}`;
        } catch {
            updated.textContent = "could not refresh. Reload to see the latest activity.";
        } finally {
            refreshing = false;
        }
    }, 20000);
})();
