(() => {
    const container = document.querySelector("[data-featured-products-url]");
    if (!container) return;

    async function loadProducts() {
        const placeholder = container.querySelector("template");
        if (placeholder) container.replaceChildren(placeholder.content.cloneNode(true));
        container.setAttribute("aria-busy", "true");
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 10000);
        try {
            const response = await fetch(container.dataset.featuredProductsUrl, { signal: controller.signal });
            if (response.ok) {
                container.innerHTML = await response.text();
                return;
            }
        } catch {
            // The section's shop link remains available if the preview cannot load.
        } finally {
            clearTimeout(timeout);
            container.removeAttribute("aria-busy");
        }
        container.replaceChildren();
    }

    if (!("IntersectionObserver" in window)) {
        void loadProducts();
        return;
    }

    const observer = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting)) return;
        observer.disconnect();
        void loadProducts();
    }, { rootMargin: "200px" });
    observer.observe(container.closest("section"));
})();
