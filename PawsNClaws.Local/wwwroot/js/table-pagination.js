(() => {
    const pageSize = Number(document.currentScript.dataset.pageSize);
    if (!Number.isInteger(pageSize) || pageSize < 1) return;

    document.addEventListener("table-content-updated", event => paginate(event.target));
    paginate(document);

    function paginate(container) {
        for (const table of container.querySelectorAll("table:not([data-server-pagination], [data-client-pagination])")) {
            const rows = Array.from(table.tBodies).flatMap(body => Array.from(body.rows));
            table.dataset.clientPagination = "";

            const totalPages = Math.max(1, Math.ceil(rows.length / pageSize));
            const viewport = table.closest(".table-responsive, .job-order-table") ?? table;
            const controls = document.createElement("nav");
            const label = table.caption?.textContent.trim() || viewport.getAttribute("aria-label") || "Table";
            controls.className = "table-pagination";
            controls.setAttribute("aria-label", `${label} pages`);

            const previous = document.createElement("button");
            previous.type = "button";
            previous.textContent = "Previous";
            const next = document.createElement("button");
            next.type = "button";
            next.textContent = "Next";
            const status = document.createElement("span");
            status.setAttribute("role", "status");
            status.tabIndex = -1;
            if (totalPages === 1) controls.append(status);
            else controls.append(previous, status, next);
            viewport.after(controls);

            let page = 0;
            function render() {
                const start = page * pageSize;
                const end = Math.min(start + pageSize, rows.length);
                rows.forEach((row, index) => row.toggleAttribute("data-table-page-hidden", index < start || index >= end));
                previous.disabled = page === 0;
                next.disabled = page === totalPages - 1;
                status.textContent = rows.length > 0
                    ? `${start + 1}–${end} of ${rows.length} · Page ${page + 1} of ${totalPages}`
                    : "Page 1 of 1";
            }

            previous.addEventListener("click", () => {
                page--;
                render();
                if (previous.disabled) status.focus();
            });
            next.addEventListener("click", () => {
                page++;
                render();
                if (next.disabled) status.focus();
            });
            render();
        }
    }
})();
