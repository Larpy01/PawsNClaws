const checkout = document.querySelector("#retail-checkout");
if (checkout) {
    const fallback = checkout.querySelector("#retail-product-fallback");
    const fallbackSelects = fallback ? [...fallback.querySelectorAll("select")] : [];
    const products = [...(fallbackSelects[0]?.options ?? [])].slice(1).map(option => ({
        id: option.value,
        name: option.dataset.name,
        sku: option.dataset.sku,
        price: option.dataset.price,
        max: Math.min(Number(option.dataset.usable), 2147483647),
        searchText: (option.dataset.name + " " + option.dataset.sku).toLocaleLowerCase()
    }));
    const catalog = new Map(products.map(product => [product.id, product]));
    const cart = new Map();
    const cartBody = checkout.querySelector("#retail-cart-lines");
    const cartTable = checkout.querySelector("#retail-cart-table");
    const cartTemplate = checkout.querySelector("#retail-cart-line");
    const emptyCart = checkout.querySelector("#retail-empty-cart");
    const cartPages = checkout.querySelector("#retail-cart-pages");
    const search = checkout.querySelector("#retail-product-search");
    const searchStatus = checkout.querySelector("#retail-search-status");
    const searchResults = checkout.querySelector("#retail-product-results");
    const totalLabel = checkout.querySelector("#retail-total");
    const vatPercent = BigInt(checkout.dataset.vatPercent);
    const online = checkout.querySelector("#retail-online");
    const onlineDetails = checkout.querySelector("#retail-online-details");
    const reference = checkout.querySelector("#retail-online-reference");
    const amount = checkout.querySelector("#retail-tendered");
    const amountLabel = checkout.querySelector("#retail-tendered-label");
    const submit = checkout.querySelector("#retail-submit");
    const submitLabel = submit.querySelector("[data-submit-label]");
    const change = checkout.querySelector("#retail-change");
    const presets = checkout.querySelector("#retail-cash-presets");
    const lineLimit = fallbackSelects.length;
    const resultLimit = 20;
    const cashFormat = /^(?:\d+(?:\.\d{0,2})?|\.\d{1,2})$/;
    let cashAmount = online?.checked ? "" : amount?.value;

    function formatCentavos(cents) {
        return (cents / 100n) + "." + (cents % 100n).toString().padStart(2, "0");
    }

    function toCentavos(value) {
        const [pesos, cents = ""] = value.split(".");
        return BigInt(pesos || "0") * 100n + BigInt(cents.padEnd(2, "0").slice(0, 2));
    }

    function money(centavos) {
        const [pesos, cents] = formatCentavos(centavos).split(".");
        return "₱" + pesos.replace(/\B(?=(\d{3})+(?!\d))/g, ",") + "." + cents;
    }

    function updateTotal() {
        let centavos = fallback ? 0n : toCentavos(checkout.elements.expectedTotal.value);
        let index = 0;
        for (const { product, productId, quantity, lineTotal } of cart.values()) {
            productId.name = "lines[" + index + "].ProductId";
            quantity.name = "lines[" + index + "].Quantity";
            index++;
            const validQuantity = /^[1-9][0-9]*$/.test(quantity.value) && Number(quantity.value) <= 2147483647;
            const subtotal = validQuantity ? toCentavos(product.price) * BigInt(quantity.value) : 0n;
            lineTotal.textContent = validQuantity ? money(subtotal) : "—";
            centavos += subtotal;
        }
        const total = formatCentavos(centavos);
        checkout.elements.expectedTotal.value = total;


        const divisor = 100n + vatPercent;
        const vat = (2n * centavos * vatPercent + divisor) / (2n * divisor);
        const summary = vatPercent > 0n
            ? "Total: " + money(centavos) + " (includes " + money(vat) + " VAT)"
            : "Total: " + money(centavos) + " (non-VAT)";
        if (totalLabel.textContent !== summary) totalLabel.textContent = summary;
        if (fallback) {
            emptyCart.hidden = cart.size > 0;
            cartTable.hidden = cart.size === 0;
            cartPages.hidden = cart.size === 0;
        }
        if (!amount) return;
        amount.min = online.checked ? "0" : total;
        if (online.checked) amount.value = total;
        change.hidden = online.checked || (fallback && cart.size === 0) || !cashFormat.test(amount.value);
        if (change.hidden) return;
        const difference = toCentavos(amount.value) - centavos;
        const label = difference < 0n ? "Short by " + money(-difference) : "Change due: " + money(difference);
        if (change.textContent !== label) change.textContent = label;
        change.classList.toggle("text-danger", difference < 0n);
    }

    function createLine(product, initialQuantity) {
        const row = cartTemplate.content.firstElementChild.cloneNode(true);
        const productId = row.querySelector("[data-product-id]");
        const quantity = row.querySelector("[data-product-quantity]");
        const lineTotal = row.querySelector("[data-line-total]");
        const remove = row.querySelector("[data-remove-product]");
        const name = product.name + " (" + product.sku + ")";
        row.querySelector("[data-product-label]").textContent = product.name;
        row.querySelector("[data-product-details]").textContent = product.sku + " · " + money(toCentavos(product.price)) + " each";
        productId.value = product.id;
        quantity.value = initialQuantity;
        quantity.max = String(product.max);
        quantity.dataset.valRange = product.max === 0 ? "This product is out of stock. Remove it to continue."
            : "Enter a quantity between 1 and " + product.max + " for " + product.name + ".";
        quantity.setAttribute("aria-label", "Quantity for " + name);
        remove.setAttribute("aria-label", "Remove " + name);
        remove.addEventListener("click", () => {
            row.remove();
            cart.delete(product.id);
            updateTotal();
            renderResults();
            searchStatus.textContent = "Removed " + product.name + ".";
            search.focus();
        });
        cart.set(product.id, { product, productId, quantity, lineTotal });
        cartBody.append(row);
    }

    function addProduct(product) {
        const existing = cart.get(product.id);
        if (product.max < 1 || (!existing && cart.size >= lineLimit)) return;
        if (existing) {
            const next = Math.max(0, Number(existing.quantity.value)) + 1;
            if (next > product.max) return;
            existing.quantity.value = String(next);
        } else {
            createLine(product, "1");
        }
        updateTotal();
        search.value = "";
        renderResults();
        searchStatus.textContent = "Added " + product.name + ".";
        search.focus();
    }

    function renderResults() {
        const term = search.value.trim().toLocaleLowerCase();
        const matches = term === "" ? [] : products.filter(product => product.searchText.includes(term));
        searchResults.hidden = matches.length === 0;
        searchResults.replaceChildren(...matches.slice(0, resultLimit).map(product => {
            const item = document.createElement("li");
            const button = document.createElement("button");
            const label = document.createElement("strong");
            const details = document.createElement("small");
            const selected = cart.get(product.id);
            button.type = "button";
            button.className = "list-group-item list-group-item-action text-start";
            button.disabled = product.max < 1 || (!selected && cart.size >= lineLimit) ||
                Boolean(selected && Number(selected.quantity.value) >= product.max);
            label.textContent = product.name;
            details.className = "d-block";
            details.textContent = product.sku + " · " + money(toCentavos(product.price)) +
                (product.max > 0 ? " · " + product.max + " available" : " · Out of stock");
            button.append(label, details);
            button.addEventListener("click", () => addProduct(product));
            item.className = "list-unstyled";
            item.append(button);
            return item;
        }));
        if (term === "") searchStatus.textContent = "Type to find products and add them to the sale.";
        else if (matches.length === 0) searchStatus.textContent = "No products match your search.";
        else if (cart.size >= lineLimit) searchStatus.textContent = "Maximum of " + lineLimit + " different products per sale.";
        else if (matches.length > resultLimit) searchStatus.textContent = "Showing " + resultLimit + " of " + matches.length + " matches. Refine the search to see other products.";
        else searchStatus.textContent = matches.length === 1 ? "1 product found." : matches.length + " products found.";
    }

    function showPaymentFields() {
        onlineDetails.hidden = !online.checked;
        reference.disabled = !online.checked;
        reference.required = online.checked;
        amount.readOnly = online.checked;
        presets.hidden = online.checked;
        amountLabel.textContent = online.checked ? "Online amount to verify (₱)" : "Cash received (₱)";
        submitLabel.textContent = online.checked ? "Record online payment" : "Complete cash sale";
        if (!online.checked) amount.value = cashAmount;
        updateTotal();
    }

    search?.addEventListener("input", renderResults);
    search?.addEventListener("keydown", event => {
        if (event.key === "Enter") event.preventDefault();
        if (event.key !== "ArrowDown") return;
        const first = searchResults.querySelector("button:not(:disabled)");
        if (!first) return;
        event.preventDefault();
        first.focus();
    });
    checkout.addEventListener("submit", event => {
        if (!fallback || cart.size > 0) return;
        event.preventDefault();
        searchStatus.textContent = "Add at least one product to complete the sale.";
        search.focus();
    });
    checkout.addEventListener("input", event => {
        if (event.target.matches("[data-product-quantity]")) renderResults();
        if (event.target === amount && !online.checked) cashAmount = amount.value;
        if (event.target.name) updateTotal();
    });
    reference?.addEventListener("paste", event => {
        const text = event.clipboardData?.getData("text");
        if (!text || reference.selectionStart !== 0 || reference.selectionEnd !== reference.value.length) return;
        const trimmed = text.replace(/^ +| +$/g, "");
        if (trimmed === text) return;
        event.preventDefault();
        reference.value = trimmed;
        reference.dispatchEvent(new Event("input", { bubbles: true }));
    });
    presets?.addEventListener("click", event => {
        const preset = event.target.closest("[data-cash-amount]")?.dataset.cashAmount;
        if (!preset || online.checked) return;
        if (preset !== "exact" && (amount.validity.badInput || (amount.value && !cashFormat.test(amount.value)))) {
            amount.focus();
            return;
        }
        cashAmount = preset === "exact"
            ? checkout.elements.expectedTotal.value
            : formatCentavos(toCentavos(amount.value) + BigInt(preset) * 100n);
        amount.value = cashAmount;
        amount.dispatchEvent(new Event("input", { bubbles: true }));
    });
    checkout.addEventListener("change", event => {
        if (event.target.name === "paymentMethod") showPaymentFields();
    });

    for (const select of fallbackSelects) {
        const product = catalog.get(select.value);
        if (!product) continue;
        const previousQuantity = select.closest(".retail-sale-line").querySelector('input[type="number"]').value;
        const line = cart.get(product.id);
        if (line) line.quantity.value = String(Number(line.quantity.value) + Number(previousQuantity));
        else createLine(product, previousQuantity);
    }
    if (fallback) {
        fallback.disabled = true;
        fallback.hidden = true;
        checkout.querySelector("#retail-product-picker").hidden = false;
    }
    totalLabel.hidden = false;
    if (amount) showPaymentFields();
    else updateTotal();
}