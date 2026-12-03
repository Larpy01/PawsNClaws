(() => {
    const skeleton = document.querySelector("[data-page-skeleton]");
    if (!skeleton) return;

    let showTimer;
    let resetTimer;

    function reset() {
        clearTimeout(showTimer);
        clearTimeout(resetTimer);
        skeleton.hidden = true;
    }

    function schedule() {
        reset();
        showTimer = setTimeout(() => { skeleton.hidden = false; }, 180);
        resetTimer = setTimeout(reset, 8000);
    }

    document.addEventListener("click", event => {
        if (event.defaultPrevented || event.button !== 0 ||
            event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        const link = event.target.closest?.("a[href]");
        if (!link || link.hasAttribute("download") || (link.target && link.target !== "_self")) return;
        const destination = new URL(link.href, location.href);
        if (destination.origin !== location.origin ||
            (destination.pathname === location.pathname && destination.search === location.search && destination.hash)) return;
        schedule();
    });

    document.addEventListener("submit", event => {
        if (event.defaultPrevented) return;
        const form = event.target;
        const target = event.submitter?.getAttribute("formtarget") || form.target;
        const method = event.submitter?.getAttribute("formmethod") || form.method;
        const action = event.submitter?.getAttribute("formaction") || form.action;
        if ((target && target !== "_self") || method === "dialog" ||
            new URL(action, location.href).origin !== location.origin) return;
        schedule();
    });
    window.addEventListener("pageshow", reset);
    window.addEventListener("pagehide", reset);
})();
