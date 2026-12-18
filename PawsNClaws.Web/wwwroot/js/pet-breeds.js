(() => {
    const species = document.getElementById("Species");
    const breed = document.getElementById("Breed");
    const groups = [...breed.querySelectorAll("optgroup[data-species]")];
    const original = species.value;
    const initialBreed = breed.value;
    const recorded = breed.querySelector("[data-recorded-breed]");

    function filterBreeds(value) {
        for (const group of groups) {
            if (group.dataset.species === species.value) breed.append(group);
            else group.remove();
        }
        if (recorded) {
            if (species.value === original) breed.append(recorded);
            else recorded.remove();
        }
        breed.value = value;
        if (breed.selectedIndex < 0) breed.value = "";
    }

    // A native popup can flip above the field. Keep the real select for form
    // submission and use a list in normal flow so opening it always adds space below.
    function enhancePicker(select) {
        const prefix = select.id.toLowerCase();
        const label = select.labels[0];
        const picker = document.createElement("div");
        picker.className = "breed-picker";
        const trigger = document.createElement("button");
        trigger.type = "button";
        trigger.id = prefix + "-trigger";
        trigger.setAttribute("role", "combobox");
        trigger.setAttribute("aria-expanded", "false");
        const list = document.createElement("div");
        list.id = prefix + "-options";
        list.hidden = true;
        list.setAttribute("role", "listbox");
        label.id = prefix + "-label";
        trigger.setAttribute("aria-controls", list.id);
        trigger.setAttribute("aria-labelledby", label.id);
        list.setAttribute("aria-labelledby", label.id);
        const error = document.querySelector('[data-valmsg-for="' + select.name + '"]');
        if (error) {
            error.id = prefix + "-error";
            trigger.setAttribute("aria-describedby", error.id);
            if (error.textContent.trim()) trigger.setAttribute("aria-invalid", "true");
        }
        picker.append(trigger, list);
        select.after(picker);
        let active = 0;
        let typed = "";
        let lastKey = 0;

        function close() {
            list.hidden = true;
            trigger.setAttribute("aria-expanded", "false");
            trigger.removeAttribute("aria-activedescendant");
            typed = "";
        }

        function render() {
            close();
            trigger.textContent = select.options[select.selectedIndex].text;
            list.replaceChildren(...Array.from(select.options, (option, index) => {
                const item = document.createElement("div");
                item.id = prefix + "-option-" + index;
                item.setAttribute("role", "option");
                item.setAttribute("aria-selected", String(option.selected));
                item.textContent = option.text;
                item.addEventListener("click", () => choose(index));
                return item;
            }));
        }

        function choose(index) {
            if (select.selectedIndex === index) {
                close();
                trigger.focus({ preventScroll: true });
                return;
            }
            select.selectedIndex = index;
            select.dispatchEvent(new Event("input", { bubbles: true }));
            select.dispatchEvent(new Event("change", { bubbles: true }));
            trigger.focus({ preventScroll: true });
        }

        function highlight(index) {
            list.children[active]?.classList.remove("active");
            active = Math.max(0, Math.min(index, list.children.length - 1));
            const item = list.children[active];
            item.classList.add("active");
            trigger.setAttribute("aria-activedescendant", item.id);
            item.scrollIntoView({ block: "nearest" });
        }

        function open() {
            list.hidden = false;
            trigger.setAttribute("aria-expanded", "true");
            picker.scrollIntoView({ block: "nearest" });
            highlight(select.selectedIndex);
        }

        // Keep focus on the combobox until click. Moving focus to main would
        // dismiss the list first. Touch scrolling must not commit a choice.
        list.addEventListener("mousedown", event => {
            if (event.button === 0 && event.target.closest('[role="option"]')) event.preventDefault();
        });
        trigger.addEventListener("click", () => list.hidden ? open() : close());
        trigger.addEventListener("keydown", event => {
            const key = event.key;
            if (key === "Tab") {
                if (!list.hidden) choose(active);
                return;
            }
            if (event.ctrlKey || event.metaKey || event.altKey) return;
            const printable = key.length === 1 && key !== " ";
            if (!printable && !["ArrowDown", "ArrowUp", "Home", "End", "Escape", "Enter", " "].includes(key)) return;
            event.preventDefault();
            if (key === "Escape") return close();
            if (key === "Enter" || key === " ") return list.hidden ? open() : choose(active);
            if (list.hidden) open();
            if (key === "Home") return highlight(0);
            if (key === "End") return highlight(list.children.length - 1);
            if (!printable) return highlight(active + (key === "ArrowDown" ? 1 : -1));
            typed = (event.timeStamp - lastKey < 700 ? typed : "") + key.toLowerCase();
            lastKey = event.timeStamp;
            const match = Array.from(select.options).findIndex(option => option.text.toLowerCase().startsWith(typed));
            if (match >= 0) highlight(match);
        });
        document.addEventListener("pointerdown", event => {
            if (!list.hidden && !picker.contains(event.target)) close();
        });
        document.addEventListener("focusin", event => {
            if (!list.hidden && !picker.contains(event.target)) close();
        });

        function refresh() {
            trigger.removeAttribute("aria-invalid");
            if (error) {
                error.textContent = "";
                error.classList.replace("field-validation-error", "field-validation-valid");
            }
            render();
        }

        if (select.required) {
            trigger.setAttribute("aria-required", "true");
            select.addEventListener("invalid", event => {
                event.preventDefault();
                trigger.setAttribute("aria-invalid", "true");
                if (error) {
                    error.textContent = "Choose a species.";
                    error.classList.remove("field-validation-valid");
                    error.classList.add("field-validation-error");
                }
                if (select.form.querySelector(":invalid") === select) trigger.focus();
            });
        }
        select.addEventListener("change", refresh);
        render();
        label.htmlFor = trigger.id;
        select.hidden = true;
        return refresh;
    }

    filterBreeds(initialBreed);
    const refreshSpecies = enhancePicker(species);
    const refreshBreed = enhancePicker(breed);
    species.addEventListener("change", () => {
        filterBreeds("");
        refreshBreed();
    });
    breed.form.addEventListener("reset", () => queueMicrotask(() => {
        filterBreeds(initialBreed);
        refreshSpecies();
        refreshBreed();
    }));
})();
