(() => {
    const group = document.querySelector("[data-workspace-favorites]");
    if (!group) return;

    const key = `paws-workspace-favorites:${group.dataset.workspaceFavorites}`;
    const navigation = group.querySelector("[data-favorite-navigation]");
    const links = new Map(Array.from(navigation.children, item => [item.dataset.favoriteHref, item]));
    const page = group.querySelector("[data-favorite-page]");
    const pin = group.querySelector("[data-favorite-add]");
    const order = group.querySelector("[data-favorite-order]");
    const empty = group.querySelector("[data-favorite-empty]");
    const status = group.querySelector("[data-favorite-status]");
    const frame = group.closest(".shell-frame");
    const dialog = group.querySelector("dialog");
    const toast = group.querySelector("[data-favorite-undo]");
    const undo = toast.querySelector("button");
    const undoMessage = toast.querySelector("[data-favorite-undo-message]");
    const manage = group.querySelector("[data-open-dialog]");
    frame.append(dialog);
    const choices = new Map(Array.from(page.options).filter(option => option.value).map(option => [option.value, option]));
    let favorites = [];
    let removal;
    let removalTimer;

    try {
        const saved = JSON.parse(localStorage.getItem(key) ?? "[]");
        if (Array.isArray(saved)) favorites = [...new Set(saved.filter(href => links.has(href)))];
        status.textContent = "Favorites are saved in this browser.";
    } catch {
        status.textContent = "Favorites are available for this page only.";
    }

    function action(label, name, disabled, handle) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "btn btn-sm btn-outline-secondary";
        button.textContent = label;
        button.setAttribute("aria-label", `${label} ${name}`);
        button.disabled = disabled;
        button.addEventListener("click", handle);
        return button;
    }

    function save(message) {
        try {
            localStorage.setItem(key, JSON.stringify(favorites));
            status.textContent = message;
        } catch {
            status.textContent = `${message} This browser could not save your preference.`;
        }
    }

    function placeToast() {
        (dialog.open ? dialog : frame).append(toast);
        for (const css of ["position-fixed", "bottom-0", "end-0", "m-3"]) toast.classList.toggle(css, !dialog.open);
    }

    function expireRemoval() {
        if (document.activeElement === undo) (dialog.open ? page : manage).focus();
        toast.hidden = true;
        removal = undefined;
    }

    function startUndo(href, index, name) {
        clearTimeout(removalTimer);
        removal = { href, index, name };
        placeToast();
        toast.hidden = false;
        undoMessage.textContent = `${name} unpinned.`;
        removalTimer = setTimeout(expireRemoval, 8000);
    }

    function render() {
        for (const [href, item] of links) item.hidden = !favorites.includes(href);
        for (const href of favorites) navigation.append(links.get(href));
        for (const [href, option] of choices) option.disabled = favorites.includes(href);
        if (page.selectedOptions[0]?.disabled) page.value = "";
        pin.disabled = !page.value;
        empty.hidden = favorites.length > 0;
        order.replaceChildren();

        return favorites.map((href, index) => {
            const name = choices.get(href).textContent.trim();
            const row = document.createElement("li");
            row.className = "d-flex flex-wrap align-items-center justify-content-between gap-2 border-top py-2";
            const text = document.createElement("span");
            text.textContent = name;
            const controls = document.createElement("div");
            controls.className = "d-flex flex-wrap gap-1";

            function move(direction) {
                const next = index + direction;
                [favorites[index], favorites[next]] = [favorites[next], favorites[index]];
                save(`${name} moved to position ${next + 1}.`);
                const rowButtons = render()[next];
                (rowButtons[direction < 0 ? 0 : 1].disabled
                    ? rowButtons[direction < 0 ? 1 : 0] : rowButtons[direction < 0 ? 0 : 1]).focus();
            }

            const buttons = [
                action("Move up", name, index === 0, () => move(-1)),
                action("Move down", name, index === favorites.length - 1, () => move(1)),
                action("Unpin", name, false, () => {
                    favorites.splice(index, 1);
                    save("Favorites updated.");
                    startUndo(href, index, name);
                    const remaining = render();
                    (remaining[Math.min(index, remaining.length - 1)]?.[2] ?? page).focus();
                })
            ];
            controls.append(...buttons);
            row.append(text, controls);
            order.append(row);
            return buttons;
        });
    }

    page.addEventListener("change", () => { pin.disabled = !page.value; });
    pin.addEventListener("click", () => {
        const choice = choices.get(page.value);
        if (!choice || choice.disabled) return;
        favorites.push(choice.value);
        save(`${choice.textContent.trim()} pinned.`);
        render();
        page.focus();
    });
    undo.addEventListener("click", () => {
        if (!removal) return;
        const { href, index, name } = removal;
        clearTimeout(removalTimer);
        if (!favorites.includes(href)) favorites.splice(index, 0, href);
        save(`${name} pinned again.`);
        render();
        expireRemoval();
    });
    manage.addEventListener("click", () => requestAnimationFrame(placeToast));
    dialog.addEventListener("close", placeToast);
    render();
    group.hidden = false;
})();
