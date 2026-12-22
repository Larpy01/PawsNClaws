(() => {
    const frame = document.querySelector(".shell-frame");
    const mobile = matchMedia("(max-width: 767px)");
    const overlayViewport = matchMedia("(max-width: 1023px)");
    const sidebarPreferences = [...document.querySelectorAll('input[name="sidebarExpanded"]')];
    const headerToggle = frame?.querySelector(".shell-header [data-sidebar-toggle]");
    const sidebarToggle = frame?.querySelector(".shell-sidebar [data-sidebar-toggle]");
    const sidebarToggles = [sidebarToggle, headerToggle];
    const sidebar = frame?.querySelector(".shell-sidebar");
    const overlayClose = sidebar?.querySelector(".shell-overlay-close");
    const nav = sidebar?.querySelector(".shell-navigation");
    const railTooltip = frame?.querySelector("[data-rail-tooltip]");
    const backdrop = frame?.querySelector(".shell-backdrop");
    const main = frame?.querySelector(".workspace-content");
    const header = frame?.querySelector(".shell-header");
    const supportLauncher = frame?.querySelector(".shell-support-launcher");
    const supportMenu = frame?.querySelector(".shell-support-menu");
    const submenus = [...(nav?.querySelectorAll(".shell-submenu") ?? [])];
    const accountMenus = [...document.querySelectorAll(".shell-account")];
    const command = document.querySelector("#shell-command");
    const query = command?.querySelector("[data-command-input]");
    const results = [...(command?.querySelectorAll("[data-command-results] li") ?? [])];
    const recordResults = command?.querySelector("[data-record-results]");
    const searchStatus = command?.querySelector("[data-command-empty]");
    let recordTimer;
    let pendingSearch;
    let preferredExpanded = frame?.dataset.sidebarExpanded === "true";
    let overlayOpen = false;
    let flyout;
    const syncStatus = header?.querySelector("[data-sync-status-url]");

    if (syncStatus) {
        async function refreshSyncStatus() {
            let online = false;
            let paused = false;
            if (navigator.onLine) {
                try {
                    const response = await fetch(syncStatus.dataset.syncStatusUrl, {
                        cache: "no-store", redirect: "error", signal: AbortSignal.timeout(5000)
                    });
                    const status = response.ok ? await response.json() : null;
                    online = status?.online === true;
                    paused = status?.paused === true;
                } catch {
                    // The status is unavailable if the staff host cannot be reached.
                }
            }
            const label = paused ? "Website sync paused (recovery mode)"
                : online ? "Website sync online" : "Website sync offline";
            if (syncStatus.textContent !== label) syncStatus.textContent = label;
            syncStatus.dataset.online = String(online);
            syncStatus.dataset.paused = String(paused);
        }
        void refreshSyncStatus();
        setInterval(refreshSyncStatus, 30000);
        window.addEventListener("online", refreshSyncStatus);
        window.addEventListener("offline", refreshSyncStatus);
    }

    function saveSidebarPreference(value) {
        const scope = document.documentElement.dataset.appearanceScope;
        if (!scope) return;
        const secure = location.protocol === "https:" ? "; Secure" : "";
        document.cookie = `paws_sidebar_${scope}=${value}; Path=/; SameSite=Lax${secure}`;
    }

    function closeFlyout() {
        if (!flyout) return;
        flyout.removeAttribute("data-flyout");
        flyout.open = false;
        flyout = null;
    }

    function hideRailTooltip() {
        railTooltip.hidden = true;
    }

    function showRailTooltip(item) {
        if (frame.dataset.sidebarExpanded === "true" || sidebar.inert) return;
        const bounds = (item.querySelector(".shell-icon, .shell-avatar") ?? item).getBoundingClientRect();
        railTooltip.textContent = item.getAttribute("aria-label");
        railTooltip.hidden = false;
        railTooltip.style.left = `${Math.max(4, Math.min(bounds.right + 4, innerWidth - railTooltip.offsetWidth - 4))}px`;
        railTooltip.style.top = `${Math.max(8, Math.min(bounds.top + (bounds.height - railTooltip.offsetHeight) / 2,
            innerHeight - railTooltip.offsetHeight - 8))}px`;
    }

    function renderSidebar() {
        if (!frame || !sidebar) return;
        hideRailTooltip();
        const expanded = overlayViewport.matches ? overlayOpen : preferredExpanded;
        const overlay = expanded && overlayViewport.matches;
        frame.dataset.sidebarExpanded = String(expanded);
        frame.toggleAttribute("data-overlay-open", overlay);
        backdrop.hidden = !overlay;
        sidebar.inert = mobile.matches && !overlayOpen;
        if (overlay) {
            sidebar.setAttribute("role", "dialog");
            sidebar.setAttribute("aria-modal", "true");
        } else {
            sidebar.removeAttribute("role");
            sidebar.removeAttribute("aria-modal");
        }
        header.inert = overlay;
        main.inert = overlay;
        supportLauncher.inert = overlay;
        if (overlay && supportMenu.hidePopover && supportMenu.matches(":popover-open")) supportMenu.hidePopover();
        sidebarToggles.forEach(button => button.setAttribute("aria-expanded", String(expanded)));
        sidebarPreferences.forEach(input => {
            input.checked = input.value === String(preferredExpanded);
        });
        closeFlyout();
        if (expanded) {
            const active = submenus.find(item => item.classList.contains("has-current"));
            if (active && !submenus.some(item => item.open)) active.open = true;
        } else {
            submenus.forEach(item => { item.open = false; });
        }
    }

    function toggleSidebar() {
        if (!frame) return;
        if (overlayViewport.matches) {
            overlayOpen = !overlayOpen;
        } else {
            preferredExpanded = !preferredExpanded;
            saveSidebarPreference(preferredExpanded);
        }
        renderSidebar();
        if (!backdrop.hidden) {
            requestAnimationFrame(() => {
                if (!backdrop.hidden) overlayClose.focus();
            });
        }
        else (mobile.matches ? headerToggle : sidebarToggle).focus();
    }

    function closeOverlay() {
        if (!frame || backdrop.hidden) return;
        toggleSidebar();
    }

    function showFlyout(item) {
        if (frame.dataset.sidebarExpanded === "true" || flyout === item) return;
        closeFlyout();
        const row = item.querySelector("summary");
        const bounds = row.getBoundingClientRect();
        const links = item.querySelector(".shell-submenu-links");
        item.style.setProperty("--flyout-left", `${bounds.right - 1}px`);
        item.setAttribute("data-flyout", "");
        item.open = true;
        const height = links.getBoundingClientRect().height;
        item.style.setProperty("--flyout-top", `${Math.max(8, Math.min(bounds.top, innerHeight - height - 8))}px`);
        flyout = item;
    }

    function closeAccounts() {
        accountMenus.forEach(menu => { menu.open = false; });
    }

    function openDialog(dialog, trigger) {
        if (!dialog || dialog.open) return;
        const fromSupport = supportMenu.contains(trigger);
        if (supportMenu.hidePopover && supportMenu.matches(":popover-open")) supportMenu.hidePopover();
        closeAccounts();
        if (dialog === command) {
            query.value = "";
            filterResults();
        }
        dialog.showModal();
        if (dialog === command) query.focus();
        if (trigger) {
            dialog.addEventListener("close", () => {
                const account = trigger.closest(".shell-account");
                const returnTarget = fromSupport ? supportLauncher : account?.querySelector("summary") ?? trigger;
                if (returnTarget.closest("[inert]") && !backdrop.hidden) overlayClose.focus();
                else returnTarget.focus();
            }, { once: true });
        }
    }

    function filterResults() {
        clearTimeout(recordTimer);
        pendingSearch?.abort();
        recordResults.replaceChildren();
        recordResults.hidden = true;
        const term = query.value.trim();
        results.forEach(item => { item.hidden = !item.textContent.toLocaleLowerCase().includes(term.toLocaleLowerCase()); });
        searchStatus.textContent = term.length < 2 ? "Enter at least two characters to search records." : "Searching records…";
        if (term.length < 2) return;
        recordTimer = setTimeout(async () => {
            const request = new AbortController();
            pendingSearch = request;
            try {
                const url = new URL(command.dataset.recordSearch, location.href);
                url.searchParams.set("query", term);
                const response = await fetch(url, { signal: request.signal });
                if (!response.ok) throw new Error();
                const matches = await response.json();
                if (request.signal.aborted || !command.open) return;
                for (const match of matches) {
                    if (!match.href) continue;
                    const item = document.createElement("li");
                    const link = document.createElement("a");
                    link.href = match.href;
                    link.textContent = match.kind + " · " + match.label;
                    item.append(link);
                    recordResults.append(item);
                }
                recordResults.hidden = recordResults.childElementCount === 0;
                searchStatus.textContent = recordResults.hidden
                    ? (results.some(item => !item.hidden) ? "No matching records." : "No matching pages or records.")
                    : recordResults.childElementCount + " matching records.";
            } catch {
                if (!request.signal.aborted) searchStatus.textContent = "Record search unavailable. Try again.";
            }
        }, 250);
    }

    function moveFocus(event, elements) {
        const index = elements.indexOf(event.target);
        const next = event.key === "ArrowDown" ? index + 1 : index < 0 ? elements.length - 1 : index - 1;
        elements[(next + elements.length) % elements.length]?.focus();
    }

    if (!frame) return;
    renderSidebar();
    mobile.addEventListener("change", renderSidebar);
    overlayViewport.addEventListener("change", () => { overlayOpen = false; renderSidebar(); });
    sidebarToggles.forEach(button => button.addEventListener("click", toggleSidebar));
    overlayClose.addEventListener("click", closeOverlay);
    backdrop.addEventListener("click", closeOverlay);
    nav.addEventListener("scroll", () => {
        hideRailTooltip();
        if (flyout && !flyout.contains(document.activeElement)) closeFlyout();
    });
    for (const item of sidebar.querySelectorAll(".shell-nav-row[aria-label], .shell-account-trigger[aria-label]")) {
        item.addEventListener("pointerenter", event => {
            if (event.pointerType === "mouse") showRailTooltip(item);
        });
        item.addEventListener("pointerleave", hideRailTooltip);
        item.addEventListener("focus", () => {
            if (item.matches(":focus-visible")) showRailTooltip(item);
        });
        item.addEventListener("blur", hideRailTooltip);
        item.addEventListener("click", hideRailTooltip);
    }
    nav.querySelectorAll("a[href]").forEach(link => link.addEventListener("click", closeOverlay));
    nav.querySelectorAll("a.shell-nav-row").forEach(link => link.addEventListener("pointerenter", event => {
        if (event.pointerType === "mouse" && flyout && !flyout.contains(document.activeElement)) closeFlyout();
    }));
    for (const input of sidebarPreferences) {
        input.addEventListener("change", () => {
            preferredExpanded = input.value === "true";
            saveSidebarPreference(preferredExpanded);
            renderSidebar();
        });
    }

    submenus.forEach(item => {
        const summary = item.querySelector("summary");
        item.addEventListener("pointerenter", event => { if (event.pointerType === "mouse") showFlyout(item); });
        item.addEventListener("pointerleave", () => {
            if (flyout === item && !item.contains(document.activeElement)) closeFlyout();
        });
        item.addEventListener("focusout", event => {
            if (flyout === item && !item.contains(event.relatedTarget)) closeFlyout();
        });
        summary.addEventListener("click", event => {
            if (frame.dataset.sidebarExpanded === "true") return;
            event.preventDefault();
            showFlyout(item);
            item.querySelector(".shell-submenu-links a")?.focus();
        });
    });
    document.querySelectorAll("[data-open-dialog]").forEach(button => {
        const dialog = document.getElementById(button.dataset.openDialog);
        const fallback = document.querySelector(`[data-dialog-form="${button.dataset.openDialog}"]`);
        if (dialog && fallback && typeof dialog.showModal === "function") {
            const form = fallback.querySelector("form");
            const closeButton = form.querySelector("[data-close-dialog]");
            dialog.append(form);
            closeButton.hidden = false;
            form.querySelector("textarea")?.setAttribute("autofocus", "");
            button.hidden = false;
            fallback.hidden = true;
        }
        button.addEventListener("click", () => openDialog(dialog, button));
    });
    document.querySelectorAll(".shell-dialog").forEach(dialog => {
        dialog.querySelector("[data-close-dialog]")?.addEventListener("click", () => dialog.close());
        dialog.addEventListener("click", event => {
            if (event.target !== dialog) return;
            const bounds = dialog.getBoundingClientRect();
            if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) dialog.close();
        });
    });
    document.addEventListener("pointerdown", event => {
        if (document.getElementById("action-confirmation")?.open) return;
        accountMenus.filter(menu => !menu.contains(event.target)).forEach(menu => { menu.open = false; });
    });
    query.addEventListener("input", filterResults);
    command.addEventListener("keydown", event => {
        const links = [...results.filter(item => !item.hidden).map(item => item.querySelector("a")),
            ...recordResults.querySelectorAll("a")];
        if (["ArrowUp", "ArrowDown"].includes(event.key)) {
            event.preventDefault();
            moveFocus(event, links);
        }
        if (event.key === "Enter" && event.target === query) {
            event.preventDefault();
            links[0]?.click();
        }
    });
    nav.addEventListener("keydown", event => {
        const item = event.target.closest(".shell-submenu");
        const row = event.target.closest(".shell-nav-row");
        if (["ArrowUp", "ArrowDown"].includes(event.key)) {
            event.preventDefault();
            const selector = row || !item ? ".shell-nav-row" : ".shell-submenu-links a";
            moveFocus(event, [...(row || !item ? nav : item).querySelectorAll(selector)]);
        }
        if (item && event.key === "ArrowRight" && row) {
            event.preventDefault();
            if (frame.dataset.sidebarExpanded === "false") showFlyout(item);
            else item.open = true;
            item.querySelector(".shell-submenu-links a")?.focus();
        }
        if (item && event.key === "ArrowLeft" && item.open) {
            event.preventDefault();
            closeFlyout();
            item.open = false;
            item.querySelector("summary").focus();
        }
        if (event.key === " " && event.target.matches("a")) {
            event.preventDefault();
            event.target.click();
        }
    });
    document.addEventListener("keydown", event => {
        const modal = document.querySelector("dialog[open]");
        const shortcut = (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey;
        if (shortcut && event.key.toLowerCase() === "j") {
            event.preventDefault();
            if (!modal) openDialog(command, document.activeElement);
        } else if (shortcut && event.key.toLowerCase() === "b" && !modal) {
            event.preventDefault();
            toggleSidebar();
        }
        if (modal || (event.key === "Escape" && supportMenu.hidePopover && supportMenu.matches(":popover-open"))) return;
        if (event.key === "Escape") {
            hideRailTooltip();
            if (flyout) {
                const summary = flyout.querySelector("summary");
                closeFlyout();
                summary.focus();
            } else if (accountMenus.some(menu => menu.open)) {
                const open = accountMenus.find(menu => menu.open);
                closeAccounts();
                open.querySelector("summary").focus();
            } else closeOverlay();
        }
        if (event.key === "Tab" && !backdrop.hidden) {
            const focusable = [...sidebar.querySelectorAll("a[href], summary, button")].filter(element => element.getClientRects().length > 0 && getComputedStyle(element).visibility === "visible");
            const edge = event.shiftKey ? focusable.at(0) : focusable.at(-1);
            if (event.target === edge) {
                event.preventDefault();
                (event.shiftKey ? focusable.at(-1) : focusable.at(0))?.focus();
            }
        }
    });
})();
