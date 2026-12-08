(() => {
    const skeleton = document.querySelector("[data-page-skeleton]");
    if (!skeleton) return;
    const content = skeleton.querySelector("[data-skeleton-content]");
    const header = document.querySelector(".site-header");
    const main = document.getElementById("content");
    const base = new URL(skeleton.dataset.siteRoot, location.href).pathname;
    const templates = new Map(Array.from(document.querySelectorAll("template[data-skeleton]"),
        template => [template.dataset.skeleton, template]));
    const routes = new Map([
        ["/", "home"], ["/home", "home"], ["/home/index", "home"], ["/home/cookienotice", "home"],
        ["/shop", "shop"], ["/shop/index", "shop"], ["/book", "booking"], ["/book/index", "booking"],
        ["/account", "account"], ["/account/index", "account"], ["/account/login", "login"],
        ["/account/register", "register"], ["/account/confirmsignout", "sign-out"], ["/account/logout", "home"],
        ["/account/profile", "account-settings"], ["/account/settings", "account-settings"],
        ["/account/savedetails", "account-settings"], ["/account/savepassword", "account-settings"],
        ["/account/savesettings", "account-settings"], ["/cart", "cart"], ["/cart/index", "cart"],
        ["/cart/remove", "cart"], ["/cart/review", "review"], ["/cart/checkout", "order"]
    ]);

    let showTimer;
    let resetTimer;

    function reset() {
        clearTimeout(showTimer);
        clearTimeout(resetTimer);
        skeleton.hidden = true;
        main.removeAttribute("aria-busy");
    }

    function schedule(destination) {
        reset();
        if (!destination.pathname.startsWith(base)) return;
        const route = ("/" + destination.pathname.slice(base.length)).replace(/\/+$/, "").toLowerCase() || "/";
        const page = routes.get(route) ?? (route.startsWith("/account/pet") ? "pet" :
            route.startsWith("/cart/order/") ? "order" : "policy");
        const template = templates.get(page);
        showTimer = setTimeout(() => {
            content.replaceChildren(template.content.cloneNode(true));
            skeleton.dataset.skeletonPage = page;
            skeleton.style.setProperty("--skeleton-top", `${Math.max(0, header.getBoundingClientRect().bottom)}px`);
            main.setAttribute("aria-busy", "true");
            skeleton.hidden = false;
        }, 180);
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
        schedule(destination);
    });

    document.addEventListener("submit", event => {
        if (event.defaultPrevented) return;
        const form = event.target;
        const target = event.submitter?.getAttribute("formtarget") || form.target;
        const method = event.submitter?.getAttribute("formmethod") || form.method;
        const action = event.submitter?.getAttribute("formaction") || form.action;
        const destination = new URL(action, location.href);
        if ((target && target !== "_self") || method === "dialog" || destination.origin !== location.origin) return;
        const storefrontForm = destination.pathname.toLowerCase();
        schedule(storefrontForm.endsWith("/cart/set") || storefrontForm.endsWith("/home/cookienotice")
            ? new URL(location.href) : destination);
    });
    window.addEventListener("pageshow", reset);
    window.addEventListener("pagehide", reset);
})();
