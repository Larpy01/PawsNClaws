const receiptBack = document.querySelector("#receipt-back");
if (receiptBack && document.referrer) {
    const previous = new URL(document.referrer);
    if (previous.origin === window.location.origin && previous.pathname !== window.location.pathname) {
        receiptBack.href = previous.href;
    }
}
const printReceipt = document.querySelector("#print-receipt");
if (printReceipt) {
    printReceipt.hidden = false;
    printReceipt.addEventListener("click", () => window.print());
}