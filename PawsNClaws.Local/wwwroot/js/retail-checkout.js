const checkout = document.querySelector("#retail-checkout");
if (checkout) {
    const rows = [...checkout.querySelectorAll("[data-sale-line]")].map(element => {
        const select = element.querySelector("select");
        return {
            element,
            select,
            products: Array.from(select.options).slice(1).map(option => ({
                option,
                searchText: option.dataset.productSearch.toLocaleLowerCase()
            })),
            placeholder: select.options[0],
            quantity: element.querySelector('input[type="number"]'),
            filterPanel: element.querySelector("[data-product-filter]"),
            filter: element.querySelector('input[type="search"]'),
            feedback: element.querySelector("[data-product-result]")
        };
    });
    const add = document.querySelector("#retail-add-line");
    const totalLabel = document.querySelector("#retail-total");
    const vatPercent = BigInt(checkout.dataset.vatPercent);
    const online = document.querySelector("#retail-online");
    const onlineDetails = document.querySelector("#retail-online-details");
    const reference = document.querySelector("#retail-online-reference");
    const amount = document.querySelector("#retail-tendered");
    const amountLabel = document.querySelector("#retail-tendered-label");
    const submit = document.querySelector("#retail-submit");
    const change = document.querySelector("#retail-change");
    const presets = document.querySelector("#retail-cash-presets");
    let cashAmount = online.checked ? "" : amount.value;
    let visibleRows = rows.reduce((count, row, index) =>
        row.select.value || row.quantity.value ? index + 1 : count, 1);

    function showRows() {
        rows.forEach((row, index) => { row.element.hidden = index >= visibleRows; });
        add.hidden = visibleRows >= rows.length;
    }

    function updateTotal() {
        let centavos = 0n;
        for (const [index, row] of rows.entries()) {
            const product = row.select.selectedOptions[0];
            const quantity = row.quantity.value;
            row.select.required = index === 0 || Boolean(quantity);
            row.quantity.required = Boolean(row.select.value);
            if (!product?.dataset.price || !/^[1-9][0-9]*$/.test(quantity)) continue;
            centavos += toCentavos(product.dataset.price) * BigInt(quantity);
        }
        const total = formatCentavos(centavos);
        checkout.elements.expectedTotal.value = total;
        amount.min = online.checked ? "0" : total;
        if (online.checked) amount.value = total;
        const divisor = 100n + vatPercent;
        const vat = (2n * centavos * vatPercent + divisor) / (2n * divisor);
        totalLabel.textContent = vatPercent > 0n
            ? `Total: ${money(centavos)} (includes ${money(vat)} VAT)`
            : `Total: ${money(centavos)} (non-VAT)`;
        updateChange(centavos);
    }

    function formatCentavos(cents) {
        return (cents / 100n) + "." + (cents % 100n).toString().padStart(2, "0");
    }

    function toCentavos(value) {
        const [pesos, cents = ""] = value.split(".");
        return BigInt(pesos || "0") * 100n + BigInt(cents.padEnd(2, "0"));
    }

    function money(centavos) {
        const [pesos, cents] = formatCentavos(centavos).split(".");
        return "₱" + pesos.replace(/\B(?=(\d{3})+(?!\d))/g, ",") + "." + cents;
    }

    function updateChange(total) {
        const validAmount = /^(?:\d+(?:\.\d{0,2})?|\.\d{1,2})$/.test(amount.value);
        change.hidden = online.checked || !validAmount || !rows.some(row => row.select.value);
        if (change.hidden) return;
        const difference = toCentavos(amount.value) - total;
        const label = difference < 0n ? `Short by ${money(-difference)}` : `Change due: ${money(difference)}`;
        if (change.textContent !== label) change.textContent = label;
        change.classList.toggle("text-danger", difference < 0n);
    }

    function filterProducts(row) {
        const term = row.filter.value.trim().toLocaleLowerCase();
        const selected = row.select.value;
        const matches = row.products.filter(product => product.searchText.includes(term));
        const options = matches.map(product => product.option);
        if (selected && !options.some(option => option.value === selected)) {
            options.unshift(row.products.find(product => product.option.value === selected).option);
        }
        row.select.replaceChildren(row.placeholder, ...options);
        row.select.value = selected;
        row.feedback.textContent = !term ? "Type to filter the Product list."
            : matches.length === 0 ? "No matching products."
                : matches.length === 1 ? "1 match. Press Enter to select it."
                    : `${matches.length} matches in the Product list.`;
        return matches;
    }

    function updateSelectedProduct(row) {
        row.quantity.value = row.select.value ? row.quantity.value || "1" : "";
        if (row.select.value && row.filter.value) {
            row.filter.value = "";
            filterProducts(row);
        }
        updateTotal();
    }

    for (const row of rows) {
        row.filterPanel.hidden = false;
        row.filter.addEventListener("input", () => { filterProducts(row); });
        row.filter.addEventListener("keydown", event => {
            if (event.key !== "Enter") return;
            event.preventDefault();
            if (!row.filter.value.trim()) {
                row.select.focus();
                return;
            }
            const matches = filterProducts(row);
            if (matches.length === 1) {
                row.select.value = matches[0].option.value;
                updateSelectedProduct(row);
                row.quantity.focus();
            } else if (matches.length > 1) {
                row.select.focus();
            }
        });
        row.select.addEventListener("change", () => { updateSelectedProduct(row); });
    }

    add.addEventListener("click", () => {
        visibleRows++;
        showRows();
        rows[visibleRows - 1].filter.focus();
    });
    checkout.addEventListener("input", event => {
        if (event.target.name) updateTotal();
    });
    amount.addEventListener("input", () => {
        if (!online.checked) cashAmount = amount.value;
    });
    reference.addEventListener("paste", event => {
        const text = event.clipboardData?.getData("text");
        if (!text || reference.selectionStart !== 0 || reference.selectionEnd !== reference.value.length) return;
        const trimmed = text.replace(/^ +| +$/g, "");
        if (trimmed === text) return;
        event.preventDefault();
        reference.value = trimmed;
        reference.dispatchEvent(new Event("input", { bubbles: true }));
    });
    presets.addEventListener("click", event => {
        const preset = event.target.closest("[data-cash-amount]")?.dataset.cashAmount;
        if (!preset || online.checked) return;
        cashAmount = preset === "exact" ? checkout.elements.expectedTotal.value : preset;
        amount.value = cashAmount;
        updateTotal();
        amount.focus();
    });
    checkout.addEventListener("change", event => {
        if (event.target.name === "paymentMethod") showPaymentFields();
    });

    function showPaymentFields() {
        onlineDetails.hidden = !online.checked;
        reference.disabled = !online.checked;
        reference.required = online.checked;
        amount.readOnly = online.checked;
        presets.hidden = online.checked;
        amountLabel.textContent = online.checked ? "Online amount to verify (₱)" : "Cash received (₱)";
        submit.textContent = online.checked ? "Record online payment" : "Complete cash sale";
        if (!online.checked) amount.value = cashAmount;
        updateTotal();
    }

    totalLabel.hidden = false;
    showRows();
    showPaymentFields();
}
