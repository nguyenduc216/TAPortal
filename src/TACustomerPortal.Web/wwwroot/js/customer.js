"use strict";
// Full-page submits only (sign-in, sign-out): forms inside the portal shell are sent in the background by ta-shell.js.
document.addEventListener("submit", event => {
    if (!(event.target instanceof HTMLFormElement) || event.defaultPrevented) return;
    // Sent to a new tab (e.g. "Xem thử hóa đơn nháp"): this page stays, so its buttons stay usable.
    const target = event.submitter?.hasAttribute("formtarget") ? event.submitter.getAttribute("formtarget") : event.target.target;
    if (target && target !== "_self") return;
    event.target.setAttribute("aria-busy", "true");
    event.target.querySelectorAll("button[type=submit], button:not([type])").forEach(button => {
        button.disabled = true;
        button.dataset.pending = "true";
    });
});
window.addEventListener("pageshow", () => {
    document.querySelectorAll("button[data-pending]").forEach(button => {
        button.disabled = false;
        delete button.dataset.pending;
    });
    document.querySelectorAll("form[aria-busy]").forEach(form => form.removeAttribute("aria-busy"));
});
// Order form: add/remove item rows (names re-indexed for model binding) and a live total preview. The server recomputes
// every amount; this is display only. Delegated so it keeps working after soft navigation swaps the page.
const money = value => new Intl.NumberFormat("vi-VN").format(Math.round(value)) + " ₫";
// An empty line: no product, quantity 1, first tax rate.
const clearLine = row => {
    row.querySelectorAll("input").forEach(input => {
        input.value = input.hasAttribute("data-cp-qty") ? "1" : input.hasAttribute("data-cp-remember") ? "false" : "";
    });
    row.querySelectorAll("select").forEach(select => { select.selectedIndex = 0; });
    delete row.dataset.cpUsual;
    delete row.dataset.cpCatalog;
    row.querySelector("[data-cp-line-thumb]")?.setAttribute("hidden", "");
};
const reindexLines = table => table.querySelectorAll("tbody tr[data-cp-line]").forEach((row, index) =>
    row.querySelectorAll("[name^='Lines[']").forEach(input => { input.name = input.name.replace(/^Lines\[\d+\]/, `Lines[${index}]`); }));
// "Đơn giá đã gồm VAT" (PricesIncludeTax checkbox, default from Cài đặt thanh toán): including VAT the line total is
// qty × price; before VAT, VAT is added per line.
const includesTax = form => form.querySelector("[data-cp-prices-include-tax]")?.checked === true;
const ratePercent = code => Math.max(0, parseInt(code, 10) || 0);
// Catalogue and kept prices include VAT: before VAT the form offers the whole price before VAT (OrderMath.ShownBeforeTax).
const shownPrice = (form, withTax, code) => includesTax(form) ? withTax : Math.round(withTax * 100 / (100 + ratePercent(code)));
// Unit price: the visible box shows 2.000.000 (vi-VN thousands dots); the hidden [data-cp-price] input carries the plain
// number the server binds and the rest of this script reads. Typing keeps the caret after the same digit.
const groupDigits = digits => digits ? new Intl.NumberFormat("vi-VN").format(Number(digits)) : "";
const syncPriceViews = form => form.querySelectorAll("tr[data-cp-line]").forEach(row => {
    const view = row.querySelector("[data-cp-price-view]"), price = row.querySelector("[data-cp-price]");
    if (view && price && view !== document.activeElement) view.value = groupDigits(price.value.replace(/\D/g, ""));
});
document.addEventListener("input", event => {
    const view = event.target;
    if (!view.matches?.("[data-cp-price-view]")) return;
    const caret = view.selectionStart ?? view.value.length;
    const digitsAfter = view.value.slice(caret).replace(/\D/g, "").length;
    const digits = view.value.replace(/\D/g, "").replace(/^0+(?=\d)/, "").slice(0, 15);
    view.value = groupDigits(digits);
    let pos = view.value.length, seen = 0;
    while (pos > 0 && seen < digitsAfter) { pos--; if (/\d/.test(view.value[pos])) seen++; }
    view.setSelectionRange(pos, pos);
    // Order lines (in a row) and the product form (in the box's wrap) both keep the hidden number next to the box.
    const price = (view.closest(".cp-input-wrap") ?? view.closest("tr"))?.querySelector("[data-cp-price]");
    if (price) price.value = digits;
}, true);
// Product form (operator 2026-12-01): the price's label follows "Đơn giá đã gồm VAT".
document.addEventListener("change", event => {
    if (!event.target.matches?.("[data-cp-product-includes-tax]")) return;
    const label = event.target.form?.querySelector("[data-cp-product-price-label]");
    if (label) label.textContent = event.target.checked ? "Đơn giá gồm VAT (₫)" : "Đơn giá chưa VAT (₫)";
});
// Product form (operator 2026-12-03): "QR và trang bán hàng" ticked shows the QR part, else the explanation.
document.addEventListener("change", event => {
    if (!event.target.matches?.("[data-cp-sale-switch]")) return;
    const card = event.target.closest("[data-cp-product-sale]");
    card?.querySelector("[data-cp-sale-on]")?.toggleAttribute("hidden", !event.target.checked);
    card?.querySelector("[data-cp-sale-off]")?.toggleAttribute("hidden", event.target.checked);
});
const updateTotals = form => {
    syncPriceViews(form);
    let total = 0;
    form.querySelectorAll("tr[data-cp-line]").forEach(row => {
        const qty = parseFloat(row.querySelector("[data-cp-qty]")?.value) || 0;
        const typed = parseFloat(row.querySelector("[data-cp-price]")?.value) || 0;
        const rate = ratePercent(row.querySelector("[data-cp-tax]")?.value);
        // Including VAT the customer pays exactly qty × price (OrderMath.LineWithTax); before tax, tax is added per line.
        const before = Math.round(qty * typed);
        const line = includesTax(form) ? before : before + Math.round(before * rate / 100);
        total += line;
        const cell = row.querySelector("[data-cp-line-total]");
        if (cell) cell.textContent = line > 0 ? money(line) : "—";
    });
    const out = form.querySelector("[data-cp-order-total]");
    if (out) out.textContent = total > 0 ? money(total) : "—";
};
document.addEventListener("click", event => {
    const add = event.target.closest("[data-cp-add-line]");
    const remove = event.target.closest("[data-cp-remove-line]");
    const form = event.target.closest("form[data-cp-order-form]");
    if (!form || (!add && !remove)) return;
    const table = form.querySelector("#orderLines");
    const rows = table.querySelectorAll("tbody tr[data-cp-line]");
    if (add) {
        if (rows.length >= 50) return;
        const clone = rows[rows.length - 1].cloneNode(true);
        clearLine(clone);
        table.querySelector("tbody").appendChild(clone);
        clone.querySelector("input:not([type=hidden])")?.focus();
    } else if (rows.length > 1) {
        remove.closest("tr").remove();
    } else {
        clearLine(rows[0]);
    }
    reindexLines(table);
    updateTotals(form);
});
document.addEventListener("input", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (form) updateTotals(form);
});
// Order form, product catalogue: "Chọn sản phẩm" opens a grid of the active products (image, name, price); a click adds
// the product as a line, or one more of it. The price offered is the one kept for the selected customer, else the
// catalogue price (both include VAT). On save, product lines whose price differs from that usual price ask whether to keep
// the new price for this customer (RememberPrice); the server stores the ones ticked.
const readJson = (form, selector, fallback) => { try { return JSON.parse(form.querySelector(selector)?.textContent || ""); } catch { return fallback; } };
const productsOf = form => form._cpProducts ??= readJson(form, "script[data-cp-products]", []);
const buyerPricesOf = form => form._cpBuyerPrices ??= readJson(form, "script[data-cp-buyer-prices]", {});
const usualPrice = (form, product) => buyerPricesOf(form)[product.id] ?? product.price;
const lineProduct = row => row.querySelector("[data-cp-product-id]")?.value || "";
const renderProducts = (form, filter = "") => {
    const grid = form.querySelector("[data-cp-products-grid]");
    if (!grid) return;
    const words = filter.trim().toLowerCase();
    const picked = new Set([...form.querySelectorAll("tr[data-cp-line]")].map(lineProduct));
    const cards = productsOf(form).filter(p => !words || p.name.toLowerCase().includes(words)).map(p => {
        const card = document.createElement("button");
        card.type = "button";
        card.className = "cp-product-card" + (picked.has(p.id) ? " is-picked" : "");
        card.dataset.cpPick = p.id;
        const pic = document.createElement("span");
        pic.className = "cp-product-card__img";
        if (p.image) { const img = document.createElement("img"); img.src = p.image; img.alt = ""; img.loading = "lazy"; pic.append(img); }
        else pic.textContent = p.name.slice(0, 1).toUpperCase();
        const name = document.createElement("strong");
        name.textContent = p.name;
        const price = document.createElement("span");
        price.className = "cp-product-card__price";
        const usual = usualPrice(form, p);
        price.textContent = money(usual) + (p.unit ? " / " + p.unit : "");
        card.append(pic, name, price);
        if (usual !== p.price) { const tag = document.createElement("span"); tag.className = "cp-badge cp-badge--gold"; tag.textContent = "Giá riêng"; card.append(tag); }
        return card;
    });
    if (cards.length) grid.replaceChildren(...cards); else grid.textContent = "Không có sản phẩm phù hợp.";
};
const fillLine = (form, row, p) => {
    const set = (selector, value) => { const el = row.querySelector(selector); if (el) el.value = value; };
    const usual = shownPrice(form, usualPrice(form, p), p.tax);
    set("[name$='.ItemName']", p.name);
    set("[name$='.UnitName']", p.unit || "");
    set("[data-cp-qty]", "1");
    set("[data-cp-price]", String(usual));
    set("[data-cp-tax]", p.tax);
    set("[data-cp-product-id]", p.id);
    set("[data-cp-remember]", "false");
    row.dataset.cpUsual = String(usual);
    row.dataset.cpCatalog = String(shownPrice(form, p.price, p.tax));
    const thumb = row.querySelector("[data-cp-line-thumb]");
    if (thumb) {
        thumb.removeAttribute("hidden");
        if (p.image) { const img = document.createElement("img"); img.src = p.image; img.alt = ""; thumb.replaceChildren(img); }
    }
};
// Typed names (operator 2026-12-01): a line whose name is a product's (spaces and case ignored, as OrdersController.ProductKey)
// takes that product's unit, price and tax, keeping its quantity; a line renamed away from its product is no longer linked
// to it, and on save a name found nowhere becomes a new product.
const productKey = name => (name || "").trim().split(/\s+/).join(" ").toLowerCase();
const matchTypedName = (form, row) => {
    const name = row.querySelector("[data-cp-item-name]");
    if (!name) return;
    const key = productKey(name.value);
    const p = key ? productsOf(form).find(x => productKey(x.name) === key) : null;
    if (p) {
        if (lineProduct(row) === p.id) return;
        const qty = row.querySelector("[data-cp-qty]")?.value;
        fillLine(form, row, p);
        if (qty && parseFloat(qty) > 0) row.querySelector("[data-cp-qty]").value = qty;
    } else if (lineProduct(row)) {
        row.querySelector("[data-cp-product-id]").value = "";
        delete row.dataset.cpUsual;
        delete row.dataset.cpCatalog;
        row.querySelector("[data-cp-line-thumb]")?.setAttribute("hidden", "");
    } else return;
    updateTotals(form);
};
document.addEventListener("change", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (form && event.target.matches("[data-cp-item-name]")) matchTypedName(form, event.target.closest("tr"));
});
// A name picked from the suggestions arrives without typing (no inputType, or a replacement): fill the line at once.
document.addEventListener("input", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (form && event.target.matches("[data-cp-item-name]") && (!event.inputType || event.inputType === "insertReplacementText"))
        matchTypedName(form, event.target.closest("tr"));
});
const pickProduct = (form, id) => {
    const p = productsOf(form).find(x => x.id === id);
    const table = form.querySelector("#orderLines");
    if (!p || !table) return;
    const rows = [...table.querySelectorAll("tbody tr[data-cp-line]")];
    const same = rows.find(r => lineProduct(r) === id);
    if (same) {
        const qty = same.querySelector("[data-cp-qty]");
        qty.value = String((parseFloat(qty.value) || 0) + 1);
    } else {
        let row = rows.find(r => !r.querySelector("[name$='.ItemName']")?.value && !r.querySelector("[data-cp-price]")?.value);
        if (!row) {
            if (rows.length >= 50) return;
            row = rows[rows.length - 1].cloneNode(true);
            clearLine(row);
            table.querySelector("tbody").appendChild(row);
            reindexLines(table);
        }
        fillLine(form, row, p);
    }
    delete form.dataset.cpPricesAsked;
    updateTotals(form);
    renderProducts(form, form.querySelector("[data-cp-products-filter]")?.value || "");
};
document.addEventListener("click", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (!form) return;
    if (event.target.closest("[data-cp-open-products]")) {
        const dialog = form.querySelector("[data-cp-products-dialog]");
        renderProducts(form);
        dialog?.showModal();
    } else if (event.target.closest("[data-cp-pick]")) {
        pickProduct(form, event.target.closest("[data-cp-pick]").dataset.cpPick);
    } else if (event.target.closest("[data-cp-dialog-close]")) {
        event.target.closest("dialog")?.close();
    } else if (event.target.closest("[data-cp-remember-confirm]")) {
        const dialog = event.target.closest("dialog");
        const rows = form.querySelectorAll("tr[data-cp-line]");
        dialog.querySelectorAll("input[data-cp-remember-row]").forEach(box => {
            const hidden = rows[Number(box.dataset.cpRememberRow)]?.querySelector("[data-cp-remember]");
            if (hidden) hidden.value = box.checked ? "true" : "false";
        });
        dialog.close();
        form.dataset.cpPricesAsked = "true";
        form.requestSubmit(form.querySelector("button[type=submit]"));
    }
});
document.addEventListener("input", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (!form) return;
    if (event.target.matches("[data-cp-products-filter]")) renderProducts(form, event.target.value);
    // A changed price asks again on the next save.
    if (event.target.matches("[data-cp-price]")) delete form.dataset.cpPricesAsked;
});
// Another customer: their kept prices replace the prices of product lines still at the previous usual price.
document.addEventListener("change", async event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (!form || !event.target.matches("[data-cp-contact]")) return;
    let prices = {};
    if (event.target.value) {
        try {
            const url = new URL(form.dataset.cpPricesUrl, location.href);
            url.searchParams.set("contactId", event.target.value);
            const response = await fetch(url, { headers: { Accept: "application/json" }, credentials: "same-origin" });
            if (response.ok) prices = await response.json();
        } catch { /* keep the catalogue prices */ }
    }
    form._cpBuyerPrices = prices;
    form.querySelectorAll("tr[data-cp-line]").forEach(row => {
        const p = productsOf(form).find(x => x.id === lineProduct(row));
        if (!p) return;
        const price = row.querySelector("[data-cp-price]");
        const next = shownPrice(form, usualPrice(form, p), row.querySelector("[data-cp-tax]")?.value ?? p.tax);
        if (Number(price.value) === Number(row.dataset.cpUsual)) price.value = String(next);
        row.dataset.cpUsual = String(next);
    });
    delete form.dataset.cpPricesAsked;
    updateTotals(form);
});
// "Đơn giá đã gồm VAT" switched: the totals are recomputed from the prices as typed; product lines still at their usual
// price follow the new mode (the catalogue price with or without VAT).
document.addEventListener("change", event => {
    const form = event.target.closest?.("form[data-cp-order-form]");
    if (!form || !event.target.matches("[data-cp-prices-include-tax]")) return;
    const on = includesTax(form);
    const head = form.querySelector("[data-cp-price-head]");
    if (head) head.textContent = on ? "Đơn giá gồm VAT (₫)" : "Đơn giá chưa VAT (₫)";
    const hint = form.querySelector("[data-cp-vat-hint]");
    if (hint?.firstChild?.nodeType === Node.TEXT_NODE)
        hint.firstChild.textContent = (on ? "Khách trả đúng số lượng × đơn giá; VAT được tách ra từ đơn giá." : "Đơn giá chưa gồm VAT; VAT được cộng thêm vào thành tiền.") + " Mặc định theo ";
    form.querySelectorAll("tr[data-cp-line]").forEach(row => {
        const p = productsOf(form).find(x => x.id === lineProduct(row));
        if (!p) return;
        const code = row.querySelector("[data-cp-tax]")?.value ?? p.tax;
        const price = row.querySelector("[data-cp-price]");
        const next = shownPrice(form, usualPrice(form, p), code);
        if (Number(price.value) === Number(row.dataset.cpUsual)) price.value = String(next);
        row.dataset.cpUsual = String(next);
        row.dataset.cpCatalog = String(shownPrice(form, p.price, code));
    });
    delete form.dataset.cpPricesAsked;
    updateTotals(form);
});
// Save: product lines of a named customer whose price differs from the usual one → ask which prices to keep. Capture
// phase, before ta-shell.js sends the form in the background.
document.addEventListener("submit", event => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement) || !form.matches("[data-cp-order-form]") || form.dataset.cpPricesAsked === "true") return;
    const contact = form.querySelector("[data-cp-contact]");
    const rows = [...form.querySelectorAll("tr[data-cp-line]")];
    rows.forEach(r => { const h = r.querySelector("[data-cp-remember]"); if (h) h.value = "false"; });
    if (!contact?.value) return;
    const changed = rows.map((row, index) => ({ row, index })).filter(({ row }) => {
        const price = row.querySelector("[data-cp-price]")?.value;
        return lineProduct(row) && price !== "" && row.dataset.cpUsual !== undefined && Number(price) !== Number(row.dataset.cpUsual);
    });
    const dialog = form.querySelector("[data-cp-remember-dialog]");
    if (!changed.length || !dialog) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    dialog.querySelector("[data-cp-remember-buyer]").textContent = contact.selectedOptions[0]?.textContent || "";
    dialog.querySelector("[data-cp-remember-list]").replaceChildren(...changed.map(({ row, index }) => {
        const label = document.createElement("label");
        label.className = "cp-check cp-remember-row";
        const box = document.createElement("input");
        box.type = "checkbox";
        box.checked = true;
        box.dataset.cpRememberRow = String(index);
        const text = document.createElement("span");
        const name = document.createElement("strong");
        name.textContent = row.querySelector("[name$='.ItemName']")?.value || "";
        const detail = document.createElement("span");
        detail.className = "cp-muted";
        detail.style.display = "block";
        const usual = Number(row.dataset.cpUsual), catalog = Number(row.dataset.cpCatalog);
        detail.textContent = `${money(usual)} → ${money(Number(row.querySelector("[data-cp-price]").value))}` + (catalog !== usual ? ` (giá danh mục ${money(catalog)})` : "");
        text.append(name, detail);
        label.append(box, text);
        return label;
    }));
    dialog.showModal();
}, true);
// Order details: while the QR is open, poll the order status and reload when a payment arrives.
let pollTimer = null;
const startPolling = () => {
    clearInterval(pollTimer);
    const box = document.querySelector("[data-cp-poll]");
    if (!box) return;
    pollTimer = setInterval(async () => {
        if (!document.body.contains(box)) { clearInterval(pollTimer); return; }
        try {
            const response = await fetch(box.dataset.cpPoll, { headers: { Accept: "application/json" }, credentials: "same-origin" });
            if (!response.ok) return;
            const state = await response.json();
            if (state.status !== box.dataset.cpPollStatus || String(state.paid) !== box.dataset.cpPollPaid) location.reload();
        } catch { /* network hiccup: try again on the next tick */ }
    }, 10000);
};
// "Thu gộp công nợ": number the ticked orders top to bottom (the order the money pays them) and show their total; ↑ ↓ move a row.
const debtTotals = list => {
    const money = new Intl.NumberFormat("vi-VN");
    let n = 0, sum = 0;
    list.querySelectorAll("[data-cp-debt]").forEach(row => {
        const box = row.querySelector("input[type=checkbox]");
        const on = box && box.checked && !box.disabled;
        row.querySelector("[data-cp-debt-position]").textContent = on ? String(++n) : "";
        if (on) sum += Number(row.dataset.cpDue) || 0;
    });
    const form = list.closest("form");
    form?.querySelector("[data-cp-debt-count]")?.replaceChildren(String(n));
    form?.querySelector("[data-cp-debt-total]")?.replaceChildren(money.format(sum) + " ₫");
    const amount = form?.querySelector("[data-cp-debt-amount]");
    if (amount) { amount.placeholder = String(sum); amount.max = String(sum); }
};
document.addEventListener("click", e => {
    const move = e.target.closest("[data-cp-move]");
    if (!move) return;
    const row = move.closest("[data-cp-debt]");
    const other = move.dataset.cpMove === "up" ? row.previousElementSibling : row.nextElementSibling;
    if (!other) return;
    if (move.dataset.cpMove === "up") other.before(row); else other.after(row);
    move.focus();
    debtTotals(row.closest("[data-cp-debts]"));
});
document.addEventListener("change", e => { const list = e.target.closest("[data-cp-debts]"); if (list) debtTotals(list); });
const initPage = () => {
    document.querySelectorAll("[data-cp-debts]").forEach(debtTotals);
    document.querySelectorAll("form[data-cp-order-form]").forEach(updateTotals);
    startPolling();
};
document.addEventListener("ta:load", initPage);
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initPage); else initPage();
// Account menu (<details>): close after navigation, on outside click and on Escape.
const closeMenus = except => document.querySelectorAll("details[data-cp-menu][open]").forEach(menu => { if (menu !== except) menu.open = false; });
document.addEventListener("ta:load", () => closeMenus(null));
document.addEventListener("click", event => closeMenus(event.target.closest("details[data-cp-menu]")));
document.addEventListener("keydown", event => { if (event.key === "Escape") closeMenus(null); });

// Bank linking: a bank logo opens the partner's linking popup (its web SDK) instead of the step-by-step form. The server
// opens the session (LinkSession: SDK URL + script); on success the hidden Sync form adds the new account to the list.
// Capture phase, so the shell's soft navigation never follows the logo's fallback link.
const sdkScripts = {};
const loadBankLinkSdk = src => sdkScripts[src] ??= new Promise((resolve, reject) => {
    const tag = document.createElement("script");
    tag.src = src;
    tag.async = true;
    tag.onload = () => window.TingeeBankLink ? resolve(window.TingeeBankLink) : reject(new Error("load"));
    tag.onerror = () => { delete sdkScripts[src]; reject(new Error("load")); };
    document.head.appendChild(tag);
});
document.addEventListener("click", event => {
    const logo = event.target.closest("[data-cp-banklink] [data-cp-bank]");
    if (!logo || event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault();
    event.stopPropagation();
    const card = logo.closest(".cp-card");
    const done = card.querySelector("[data-cp-banklink-done]");
    const status = card.querySelector("[data-cp-banklink-status]");
    const say = (text, tone) => {
        status.hidden = false;
        status.classList.toggle("cp-alert", tone === "error");
        status.querySelector("[data-cp-banklink-text]").textContent = text;
    };
    if (card.dataset.busy === "true") return;
    card.dataset.busy = "true";
    card.querySelectorAll("[data-cp-bank]").forEach(a => a.removeAttribute("aria-current"));
    logo.setAttribute("aria-current", "true");
    say("Đang mở cửa sổ liên kết " + logo.title + "…");
    const body = new FormData(done);
    body.set("bin", logo.dataset.cpBank);
    fetch(logo.closest("[data-cp-banklink]").dataset.cpBanklink, { method: "POST", body, credentials: "same-origin", headers: { "Accept": "application/json" } })
        .then(r => r.json())
        .then(s => {
            // SELLER-CONSENT-OTP: the bank consent is confirmed by Zalo OTP first; go there.
            if (!s.ok && s.consentUrl) { window.location.assign(s.consentUrl); return; }
            if (!s.ok) throw new Error(s.error);
            return loadBankLinkSdk(s.script).then(sdk => {
                const color = getComputedStyle(document.documentElement).getPropertyValue("--cp-blue-600").trim() || "#206bc4";
                let linked = false;
                sdk.Setup({
                    size: "medium",
                    theme: { primaryColor: color },
                    onSuccess: () => { linked = true; say("Liên kết thành công, đang cập nhật danh sách tài khoản…"); done.requestSubmit(); },
                    onFailed: d => say("Liên kết không thành công" + (d && d.errorMessage ? ": " + d.errorMessage : ".") + " Bạn có thể chọn lại ngân hàng để thử lại.", "error"),
                    onCancelled: () => say("Đã đóng cửa sổ liên kết, chưa có tài khoản nào được thêm."),
                    onError: () => say("Cửa sổ liên kết gặp lỗi. Vui lòng thử lại sau.", "error"),
                    onClose: () => { if (!linked) delete card.dataset.busy; }
                });
                sdk.Url.Open(s.url);
                say("Hoàn tất các bước trong cửa sổ liên kết " + logo.title + ".");
            });
        })
        .catch(e => say(e.message && e.message !== "load" ? e.message : "Không mở được cửa sổ liên kết. Vui lòng thử lại.", "error"))
        .finally(() => { if (status.classList.contains("cp-alert")) delete card.dataset.busy; });
}, true);
// QR lifetime (_QrLifetime partial): shows the total of days/hours/minutes as it is typed. The server adds them up again.
document.addEventListener("input", event => {
    const box = event.target.closest("[data-cp-duration]");
    const total = box?.parentElement.querySelector("[data-cp-duration-total]");
    if (!total) return;
    const [d, h, m] = [...box.querySelectorAll("input")].map(i => Math.max(0, parseInt(i.value, 10) || 0));
    const parts = [d && d + " ngày", h && h + " giờ", m && m + " phút"].filter(Boolean);
    const minutes = d * 1440 + h * 60 + m;
    total.textContent = (parts.length ? parts.join(" ") : "0 phút") + (minutes > 43200 ? " (quá 30 ngày)" : minutes < 1 ? " (tối thiểu 1 phút)" : "");
});// Tax code lookup (sign-up and buyer forms): fills the registered name and address of an enterprise tax code. "Tra cứu"
// replaces the fields; leaving the tax code field only fills fields that are still empty.
const taxLookup = (button, overwrite) => {
    const field = button.closest(".cp-field");
    const input = field?.querySelector("[data-cp-tax-input]");
    const msg = field?.querySelector("[data-cp-tax-msg]");
    const code = (input?.value || "").replace(/\s+/g, "");
    if (!input || !msg) return;
    const say = (text, tone) => { msg.textContent = text; msg.classList.toggle("is-ok", tone === "ok"); msg.classList.toggle("is-error", tone === "error"); };
    if (!/^\d{10}(-\d{3})?$/.test(code)) { if (overwrite) say("Chỉ tra cứu được mã số thuế doanh nghiệp 10 chữ số (hoặc 10-3).", "error"); return; }
    if (button.dataset.busy === code) return;
    button.dataset.busy = code;
    button.disabled = true;
    say("Đang tra cứu mã số thuế…");
    fetch(button.dataset.cpTaxLookup + "?code=" + encodeURIComponent(code), { credentials: "same-origin", headers: { Accept: "application/json" } })
        .then(r => r.ok ? r.json() : Promise.reject(new Error(r.status === 429 ? "Bạn tra cứu quá nhanh, vui lòng đợi một chút." : "Tạm thời chưa tra cứu được. Vui lòng nhập tay.")))
        .then(s => {
            if (!s.ok) { say(s.message, "error"); return; }
            const form = button.closest("form");
            [[button.dataset.cpFillName, s.name], [button.dataset.cpFillAddress, s.address]].forEach(([selector, value]) => {
                const target = selector && value ? form.querySelector(selector) : null;
                if (target && (overwrite || !target.value.trim())) { target.value = value; target.dispatchEvent(new Event("change", { bubbles: true })); }
            });
            say(s.message + " " + s.name, "ok");
        })
        .catch(e => say(e.message, "error"))
        .finally(() => { button.disabled = false; delete button.dataset.busy; });
};
document.addEventListener("click", event => {
    const button = event.target.closest("[data-cp-tax-lookup]");
    if (button) taxLookup(button, true);
});
document.addEventListener("change", event => {
    if (!event.target.matches("[data-cp-tax-input]")) return;
    const button = event.target.closest(".cp-field")?.querySelector("[data-cp-tax-lookup]");
    if (button && !button.closest("[data-cp-when]")?.hidden) taxLookup(button, false);
});
// Buyer form: fields follow the chosen buyer type (data-cp-when="BUSINESS HOUSEHOLD" shows a block only for those types;
// data-cp-required-when marks inputs required only for those types). The server applies the same rules.
const applyBuyerType = root => {
    const type = root.querySelector("input[name='BuyerType']:checked")?.value || "";
    root.querySelectorAll("[data-cp-when]").forEach(el => { el.hidden = !el.dataset.cpWhen.split(" ").includes(type); });
    root.querySelectorAll("[data-cp-required-when]").forEach(el => { el.required = el.dataset.cpRequiredWhen.split(" ").includes(type); });
    root.querySelectorAll("[data-cp-label-when]").forEach(el => { el.classList.toggle("is-required", el.dataset.cpLabelWhen.split(" ").includes(type)); });
};
const initBuyerForms = () => document.querySelectorAll("[data-cp-buyer-form]").forEach(applyBuyerType);
document.addEventListener("change", event => {
    const root = event.target.matches("input[name='BuyerType']") && event.target.closest("[data-cp-buyer-form]");
    if (root) applyBuyerType(root);
});
document.addEventListener("ta:load", initBuyerForms);
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initBuyerForms); else initBuyerForms();

// Public payment page (/pay/{token}): countdown to the QR expiry. The server's clock is the reference (data-cp-countdown-now),
// so a wrong device clock does not shorten it; at zero the page reloads and the server shows the expired state.
const startCountdowns = () => document.querySelectorAll("[data-cp-countdown]").forEach(box => {
    if (box.dataset.cpTicking) return;
    box.dataset.cpTicking = "1";
    const end = Date.parse(box.dataset.cpCountdown);
    const skew = Date.now() - Date.parse(box.dataset.cpCountdownNow || new Date().toISOString());
    const out = box.querySelector("[data-cp-countdown-value]");
    const two = n => String(n).padStart(2, "0");
    const tick = () => {
        const left = Math.max(0, Math.floor((end - (Date.now() - skew)) / 1000));
        const days = Math.floor(left / 86400), h = Math.floor(left % 86400 / 3600), m = Math.floor(left % 3600 / 60), s = left % 60;
        out.textContent = (days ? days + " ngày " : "") + two(h) + ":" + two(m) + ":" + two(s);
        box.classList.toggle("is-ending", left > 0 && left < 300);
        if (left > 0) return;
        clearInterval(timer);
        box.classList.add("is-over");
        out.textContent = "Đã hết hạn";
        // A page rendered by a POST (Zalo sign-in QR) must not reload: that would resend the form.
        if (box.dataset.cpCountdownStay === undefined) setTimeout(() => location.reload(), 2500);
    };
    const timer = setInterval(tick, 1000);
    tick();
});
// Forms whose small save button only appears once a field differs from what is stored (data-cp-saved).
const syncDirty = form => {
    const dirty = [...form.querySelectorAll("[data-cp-saved]")].some(i => i.value.trim() !== (i.dataset.cpSaved || ""));
    // After a refused save (validation messages shown) the button stays, so the corrected values can be sent again.
    const invalid = !!form.querySelector(".field-validation-error, .validation-summary-errors");
    form.querySelectorAll("[data-cp-dirty-save]").forEach(b => { b.hidden = !dirty && !invalid; });
};
const initDirtyForms = () => document.querySelectorAll("form[data-cp-dirty-form]").forEach(syncDirty);
document.addEventListener("input", event => { const form = event.target.closest?.("form[data-cp-dirty-form]"); if (form) syncDirty(form); });
// The tax code lookup fills the name without an input event: re-check once it answered.
document.addEventListener("click", event => {
    const form = event.target.closest("form[data-cp-dirty-form]");
    if (form && event.target.closest("[data-cp-tax-lookup]")) setTimeout(() => syncDirty(form), 1500);
});
document.addEventListener("change", event => { const form = event.target.closest?.("form[data-cp-dirty-form]"); if (form) setTimeout(() => syncDirty(form), 1500); });
// Order list: a long description shows one line; tapping it opens or closes the rest.
document.addEventListener("click", event => {
    const text = event.target.closest("[data-cp-clamp]");
    if (!text) return;
    const open = text.classList.toggle("is-open");
    text.setAttribute("aria-expanded", open ? "true" : "false");
});
// Order details: copy the payment page link.
document.addEventListener("click", event => {
    const button = event.target.closest("[data-cp-copy]");
    const source = button?.closest("[data-cp-paylink]")?.querySelector("[data-cp-copy-source]");
    if (!source) return;
    const done = () => { const text = button.querySelector("span"); if (text) { text.textContent = "Đã sao chép"; setTimeout(() => { text.textContent = "Sao chép"; }, 2000); } };
    if (navigator.clipboard) navigator.clipboard.writeText(source.value).then(done, () => { source.select(); });
    else { source.select(); document.execCommand?.("copy"); done(); }
});
// Standard ZNS templates: copy one part (title, paragraph, row, parameters JSON) to paste into Zalo's template editor.
document.addEventListener("click", event => {
    const button = event.target.closest("[data-cp-copy-value]");
    if (!button) return;
    const value = button.getAttribute("data-cp-copy-value") ?? "";
    const text = button.querySelector("span");
    const label = button.dataset.cpCopyLabel ??= text?.textContent ?? "";
    const done = () => { if (text) { text.textContent = "Đã sao chép"; setTimeout(() => { text.textContent = label; }, 2000); } };
    if (navigator.clipboard) { navigator.clipboard.writeText(value).then(done, () => {}); return; }
    const area = document.createElement("textarea");
    area.value = value; area.setAttribute("readonly", ""); area.style.position = "fixed"; area.style.opacity = "0";
    document.body.appendChild(area); area.select(); document.execCommand?.("copy"); area.remove(); done();
});
// Zalo OA card: "Dùng tham số chuẩn" fills the parameters JSON of the standard payment template.
document.addEventListener("click", event => {
    const button = event.target.closest("[data-cp-zns-fill]");
    const target = button && document.getElementById(button.getAttribute("data-cp-zns-target") ?? "");
    if (!target) return;
    target.value = button.getAttribute("data-cp-zns-fill") ?? "";
    target.dispatchEvent(new Event("input", { bubbles: true }));
    target.focus();
});
// Zalo OA card, "Kiểm tra mẫu với Zalo" result: write the checked template id and the chosen parameter values into the channel.
document.addEventListener("click", event => {
    const button = event.target.closest("[data-cp-zns-apply]");
    const panel = button?.closest("[data-cp-zns-check]");
    if (!panel) return;
    const data = document.getElementById(panel.getAttribute("data-cp-zns-target") ?? "");
    const id = document.getElementById(panel.getAttribute("data-cp-zns-id-target") ?? "");
    const map = {};
    let missing = null;
    panel.querySelectorAll("select[data-cp-zns-param]").forEach(select => {
        if (select.value) map[select.getAttribute("data-cp-zns-param")] = select.value;
        else missing ??= select;
    });
    if (missing) { missing.focus(); missing.reportValidity?.(); return; }
    if (id) { id.value = panel.getAttribute("data-cp-zns-id") ?? id.value; id.dispatchEvent(new Event("input", { bubbles: true })); }
    if (data) { data.value = JSON.stringify(map); data.dispatchEvent(new Event("input", { bubbles: true })); data.focus(); }
    const text = button.querySelector("span");
    if (text) text.textContent = "Đã điền, bấm Lưu kênh";
});
// Logo pickers: preview the chosen file before saving.
document.addEventListener("change", event => {
    if (!event.target.matches?.("input[type=file][data-cp-logo-input]")) return;
    const file = event.target.files?.[0];
    const box = event.target.closest("[data-cp-logo-picker]");
    const img = box?.querySelector("[data-cp-logo-preview]");
    if (!file || !img) return;
    img.src = URL.createObjectURL(file);
    img.hidden = false;
    box.querySelector("[data-cp-logo-empty]")?.setAttribute("hidden", "");
});
// Status cards that slide on phones: bring the selected one into view without scrolling the page.
const showCurrentStat = () => document.querySelectorAll(".cp-stats").forEach(row => {
    const current = row.querySelector("[aria-current=page]");
    if (current && row.scrollWidth > row.clientWidth) row.scrollLeft = current.offsetLeft - row.offsetLeft - 12;
});
const initPayPage = () => { startCountdowns(); initDirtyForms(); showCurrentStat(); };
document.addEventListener("ta:load", initPayPage);
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initPayPage); else initPayPage();

// Sign-up (operator 2026-11-12): "Cá nhân" makes the tax code optional, hides the lookup and calls the name "Họ và tên".
// The server applies the same rules.
const applySignupType = form => {
    const individual = form.querySelector("input[name='CustomerType']:checked")?.value === "INDIVIDUAL";
    const tax = form.querySelector("[data-cp-tax-input]");
    if (tax) tax.required = !individual;
    const lookup = form.querySelector("[data-cp-tax-lookup]");
    if (lookup) lookup.hidden = individual;
    const taxLabel = form.querySelector("[data-cp-signup-tax-label]");
    if (taxLabel) { taxLabel.textContent = individual ? "Mã số thuế cá nhân (không bắt buộc)" : "Mã số thuế"; taxLabel.classList.toggle("is-required", !individual); }
    const nameLabel = form.querySelector("[data-cp-signup-name-label]");
    if (nameLabel) nameLabel.textContent = individual ? "Họ và tên" : "Tên doanh nghiệp / hộ kinh doanh";
    const msg = form.querySelector("[data-cp-tax-msg]");
    if (msg && !msg.classList.contains("is-ok") && !msg.classList.contains("is-error"))
        msg.textContent = individual
            ? "Cá nhân không có mã số thuế vẫn đăng ký được; khi đó chỉ dùng phần thu tiền, chưa xuất hóa đơn điện tử đứng tên mình."
            : "Nhập MST rồi bấm Tra cứu (hoặc rời ô) để tự điền tên và địa chỉ.";
};
document.addEventListener("change", event => {
    const form = event.target.matches("input[name='CustomerType']") && event.target.closest("[data-cp-signup]");
    if (form) applySignupType(form);
});
// Terms of service: the link opens the dialog (the page /account/terms without script); "Tôi đồng ý" ticks the box.
document.addEventListener("click", event => {
    const dialog = document.querySelector("[data-cp-terms-dialog]");
    if (!dialog) return;
    if (event.target.closest("[data-cp-terms-open]") && typeof dialog.showModal === "function") {
        event.preventDefault();
        dialog.showModal();
    } else if (event.target.closest("[data-cp-terms-close]")) {
        dialog.close();
    } else if (event.target.closest("[data-cp-terms-agree]")) {
        const box = document.querySelector("[data-cp-terms-accept]");
        if (box) { box.checked = true; box.dispatchEvent(new Event("change", { bubbles: true })); }
        dialog.close();
    } else if (event.target === dialog) {
        dialog.close();
    }
});

// "Hoàn thành đơn hàng" (operator 2026-12-01): as the amount is typed, says what the order becomes (paid in full, overpaid,
// or still short) against the order total and what was already recorded.
document.addEventListener("input", event => {
    const input = event.target.closest?.("[data-cp-complete-amount]");
    const dialog = input?.closest("[data-cp-complete-dialog]");
    const box = dialog?.querySelector("[data-cp-complete-summary]");
    if (!box) return;
    const money = n => new Intl.NumberFormat("vi-VN").format(n) + " ₫";
    const amount = Number(dialog.dataset.amount), before = Number(dialog.dataset.paid), entered = Number(input.value.replace(/\D/g, "")) || 0;   // the box shows 345.600 (thousands dots)
    const after = before + entered;
    const text = box.querySelector("span");
    box.classList.toggle("is-partial", after < amount);
    if (text) text.textContent = entered <= 0 ? "Nhập số tiền khách đã thanh toán."
        : after < amount ? `Sau khi ghi nhận: đã thu ${money(after)}/${money(amount)}, còn thiếu ${money(amount - after)}. Đơn vẫn chờ thanh toán phần còn lại.`
        : after > amount ? `Sau khi ghi nhận: đã thu ${money(after)}, dư ${money(after - amount)}. Đơn hoàn thành.`
        : `Sau khi ghi nhận: đã thu đủ ${money(after)}. Đơn hoàn thành.`;
});

// The invoice draft PDF inside its dialog (operator 2026-12-01). The pages may not be framed (X-Frame-Options), so the PDF is
// fetched and shown from a blob; anything that is not a PDF (an error page) leaves the "Mở tab mới" link to try.
async function loadPdf(dialog) {
    if (dialog.dataset.cpPdfLoaded) return;
    dialog.dataset.cpPdfLoaded = "1";
    const box = dialog.querySelector("[data-cp-pdf-frame]");
    const status = dialog.querySelector("[data-cp-pdf-status]");
    try {
        const response = await fetch(dialog.dataset.cpPdfSrc, { credentials: "same-origin" });
        if (!response.ok || !(response.headers.get("content-type") || "").includes("pdf")) throw new Error("not a pdf");
        const url = URL.createObjectURL(await response.blob());
        const frame = document.createElement("iframe");
        frame.src = url;
        frame.title = "Hóa đơn nháp";
        box.replaceChildren(frame);
    } catch {
        delete dialog.dataset.cpPdfLoaded;
        if (status) status.textContent = "Chưa tải được bản nháp. Bấm \"Mở tab mới\" để thử lại.";
    }
}

// "Tạo QR" confirm (operator 2026-12-10): reads the lifetime and bank as typed in the form, not the order's saved ones.
const issueQrSummary = dialog => {
    const form = document.getElementById("issueQrForm");
    if (!form) return;
    const box = form.querySelector("[data-cp-duration]");
    const life = dialog.querySelector("[data-cp-issue-qr-life]");
    if (box && life) {
        const [d, h, m] = [...box.querySelectorAll("input")].map(i => Math.max(0, parseInt(i.value, 10) || 0));
        const parts = [d && d + " ngày", h && h + " giờ", m && m + " phút"].filter(Boolean);
        life.textContent = parts.length ? parts.join(" ") : "0 phút";
    }
    // Option text is "Bank — account (QR động) · mặc định": keep "Bank — account".
    const bank = form.querySelector("[data-cp-issue-bank]")?.selectedOptions[0]?.textContent.replace(/\s*\(QR (động|tĩnh)\).*$/, "").trim();
    const bankText = dialog.querySelector("[data-cp-issue-qr-bank]");
    if (bank && bankText) bankText.textContent = bank;
};

// Advanced order search (operator 2026-12-31): money boxes show thousands dots while typing, and boxes left empty stay out of the address.
document.addEventListener("input", event => {
    if (event.target.matches?.("[data-cp-digits]")) event.target.value = groupDigits(event.target.value.replace(/\D/g, "").slice(0, 15));
});
document.addEventListener("formdata", event => {
    if (!event.target.matches?.("[data-cp-skip-empty]")) return;
    for (const [name, value] of [...event.formData.entries()]) if (value === "") event.formData.delete(name);
});

// Read-only dialogs opened by a button (order details: customer info, invoice email). Order-form dialogs have their own handler.
document.addEventListener("click", event => {
    const opener = event.target.closest?.("[data-cp-show-dialog]");
    // preventDefault: a button inside a <summary> ("Tạo QR") opens its dialog without folding the panel.
    if (opener) {
        event.preventDefault();
        const dialog = document.getElementById(opener.dataset.cpShowDialog);
        if (dialog?.matches("[data-cp-issue-qr-dialog]")) issueQrSummary(dialog);
        dialog?.showModal();
        if (dialog?.dataset.cpPdfSrc) loadPdf(dialog);
        return;
    }
    if (event.target.closest?.("form[data-cp-order-form]")) return;
    if (event.target.closest?.("[data-cp-dialog-close]")) { event.target.closest("dialog")?.close(); return; }
    if (event.target instanceof HTMLDialogElement && event.target.matches("[data-cp-contact-dialog],[data-cp-invoice-email-dialog],[data-cp-draft-dialog],[data-cp-notice-dialog],[data-cp-add-template-dialog],[data-cp-order-search]")) event.target.close();
});

// Searchable dropdowns (operator 2026-11-30): every single-choice <select> opens a list with a search box that filters
// as you type, accents ignored. The native <select> stays where it is and keeps the value, so forms, change handlers
// and cloned order lines work unchanged. Delegated, so selects added later need nothing. Touch screens keep the
// phone's own picker; data-cp-native opts a select out.
(() => {
    const fold = text => text.normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/đ/g, "d").replace(/Đ/g, "D").toLocaleLowerCase("vi");
    const eligible = el => el instanceof HTMLSelectElement && !el.multiple && el.size <= 1 && !el.disabled && !el.hasAttribute("data-cp-native");
    const finePointer = () => window.matchMedia?.("(pointer: fine)").matches !== false;
    let current = null;   // { select, popup, search, items, active }
    let seq = 0;

    const close = focusSelect => {
        if (!current) return;
        const { select, popup } = current;
        popup.remove();
        select.setAttribute("aria-expanded", "false");
        current = null;
        if (focusSelect) select.focus();
    };
    const visible = () => current.items.filter(i => !i.li.hidden && !i.option.disabled);
    const setActive = index => {
        const pool = visible();
        current.items.forEach(i => i.li.classList.remove("is-active"));
        current.active = pool.length ? Math.max(0, Math.min(index, pool.length - 1)) : -1;
        if (current.active < 0) { current.search.removeAttribute("aria-activedescendant"); return; }
        const li = pool[current.active].li;
        li.classList.add("is-active");
        current.search.setAttribute("aria-activedescendant", li.id);
        li.scrollIntoView({ block: "nearest" });
    };
    const filter = () => {
        const q = fold(current.search.value.trim());
        current.items.forEach(i => { i.li.hidden = q !== "" && !i.key.includes(q); });
        current.popup.querySelectorAll(".cp-select__group").forEach(g => {
            let n = g.nextElementSibling, any = false;
            while (n && !n.classList.contains("cp-select__group")) { if (!n.hidden) any = true; n = n.nextElementSibling; }
            g.hidden = !any;
        });
        current.popup.querySelector(".cp-select__empty").hidden = current.items.some(i => !i.li.hidden);
        setActive(0);
    };
    const place = () => {
        if (!current) return;
        const { select, popup } = current;
        const r = select.getBoundingClientRect();
        const width = Math.min(Math.max(r.width, 260), window.innerWidth - 16);
        popup.style.minWidth = `${width}px`;
        popup.style.left = `${Math.max(8, Math.min(r.left, window.innerWidth - width - 8))}px`;
        const below = window.innerHeight - r.bottom, h = popup.offsetHeight;
        popup.style.top = below < h + 8 && r.top > below ? `${Math.max(8, r.top - h - 4)}px` : `${r.bottom + 4}px`;
    };
    const choose = option => {
        if (!current || option.disabled) return;
        const select = current.select;
        const changed = select.selectedOptions[0] !== option;
        option.selected = true;
        close(true);
        if (changed) {
            select.dispatchEvent(new Event("input", { bubbles: true }));
            select.dispatchEvent(new Event("change", { bubbles: true }));
        }
    };
    const open = (select, typed) => {
        close(false);
        const uid = `cpSel${++seq}`;
        const popup = document.createElement("div");
        popup.className = "cp-select";
        const search = document.createElement("input");
        search.type = "text";
        search.className = "cp-input cp-select__search";
        search.autocomplete = "off";
        search.placeholder = "Gõ để tìm…";
        search.setAttribute("role", "combobox");
        search.setAttribute("aria-autocomplete", "list");
        search.setAttribute("aria-expanded", "true");
        search.setAttribute("aria-label", "Tìm trong danh sách");
        search.setAttribute("aria-controls", `${uid}List`);
        const list = document.createElement("ul");
        list.className = "cp-select__list";
        list.id = `${uid}List`;
        list.setAttribute("role", "listbox");
        const empty = document.createElement("div");
        empty.className = "cp-select__empty";
        empty.hidden = true;
        empty.textContent = "Không tìm thấy kết quả";
        popup.append(search, list, empty);
        const items = [];
        Array.from(select.children).forEach(node => {
            const isGroup = node.tagName === "OPTGROUP";
            if (isGroup) {
                const g = document.createElement("li");
                g.className = "cp-select__group";
                g.setAttribute("role", "presentation");
                g.textContent = node.label;
                list.appendChild(g);
            }
            (isGroup ? Array.from(node.children) : [node]).forEach(option => {
                if (!(option instanceof HTMLOptionElement) || option.hidden) return;
                const li = document.createElement("li");
                li.id = `${uid}O${items.length}`;
                li.className = "cp-select__option";
                li.setAttribute("role", "option");
                li.setAttribute("aria-selected", String(option.selected));
                if (option.disabled) li.setAttribute("aria-disabled", "true");
                li.textContent = option.text;
                li.addEventListener("mousedown", e => e.preventDefault());
                li.addEventListener("click", () => choose(option));
                list.appendChild(li);
                items.push({ li, option, key: fold(option.text) });
            });
        });
        // A <dialog> opened with showModal() sits in the top layer: the list goes inside it to stay visible.
        (select.closest("dialog[open]") || document.body).appendChild(popup);
        current = { select, popup, search, items, active: -1 };
        select.setAttribute("aria-expanded", "true");
        search.value = typed || "";
        filter();
        if (!typed) setActive(Math.max(0, visible().findIndex(i => i.option.selected)));
        place();
        search.focus();
        search.addEventListener("input", filter);
        search.addEventListener("keydown", e => {
            if (e.key === "ArrowDown") { e.preventDefault(); setActive(current.active + 1); }
            else if (e.key === "ArrowUp") { e.preventDefault(); setActive(current.active - 1); }
            else if (e.key === "PageDown") { e.preventDefault(); setActive(current.active + 8); }
            else if (e.key === "PageUp") { e.preventDefault(); setActive(current.active - 8); }
            else if (e.key === "Enter") { e.preventDefault(); const pool = visible(); if (current.active >= 0) choose(pool[current.active].option); }
            else if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); close(true); }
            else if (e.key === "Tab") close(false);
        });
    };

    document.addEventListener("mousedown", e => {
        const select = e.target;
        if (current && !current.popup.contains(select) && select !== current.select) close(false);
        if (e.button !== 0 || !eligible(select) || !finePointer()) return;
        e.preventDefault();   // no native list: ours opens instead
        if (current?.select === select) { close(true); return; }
        select.focus();
        open(select);
    });
    document.addEventListener("keydown", e => {
        const select = e.target;
        if (!eligible(select) || current?.select === select || !finePointer() || e.ctrlKey || e.metaKey) return;
        const opens = (e.altKey && (e.key === "ArrowDown" || e.key === "ArrowUp")) || e.key === "F4" || e.key === "Enter" || e.key === " ";
        const letter = !e.altKey && e.key.length === 1 && e.key !== " ";
        if (!opens && !letter) return;   // arrows still step through the choices like a normal select
        e.preventDefault();
        open(select, letter ? e.key : "");
    });
    window.addEventListener("resize", place);
    document.addEventListener("scroll", e => { if (current && !current.popup.contains(e.target)) place(); }, true);
    document.addEventListener("ta:before-swap", () => close(false));
    document.addEventListener("close", e => { if (current && e.target instanceof HTMLDialogElement && e.target.contains(current.popup)) close(false); }, true);
})();
// QR image (operator 2026-11-10, 2026-11-30): the QR with the seller, the amount and the transfer details under it, drawn on
// a canvas. Used by the payment page ("Tải ảnh mã QR") and the order page (copy / send / download the picture: Zalo reads a
// QR from a picture, not from a web page). info = { seller, buyer?, title, amount, rows: [[label, value]] }; source = the QR <svg>.
window.cpQrCanvas = async (info, source) => {
    const svg = source.cloneNode(true);
    svg.setAttribute("width", 1000); svg.setAttribute("height", 1000);
    const qr = new Image();
    qr.src = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(svg)], { type: "image/svg+xml" }));
    await qr.decode();
    const W = 720, P = 48, font = (w, s) => `${w} ${s}px -apple-system, "Segoe UI", Roboto, Arial, sans-serif`;
    const c = document.createElement("canvas"), g = c.getContext("2d");
    // A line break in the text always starts a new line (the order's items, operator 2026-12-29).
    const wrap = (text, width) => String(text).split("\n").flatMap(part => {
        const lines = []; let line = "";
        for (const word of part.split(/\s+/)) {
            const next = line ? line + " " + word : word;
            if (line && g.measureText(next).width > width) { lines.push(line); line = word; } else line = next;
        }
        return line ? [...lines, line] : lines;
    });
    // Lay out once to measure the height, then draw.
    const draw = paint => {
        let y = P;
        const text = (t, w, s, color, x = W / 2, align = "center", width = W - 2 * P) => {
            g.font = font(w, s);
            for (const l of wrap(t, width)) { if (paint) { g.fillStyle = color; g.textAlign = align; g.fillText(l, x, y + s); } y += s * 1.3; }
        };
        // Operator 2026-11-30: seller on top, "Kính gửi: <customer>", then "YÊU CẦU THANH TOÁN" and what it is for.
        text(info.seller, "700", 30, "#0f172a");
        if (info.buyer) { y += 10; text("Kính gửi: " + info.buyer, "600", 24, "#0f172a"); }
        y += 14;
        text("YÊU CẦU THANH TOÁN", "800", 22, "#a16207");
        text(info.title, "400", 24, "#475569");
        y += 20;
        const q = 440;
        if (paint) { g.drawImage(qr, (W - q) / 2, y, q, q); }
        y += q + 24;
        text("Số tiền cần thanh toán", "400", 22, "#64748b");
        text(info.amount, "800", 46, "#0f172a");
        y += 16;
        for (const [label, value] of info.rows) {
            if (paint) { g.strokeStyle = "#e2e8f0"; g.beginPath(); g.moveTo(P, y); g.lineTo(W - P, y); g.stroke(); }
            y += 14;
            const top = y;
            text(label, "400", 22, "#64748b", P, "left", 240);
            const after = y; y = top;
            text(value, "700", 22, "#0f172a", W - P, "right", W - 2 * P - 260);
            y = Math.max(y, after) + 6;
        }
        y += 18;
        text("Quét mã bằng ứng dụng ngân hàng · Hóa đơn tự động", "400", 18, "#94a3b8");
        return y + P - 20;
    };
    const H = draw(false), k = 2;   // drawn at twice the size: sharp on phones and in print
    c.width = W * k; c.height = H * k;
    g.scale(k, k);
    g.fillStyle = "#fff"; g.fillRect(0, 0, W, H);
    draw(true);
    URL.revokeObjectURL(qr.src);
    return c;
};
// Order page (operator 2026-11-30): the QR picture to send the customer. "Sao chép ảnh" puts it on the clipboard (paste in
// Zalo / Zalo OA), "Gửi ảnh" opens the phone's share sheet, "Tải ảnh" saves it, "Sao chép link ảnh" copies /pay/{token}/qr.png.
(() => {
    const say = (box, text) => { const s = box.querySelector("[data-cp-qr-status]"); if (s) s.textContent = text; };
    const info = box => JSON.parse(box.querySelector("[data-cp-qr-info]").textContent);
    const blob = async box => {
        const canvas = await window.cpQrCanvas(info(box), box.closest("[data-cp-qr]").querySelector(":scope > svg"));
        return new Promise((ok, fail) => canvas.toBlob(b => b ? ok(b) : fail(new Error("png")), "image/png"));
    };
    const download = async box => {
        const url = URL.createObjectURL(await blob(box));
        Object.assign(document.createElement("a"), { href: url, download: info(box).file }).click();
        setTimeout(() => URL.revokeObjectURL(url), 4000);
    };
    const canShareFiles = () => { try { return !!navigator.canShare?.({ files: [new File([""], "qr.png", { type: "image/png" })] }); } catch { return false; } };
    const init = () => document.querySelectorAll("[data-cp-qr-send]").forEach(b => { b.hidden = !canShareFiles(); });
    document.addEventListener("ta:load", init);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
    document.addEventListener("click", async event => {
        const button = event.target.closest("[data-cp-qr-copy], [data-cp-qr-send], [data-cp-qr-download], [data-cp-qr-link]");
        const box = button?.closest("[data-cp-qr-share]");
        if (!box) return;
        try {
            if (button.matches("[data-cp-qr-copy]")) {
                // The promise is handed to the clipboard at once: Safari only accepts a write started by the tap itself.
                if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined") throw new Error("clipboard");
                await navigator.clipboard.write([new ClipboardItem({ "image/png": blob(box) })]);
                say(box, "Đã sao chép ảnh QR. Mở Zalo và dán (Ctrl+V hoặc nhấn giữ → Dán) để gửi khách.");
            } else if (button.matches("[data-cp-qr-send]")) {
                const file = new File([await blob(box)], info(box).file, { type: "image/png" });
                await navigator.share({ files: [file] });
                say(box, "Đã mở chia sẻ ảnh QR.");
            } else if (button.matches("[data-cp-qr-download]")) {
                await download(box);
                say(box, "Đã tải ảnh QR về máy.");
            } else {
                await navigator.clipboard.writeText(button.dataset.cpQrLink);
                say(box, "Đã sao chép link ảnh QR (chỉ mở được khi QR còn hiệu lực).");
            }
        } catch (error) {
            if (error?.name === "AbortError") return;   // share sheet closed
            if (button.matches("[data-cp-qr-copy]")) {
                // A browser that cannot copy pictures: save the file instead, to attach in Zalo.
                try { await download(box); say(box, "Trình duyệt không cho sao chép ảnh: đã tải ảnh QR về máy để gửi kèm."); } catch { say(box, "Không tạo được ảnh QR."); }
            } else say(box, "Không thực hiện được. Hãy thử Tải ảnh.");
        }
    });
})();
// Installable app and push notifications (operator 2026-11-30): /sw.js, the "Tải ứng dụng" button (login page and settings)
// and "Thông báo đẩy" for this device (settings). The browser's install prompt is kept for the button; iPhone / iPad have
// none, so a short guide is shown instead (push on iOS needs the app on the home screen first).
(() => {
    if (!document.querySelector('link[rel="manifest"]')) return;   // public payment pages are not the app
    if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => { });
    let prompt = null;
    const standalone = () => matchMedia("(display-mode: standalone)").matches || navigator.standalone === true;
    const ios = () => /iPad|iPhone|iPod/.test(navigator.userAgent) || (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
    const pushable = () => "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
    const show = (box, sel, on) => box.querySelectorAll(sel).forEach(e => { e.hidden = !on; });

    const renderApp = () => document.querySelectorAll("[data-cp-app]").forEach(box => {
        const installed = standalone();
        show(box, "[data-cp-app-installed]", installed);
        show(box, "[data-cp-app-install]", !installed && !!prompt);
        show(box, "[data-cp-app-ios]", !installed && !prompt && ios());
        show(box, "[data-cp-app-manual]", !installed && !prompt && !ios() && box.classList.contains("cp-app--card"));
        // The login page shows the box only when there is something to do (install button or iPhone guide).
        box.classList.toggle("is-ready", !installed && (!!prompt || ios()));
    });

    const say = (box, text) => { const s = box.querySelector("[data-cp-push-status]"); if (s) s.textContent = text; };
    const post = (box, url, data) => {
        const body = new URLSearchParams(data);
        body.set("__RequestVerificationToken", box.querySelector('input[name="__RequestVerificationToken"]')?.value || "");
        return fetch(url, { method: "POST", body, credentials: "same-origin", headers: { "X-Requested-With": "fetch" } });
    };
    const key = b64 => {
        const text = atob(b64.replace(/-/g, "+").replace(/_/g, "/") + "===".slice((b64.length + 3) % 4));
        return Uint8Array.from(text, c => c.charCodeAt(0));
    };
    const subscription = async () => (await navigator.serviceWorker.ready).pushManager.getSubscription();
    const send = (box, sub) => { const j = sub.toJSON(); return post(box, box.dataset.subscribeUrl, { endpoint: j.endpoint, p256dh: j.keys.p256dh, auth: j.keys.auth }); };
    const all = "[data-cp-push-on], [data-cp-push-off], [data-cp-push-test]";

    // The account switch ("Nhận thông báo đẩy cho tài khoản này") and the key, read once per page.
    let account = null;
    const accountState = url => account ??= fetch(url, { credentials: "same-origin" }).then(r => r.ok ? r.json() : { enabled: true }).catch(() => ({ enabled: true }));
    // Answered on this browser ("Để sau" or turned on): kept here too, so the offer never flashes before the account is read.
    const laterKey = "cp-push-asked";
    const later = () => { try { return localStorage.getItem(laterKey) === "1"; } catch { return false; } };
    const remember = () => { try { localStorage.setItem(laterKey, "1"); } catch { /* the account keeps it */ } };

    // The Chrome banner (operator 2026-11-30): only when push works here, nothing decided yet, no subscription, the account
    // allows push and "Để sau" was not chosen this week.
    const renderBanner = async box => {
        box.hidden = true;
        if (!pushable() || Notification.permission !== "default" || later()) return;
        if (await subscription().catch(() => null)) return;
        const state = await accountState(box.dataset.keyUrl);
        if (!state.enabled || state.asked) { remember(); return; }
        box.hidden = false;
    };

    const renderPush = async box => {
        if (box.matches("[data-cp-push-banner]")) return renderBanner(box);
        const switchBox = box.querySelector("[data-cp-push-account]");
        if (switchBox) { const state = await accountState(box.dataset.keyUrl); switchBox.checked = state.enabled !== false; }
        if (switchBox && !switchBox.checked) {
            show(box, all, false);
            say(box, "Thông báo đẩy đang tắt cho tài khoản này.");
            return;
        }
        if (!pushable()) {
            show(box, all, false);
            say(box, ios() && !standalone() ? "Trên iPhone / iPad: cài ứng dụng vào màn hình chính, mở ứng dụng rồi bật thông báo tại đây." : "Trình duyệt này không hỗ trợ thông báo đẩy.");
            return;
        }
        if (Notification.permission === "denied") {
            show(box, all, false);
            say(box, "Thông báo đang bị chặn: mở cài đặt trang web của trình duyệt và cho phép Thông báo.");
            return;
        }
        const sub = await subscription().catch(() => null);
        show(box, "[data-cp-push-on]", !sub);
        show(box, "[data-cp-push-off], [data-cp-push-test]", !!sub);
        if (sub) { send(box, sub).catch(() => { }); say(box, "Đã bật trên thiết bị này."); }   // keeps this company's record current
        else say(box, "");
    };

    // In-page notice of a push (operator 2026-11-30): sw.js forwards each push to the open pages, so it is seen here even
    // when Windows / the phone keeps system notifications quiet. Stays 10 s; tap opens the page it is about.
    const toast = m => {
        let stack = document.querySelector("[data-cp-push-toasts]");
        if (!stack) { stack = Object.assign(document.createElement("div"), { className: "cp-push-toasts" }); stack.dataset.cpPushToasts = ""; stack.setAttribute("aria-live", "polite"); document.body.append(stack); }
        const item = document.createElement("div");
        item.className = "cp-push-toast";
        item.setAttribute("role", "status");
        const link = Object.assign(document.createElement("a"), { className: "cp-push-toast__link", href: m.url || "/" });
        link.append(Object.assign(document.createElement("img"), { src: "/images/app-192.png", alt: "", width: 36, height: 36 }));
        const text = document.createElement("span");
        text.append(Object.assign(document.createElement("strong"), { textContent: m.title || "Hóa đơn tự động" }), Object.assign(document.createElement("small"), { textContent: m.body || "" }));
        link.append(text);
        const close = Object.assign(document.createElement("button"), { type: "button", className: "cp-push-toast__close", textContent: "×" });
        close.setAttribute("aria-label", "Đóng");
        close.addEventListener("click", () => item.remove());
        item.append(link, close);
        stack.prepend(item);
        setTimeout(() => item.remove(), 10000);
    };
    navigator.serviceWorker?.addEventListener("message", e => { if (e.data?.type === "cp-push") toast(e.data); });

    const init = () => { renderApp(); document.querySelectorAll("[data-cp-push]").forEach(renderPush); };
    window.addEventListener("beforeinstallprompt", e => { e.preventDefault(); prompt = e; renderApp(); });
    window.addEventListener("appinstalled", () => { prompt = null; renderApp(); });
    document.addEventListener("ta:load", init);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();

    document.addEventListener("change", async event => {
        const toggle = event.target.closest?.("[data-cp-push-account]");
        const box = toggle?.closest("[data-cp-push]");
        if (!box) return;
        toggle.disabled = true;
        try {
            const r = await post(box, box.dataset.accountUrl, { enabled: toggle.checked ? "true" : "false" });
            if (!r.ok) throw new Error("account");
            account = Promise.resolve({ ...(await accountState(box.dataset.keyUrl)), enabled: toggle.checked });
            await renderPush(box);
            if (toggle.checked) say(box, "Đã bật thông báo đẩy cho tài khoản. Bật trên từng thiết bị bằng nút bên dưới.");
            document.querySelectorAll("[data-cp-push-banner]").forEach(b => { b.hidden = true; });
        } catch { toggle.checked = !toggle.checked; say(box, "Không lưu được, vui lòng thử lại."); }
        finally { toggle.disabled = false; }
    });

    document.addEventListener("click", async event => {
        const laterButton = event.target.closest("[data-cp-push-later]");
        if (laterButton) {
            const banner = laterButton.closest("[data-cp-push-banner]");
            banner.hidden = true;
            remember();
            post(banner, banner.dataset.askedUrl, {}).catch(() => { });
            return;
        }
        if (event.target.closest("[data-cp-app-install]") && prompt) {
            const p = prompt; prompt = null;
            await p.prompt();
            await p.userChoice.catch(() => null);
            renderApp();
            return;
        }
        const button = event.target.closest(all);
        const box = button?.closest("[data-cp-push]");
        if (!box) return;
        button.disabled = true;
        try {
            if (button.matches("[data-cp-push-on]")) {
                if (await Notification.requestPermission() !== "granted") { say(box, "Chưa được phép hiện thông báo trên thiết bị này."); return; }
                const { key: publicKey } = await (await fetch(box.dataset.keyUrl, { credentials: "same-origin" })).json();
                const reg = await navigator.serviceWorker.ready;
                const sub = await reg.pushManager.getSubscription() || await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key(publicKey) });
                if (!(await send(box, sub)).ok) throw new Error("subscribe");
                remember();
                if (box.matches("[data-cp-push-banner]")) {
                    say(box, "Đã bật thông báo trên trình duyệt này.");
                    show(box, "[data-cp-push-on], [data-cp-push-later]", false);
                    setTimeout(() => { box.hidden = true; }, 4000);
                    document.querySelectorAll("[data-cp-push]:not([data-cp-push-banner])").forEach(renderPush);
                    return;
                }
                await renderPush(box);
                say(box, "Đã bật thông báo. Bấm Gửi thử để kiểm tra.");
            } else if (button.matches("[data-cp-push-off]")) {
                const sub = await subscription();
                if (sub) { await post(box, box.dataset.unsubscribeUrl, { endpoint: sub.endpoint }); await sub.unsubscribe(); }
                await renderPush(box);
                say(box, "Đã tắt thông báo trên thiết bị này.");
            } else {
                const r = await post(box, box.dataset.testUrl, {});
                const { sent } = r.ok ? await r.json() : { sent: 0 };
                say(box, sent > 0 ? "Đã gửi thông báo thử, xem trên thiết bị." : "Chưa gửi được: thử Tắt rồi Bật lại thông báo.");
            }
        } catch { say(box, "Không thực hiện được, vui lòng thử lại."); }
        finally { button.disabled = false; }
    });
})();

// Standee editor (operator 2026-11-30): the preview follows the texts, colours and banner as they are typed or picked; "In
// khổ A5 / A4" sets the page size and prints the standee only (print CSS in customer.css).
// Listeners on the document (operator 2026-11-30: colours did not follow when the page was reached by the app's soft
// navigation, because the page did not exist when this script first ran).
(() => {
    const at = e => { const page = e.target.closest?.("[data-cp-standee-page]"); return page ? { page, card: page.querySelector("[data-cp-standee]") } : null; };
    const textOn = hex => {
        const v = [1, 3, 5].map(i => parseInt(hex.substr(i, 2), 16) / 255).map(c => c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
        return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2] > 0.4 ? "#0f172a" : "#ffffff";
    };
    const color = ({ page, card }, accent, bg) => {
        const set = (name, value) => {
            const input = page.querySelector("[data-cp-sd-color=" + name + "]");
            if (input) input.value = value;
            const hex = page.querySelector("[data-cp-sd-hex=" + name + "]");
            if (hex) hex.textContent = value.toUpperCase();
        };
        if (accent) { card.style.setProperty("--sd-accent", accent); card.style.setProperty("--sd-on", textOn(accent)); set("accent", accent); }
        if (bg) { card.style.setProperty("--sd-bg", bg); set("bg", bg); }
        const a = page.querySelector("[data-cp-sd-color=accent]")?.value.toLowerCase(), b = page.querySelector("[data-cp-sd-color=bg]")?.value.toLowerCase();
        page.querySelectorAll("[data-cp-sd-preset]").forEach(p => p.classList.toggle("is-active", p.dataset.accent.toLowerCase() === a && p.dataset.background.toLowerCase() === b));
    };
    document.addEventListener("input", e => {
        const c = at(e);
        if (!c) return;
        const input = e.target;
        if (input.matches("[data-cp-sd-input]")) {
            const key = input.dataset.cpSdInput, value = input.value.trim() || input.dataset.default || "";
            c.card.querySelectorAll("[data-cp-sd=" + key + "]").forEach(el => { el.textContent = value; if (key === "tagline") el.hidden = !value; });
            const line = c.card.querySelector("[data-cp-sd-line=" + key + "]");
            if (line) line.hidden = !value;
        } else if (input.matches("[data-cp-sd-color=accent]")) color(c, input.value, null);
        else if (input.matches("[data-cp-sd-color=bg]")) color(c, null, input.value);
    });
    document.addEventListener("change", e => {
        const c = at(e);
        if (!c || !e.target.matches("[data-cp-standee-banner-input]")) return;
        const file = e.target.files && e.target.files[0];
        if (!file) return;
        const name = c.page.querySelector("[data-cp-standee-banner-name]");
        if (name) name.textContent = file.name;
        const banner = c.card.querySelector("[data-cp-sd-banner]");
        let img = banner.querySelector("img");
        if (!img) { img = document.createElement("img"); img.alt = ""; banner.prepend(img); }
        img.onload = () => {
            const hint = c.page.querySelector("[data-cp-standee-banner-size]");
            if (hint && Math.abs(img.naturalWidth / img.naturalHeight - 3) > 0.4)
                hint.textContent = "Ảnh " + img.naturalWidth + " × " + img.naturalHeight + " px không đúng tỉ lệ 3:1 nên sẽ bị cắt bớt. Đề nghị 1200 × 400 px.";
        };
        img.src = URL.createObjectURL(file);
        banner.classList.remove("is-empty");
    });
    document.addEventListener("click", e => {
        const c = at(e);
        if (!c) return;
        const preset = e.target.closest("[data-cp-sd-preset]");
        if (preset) { color(c, preset.dataset.accent, preset.dataset.background); return; }
        const print = e.target.closest("[data-cp-standee-print]");
        if (!print) return;
        let style = document.getElementById("cp-standee-page-size");
        if (!style) { style = document.createElement("style"); style.id = "cp-standee-page-size"; document.head.append(style); }
        style.textContent = "@page { size: " + print.dataset.cpStandeePrint + " portrait; margin: 0; }";
        window.print();
    });
})();
// "Zalo OA" page (operator 2026-12-01): "Sao chép ảnh QR" puts the OA's QR picture on the clipboard to paste in Zalo; a browser
// that cannot copy pictures downloads it instead.
document.addEventListener("click", async event => {
    const button = event.target.closest("[data-cp-oa-copy]");
    if (!button) return;
    const status = button.closest("[data-cp-oa-share]")?.querySelector("[data-cp-oa-status]");
    const say = text => { if (status) status.textContent = text; };
    const src = button.getAttribute("data-cp-oa-src");
    const picture = fetch(src, { credentials: "same-origin" }).then(r => { if (!r.ok) throw new Error("qr"); return r.blob(); });
    try {
        if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined") throw new Error("clipboard");
        await navigator.clipboard.write([new ClipboardItem({ "image/png": picture })]);
        say("Đã sao chép ảnh QR. Mở Zalo và dán (Ctrl+V hoặc nhấn giữ → Dán) để gửi khách.");
    } catch {
        try {
            const url = URL.createObjectURL(await picture);
            Object.assign(document.createElement("a"), { href: url, download: "zalo-oa-qr.png" }).click();
            setTimeout(() => URL.revokeObjectURL(url), 4000);
            say("Trình duyệt không cho sao chép ảnh: đã tải ảnh QR về máy để gửi kèm.");
        } catch { say("Không tạo được ảnh QR."); }
    }
});
// Overview step 1 (operator 2026-12-02): the popup asks for a link code of the account's phone (sent to the OA it links the
// phone at once) and checks every few seconds whether the link is made; then the step shows as done.
// A box in a dialog starts when the dialog opens and checks only while it is open; a box on a page starts at once.
function cpOaLink(box) {
    if (!box || box.dataset.started) return;
    const dialog = box.closest("dialog");
    const shown = () => !dialog || dialog.open;
    box.dataset.started = "1";
    const codeEl = box.querySelector("[data-cp-oa-code]");
    const copy = box.querySelector("[data-cp-oa-code-copy]");
    const status = box.querySelector("[data-cp-oa-link-status]");
    const say = text => { status.textContent = text; };
    let expires = 0;
    const issue = async () => {
        const body = new URLSearchParams({ __RequestVerificationToken: box.querySelector('input[name="__RequestVerificationToken"]')?.value || "" });
        try {
            const r = await fetch(box.dataset.codeUrl, { method: "POST", body, credentials: "same-origin", headers: { "X-Requested-With": "fetch" } });
            const j = await r.json().catch(() => ({}));
            if (!r.ok || !j.code) { say(j.error || "Không lấy được mã liên kết. Vui lòng thử lại."); return; }
            codeEl.textContent = j.code;
            copy.disabled = false;
            expires = Date.now() + (j.minutes || 10) * 60000;
            say("Mã dùng một lần, hiệu lực " + (j.minutes || 10) + " phút.");
        } catch { say("Không lấy được mã liên kết. Vui lòng thử lại."); }
    };
    copy.addEventListener("click", async () => {
        try { await navigator.clipboard.writeText(codeEl.textContent.trim()); say("Đã sao chép mã. Dán vào khung chat của Zalo OA và gửi."); }
        catch { say("Hãy nhắn mã " + codeEl.textContent.trim() + " vào Zalo OA."); }
    });
    issue();
    const timer = setInterval(async () => {
        if (!document.body.contains(box)) { clearInterval(timer); return; }
        if (!shown() || document.hidden) return;
        if (expires && Date.now() > expires) { expires = 0; issue(); }
        try {
            const r = await fetch(box.dataset.stateUrl, { credentials: "same-origin", headers: { "X-Requested-With": "fetch" } });
            if (r.ok && (await r.json()).linked) {
                clearInterval(timer);
                codeEl.textContent = "✓";
                copy.hidden = true;
                say("Đã liên kết Zalo. Các thông báo của Hóa đơn tự động sẽ được gửi qua Zalo OA.");
                setTimeout(() => location.reload(), 1500);
            }
        } catch { /* try again next time */ }
    }, 4000);
}
const cpOaLinks = () => document.querySelectorAll("[data-cp-oa-link]").forEach(box => { if (!box.closest("dialog")) cpOaLink(box); });
document.addEventListener("ta:load", cpOaLinks);
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", cpOaLinks); else cpOaLinks();
// Overview step 1 (operator 2026-12-01): "Quan tâm Zalo OA" opens the popup with the OA's QR and the follow / share-phone guide
// instead of the settings page (the link stays as the fallback without dialog support).
document.addEventListener("click", event => {
    const open = event.target.closest("[data-cp-oa-popup]");
    const dialog = document.getElementById("cpTaOa");
    if (open && dialog?.showModal) { event.preventDefault(); dialog.showModal(); dialog.querySelectorAll("[data-cp-oa-link]").forEach(cpOaLink); return; }
    if (event.target.closest("[data-cp-oa-close]")) event.target.closest("dialog")?.close();
    else if (event.target.matches("dialog.cp-oa-dialog")) event.target.close();   // a click on the backdrop
});

// "Thu định kỳ" (operator 2026-12-02): the add/edit dialog, ticking rows and confirming the month's actions. Delegated from the
// document and set up on ta:load: an inline script in the page does not run when the shell swaps the page in.
{
    const planOpen = data => {
        const dialog = document.querySelector("[data-cp-plan-dialog]");
        if (!dialog?.showModal) return;
        const field = name => dialog.querySelector(`[data-cp-plan-${name}]`);
        field("title").textContent = data.id ? `Sửa thẻ: ${data.name}` : "Thêm khách định kỳ";
        field("id").value = data.id || "";
        field("contact").value = data.contact || "";
        field("content").value = data.content || "";
        field("amount").value = data.amount || "";
        field("day").value = data.day || "5";
        field("tax").value = data.tax || "-1";
        field("note").hidden = !data.id;
        dialog.showModal();
    };
    const planChecks = () => [...document.querySelectorAll("#recurringTable [data-cp-check]")];
    const planUpdate = () => {
        const checks = planChecks(), n = checks.filter(c => c.checked).length;
        const all = document.querySelector("[data-cp-check-all]"), count = document.querySelector("[data-cp-check-count]");
        if (count) count.textContent = n ? `Đã chọn ${n} khách` : "Chưa chọn khách nào";
        if (all) { all.checked = n > 0 && n === checks.length; all.indeterminate = n > 0 && n < checks.length; }
    };
    document.addEventListener("click", event => {
        if (event.target.closest("[data-cp-plan-new]")) { planOpen({}); return; }
        const edit = event.target.closest("[data-cp-plan-edit]");
        if (edit) { planOpen(edit.dataset); return; }
        if (event.target.matches("dialog[data-cp-plan-dialog]")) event.target.close();   // a click on the backdrop
    });
    document.addEventListener("change", event => {
        if (event.target.matches("[data-cp-check-all]"))
            planChecks().forEach(c => { if (c.closest("tr").style.display !== "none") c.checked = event.target.checked; });
        if (event.target.matches("[data-cp-check-all], #recurringTable [data-cp-check]")) planUpdate();
    });
    document.addEventListener("submit", event => {
        if (!event.target.matches("[data-cp-recurring-run]")) return;
        const n = planChecks().filter(c => c.checked).length;
        if (!n) { event.preventDefault(); alert("Chọn ít nhất một khách hàng trong bảng."); return; }
        const message = event.submitter?.dataset.cpConfirm;
        if (message && !confirm(`${message} (${n} khách)`)) event.preventDefault();
    }, true);
    document.addEventListener("ta:load", planUpdate);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", planUpdate); else planUpdate();
}

// Public invoice lookup (/pay, operator 2026-12-02): "Đổi mã khác" draws a new captcha; after a download the old one is
// used up, so the picture is replaced too.
document.addEventListener("click", event => {
    if (!event.target.closest("[data-cp-captcha-refresh]")) return;
    const img = document.querySelector("[data-cp-captcha-img]");
    if (img) img.src = "/pay/captcha.png?t=" + Date.now();
    const input = document.getElementById("captchaAnswer");
    if (input) { input.value = ""; input.focus(); }
});
document.addEventListener("submit", event => {
    if (!event.target.matches("[data-cp-invoice-lookup]")) return;
    // The PDF downloads and the page stays: a fresh picture for the next try.
    setTimeout(() => { const img = document.querySelector("[data-cp-captcha-img]"); if (img) img.src = "/pay/captcha.png?t=" + Date.now(); const a = document.getElementById("captchaAnswer"); if (a) a.value = ""; }, 1500);
});

// Sign-in captcha (operator 2026-12-07): "Đổi mã khác" draws a new picture (same address, so it follows the path base).
document.addEventListener("click", event => {
    if (!event.target.closest("[data-cp-login-captcha-refresh]")) return;
    const img = document.querySelector("[data-cp-login-captcha-img]");
    if (img) img.src = img.src.split("?")[0] + "?t=" + Date.now();
    const input = document.getElementById("captchaAnswer");
    if (input) { input.value = ""; input.focus(); }
});

// Sign-up (operator 2026-12-02): the sign-in name is suggested from the company name ("CÔNG TY TNHH TƯ VẤN GIẢI PHÁP T.A" ->
// "tuvangiaiphapta") until the user types their own; the server checks it is free.
{
    const legalForms = ["cong ty trach nhiem huu han mot thanh vien", "cong ty trach nhiem huu han", "cong ty co phan", "cong ty tnhh mtv",
        "cong ty tnhh", "cong ty cp", "cong ty", "ho kinh doanh", "doanh nghiep tu nhan", "chi nhanh", "tnhh", "mtv", "cp"];
    const suggestUsername = name => {
        // A sale page's stand-in name "Khách 0912345678" is no company name (operator 2026-12-03).
        if (/^\s*kh[aá]ch\s+0\d{9}\s*$/i.test(name || "")) return "";
        let s = (name || "").replace(/[đĐ]/g, "d").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase()
            .replace(/[^a-z0-9 ]+/g, " ").replace(/\s+/g, " ").trim();
        for (let again = true; again;) {
            again = false;
            for (const form of legalForms) if (s === form || s.startsWith(form + " ")) { s = s.slice(form.length).trim(); again = true; }
        }
        s = s.replace(/ /g, "").slice(0, 30);
        return s.length >= 3 ? s : "";
    };
    // Operator 2026-12-03: no company name (an individual, or not typed yet): "g" + the Zalo phone, e.g. g0912345678.
    const phoneOf = form => { const d = (form?.querySelector("[data-cp-username-phone]")?.value || "").replace(/\D/g, ""); return /^0\d{9}$/.test(d) ? "g" + d : ""; };
    // The name is checked as it is suggested or typed: a taken suggestion becomes the first free "name_2".. at once.
    let checkTimer = 0, checkSeq = 0;
    const check = user => {
        clearTimeout(checkTimer);
        const msg = user.form?.querySelector("[data-cp-username-msg]");
        const url = user.dataset.cpUsernameCheck;
        if (!msg || !url) return;
        const value = user.value.trim();
        if (!value) { msg.textContent = ""; msg.className = "cp-lookup-msg"; return; }
        checkTimer = setTimeout(async () => {
            const seq = ++checkSeq;
            try {
                const r = await fetch(url + "?u=" + encodeURIComponent(value), { headers: { Accept: "application/json" } });
                if (!r.ok || seq !== checkSeq) return;
                const j = await r.json();
                if (!j.ok && j.free && user.dataset.touched !== "1") { user.value = j.free; msg.textContent = `"${value}" đã có người dùng, gợi ý "${j.free}".`; msg.className = "cp-lookup-msg is-ok"; return; }
                msg.textContent = j.ok ? j.message : (j.message + (j.free ? ` Có thể dùng "${j.free}".` : ""));
                msg.className = "cp-lookup-msg " + (j.ok ? "is-ok" : "is-error");
            } catch { /* the server checks again on sign-up */ }
        }, 450);
    };
    const fill = form => {
        const user = form?.querySelector("[data-cp-username]");
        const source = form?.querySelector("[data-cp-username-source]");
        if (!user || user.dataset.touched === "1") return;
        user.value = suggestUsername(source?.value) || phoneOf(form);
        check(user);
    };
    document.addEventListener("input", event => {
        if (event.target.matches("[data-cp-username]")) { event.target.dataset.touched = event.target.value.trim() ? "1" : ""; check(event.target); }
        else if (event.target.matches("[data-cp-username-source], [data-cp-username-phone]")) fill(event.target.form);
    });
    document.addEventListener("change", event => { if (event.target.matches("[data-cp-username-source], [data-cp-username-phone]")) fill(event.target.form); });
    // A sign-up shown again with errors keeps what the user typed; a phone filled from the Zalo OA link is suggested at once.
    const init = () => document.querySelectorAll("[data-cp-username]").forEach(u => { if (u.value.trim()) { u.dataset.touched = "1"; check(u); } else fill(u.form); });
    document.addEventListener("ta:load", init);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
}

// Sign-up (operator 2026-12-02): "Đăng ký" stays faded and unclickable until the terms box is ticked.
{
    const sync = () => document.querySelectorAll("[data-cp-terms-submit]").forEach(button => {
        const box = button.form?.querySelector("[data-cp-terms-accept]");
        if (box) { button.disabled = !box.checked; button.title = box.checked ? "" : "Đánh dấu đồng ý với điều khoản sử dụng để đăng ký"; }
    });
    document.addEventListener("change", event => { if (event.target.matches("[data-cp-terms-accept]")) sync(); });
    document.addEventListener("ta:load", sync);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", sync); else sync();
}

// Sign-up (operator 2026-12-02): once a full mobile number is typed, a green tick shows when it is already linked to the
// system Zalo OA, with a short line under the field; tapping the tick shows or hides that line.
{
    let timer = 0, asked = "";
    const show = (input, linked) => {
        const field = input.closest(".cp-field");
        const tick = field?.querySelector("[data-cp-zalo-tick]");
        const note = field?.querySelector("[data-cp-zalo-note]");
        if (tick) tick.hidden = !linked;
        if (note) note.hidden = !linked;
    };
    const check = input => {
        const phone = input.value.trim();
        if (!/^0[0-9]{9}$/.test(phone)) { asked = ""; show(input, false); return; }
        if (phone === asked) return;
        asked = phone;
        fetch(input.dataset.cpZaloPhone + "?phone=" + encodeURIComponent(phone), { credentials: "same-origin" })
            .then(r => r.ok ? r.json() : { linked: false })
            .then(r => { if (input.value.trim() === phone) show(input, !!r.linked); })
            .catch(() => show(input, false));
    };
    document.addEventListener("input", event => {
        if (!event.target.matches("[data-cp-zalo-phone]")) return;
        clearTimeout(timer);
        const input = event.target;
        timer = setTimeout(() => check(input), 400);
    });
    document.addEventListener("click", event => {
        const tick = event.target.closest("[data-cp-zalo-tick]");
        const note = tick?.closest(".cp-field")?.querySelector("[data-cp-zalo-note]");
        if (note) note.hidden = !note.hidden;
    });
    const init = () => document.querySelectorAll("[data-cp-zalo-phone]").forEach(i => { if (i.value.trim()) check(i); });
    document.addEventListener("ta:load", init);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
}

// Form checks (operator 2026-12-02): no bubble. A wrong text field gets a red border and the message inside it, in italics
// (as its placeholder when empty, at its right edge when it holds a wrong value); a checkbox, list or choice gets a small
// red italic line under it. Clicking into the field, or choosing, clears it.
{
    const labelOf = (el, field) => {
        const label = (el.id && document.querySelector(`label[for="${CSS.escape(el.id)}"]`)) || field?.querySelector(".cp-label");
        return (label?.textContent || "").replace(/\*/g, "").replace(/\(.*?\)/g, "").trim();
    };
    const messageFor = (el, field) => {
        const v = el.validity;
        const name = labelOf(el, field);
        if (v.valueMissing) return el.type === "checkbox" ? "Vui lòng đánh dấu ô này để tiếp tục."
            : el.tagName === "SELECT" || el.type === "radio" ? `Vui lòng chọn ${name ? name.toLowerCase() : "một mục"}.`
            : `Vui lòng nhập ${name ? name.charAt(0).toLowerCase() + name.slice(1) : "thông tin này"}.`;
        if (v.typeMismatch && el.type === "email") return "Email chưa đúng định dạng";
        if (v.patternMismatch) return el.title || (el.name === "Username" ? "Chỉ chữ không dấu, số, . và _" : "Chưa đúng định dạng");
        return el.validationMessage;
    };
    const fieldOf = el => el.closest(".cp-field") || el.closest("label") || el.parentElement;
    const isText = el => el.tagName === "TEXTAREA" || (el.tagName === "INPUT" && !["checkbox", "radio", "file", "range", "color", "hidden"].includes(el.type));
    const clear = el => {
        const field = fieldOf(el);
        if (!field?.classList.contains("is-invalid")) return;
        field.classList.remove("is-invalid");
        field.querySelectorAll(".cp-invalid-in, .cp-invalid-line").forEach(m => m.remove());
        field.querySelectorAll("[data-cp-placeholder]").forEach(i => {
            if (i.dataset.cpPlaceholder) i.placeholder = i.dataset.cpPlaceholder; else i.removeAttribute("placeholder");
            delete i.dataset.cpPlaceholder;
        });
    };
    let scrolled = false;
    document.addEventListener("invalid", event => {
        const el = event.target;
        if (!(el instanceof HTMLElement) || !el.closest("form")) return;
        event.preventDefault();
        const field = fieldOf(el);
        if (!field) return;
        clear(el);
        field.classList.add("is-invalid");
        const text = messageFor(el, field);
        if (isText(el)) {
            if (!el.value) {
                el.dataset.cpPlaceholder = el.getAttribute("placeholder") ?? "";
                el.placeholder = text;
            } else {
                const wrap = el.closest(".cp-input-wrap");
                const inside = document.createElement("span");
                inside.className = "cp-invalid-in";
                inside.textContent = text;
                (wrap ?? el.parentElement).append(inside);
            }
        } else {
            const line = document.createElement("div");
            line.className = "cp-invalid-line";
            line.setAttribute("role", "alert");
            line.textContent = text;
            const anchor = el.closest(".cp-seg") ?? (el.type === "checkbox" ? el.closest("label") : null) ?? el.closest(".cp-input-wrap") ?? el;
            if (anchor !== field && field.contains(anchor)) anchor.after(line); else field.append(line);
        }
        // Brought into view without focusing it: focusing a field clears its message.
        if (!scrolled) {
            scrolled = true;
            setTimeout(() => { scrolled = false; }, 0);
            el.scrollIntoView({ behavior: "smooth", block: "center" });
        }
    }, true);
    document.addEventListener("focusin", event => { if (event.target instanceof HTMLElement && isText(event.target)) clear(event.target); });
    document.addEventListener("change", event => { if (event.target instanceof HTMLElement) clear(event.target); });
    document.addEventListener("click", event => {
        const el = event.target.closest?.("input, textarea, select, .cp-seg label, .cp-input-wrap");
        if (!el) return;
        clear(el.matches("label, .cp-input-wrap") ? el.querySelector("input, textarea, select") ?? el : el);
    });
}

// Trang gian hàng settings (operator 2026-12-05): the preview follows the name, tagline, colour and banner as they change;
// delegated, so it works after a soft page swap.
(() => {
    const preview = () => document.querySelector("[data-cp-store-preview]");
    const setColor = v => {
        const color = document.querySelector("[data-cp-store-color]"), hex = document.querySelector("[data-cp-store-hex]"), pv = preview();
        if (!color || !pv) return;
        color.value = v; if (hex) hex.textContent = v.toUpperCase(); pv.style.setProperty("--st-accent", v);
        document.querySelectorAll("[data-cp-store-preset]").forEach(b => b.classList.toggle("is-active", b.dataset.accent === v));
    };
    document.addEventListener("click", e => { const b = e.target.closest?.("[data-cp-store-preset]"); if (b) setColor(b.dataset.accent); });
    document.addEventListener("input", e => {
        const t = e.target;
        if (t.matches?.("[data-cp-store-color]")) setColor(t.value);
        else if (t.matches?.("[data-cp-store-slug]")) { const v = document.querySelector("[data-cp-store-slug-view]"); if (v) v.textContent = t.value.trim().toLowerCase(); }
        else if (t.matches?.("[data-cp-store-input]")) {
            const target = preview()?.querySelector(`[data-cp-store-pv="${t.dataset.cpStoreInput}"]`); if (!target) return;
            const v = t.value.trim() || t.dataset.default || ""; target.textContent = v; target.hidden = !v;
        }
    });
    document.addEventListener("change", e => {
        const input = e.target;
        if (!input.matches?.("[data-cp-store-banner-input]")) return;
        const file = input.files?.[0], cover = preview()?.querySelector("[data-cp-store-cover]"); if (!file || !cover) return;
        const name = document.querySelector("[data-cp-store-banner-name]"); if (name) name.textContent = file.name;
        cover.classList.remove("is-empty"); cover.innerHTML = "";
        const img = document.createElement("img"); img.src = URL.createObjectURL(file); img.alt = ""; cover.append(img);
    });
})();

// Lịch sử đơn hàng (operator 2026-12-07): search by the text of each entry, including the message sent to the buyer (folded);
// accents are optional ("gui qr" finds "Gửi mã QR"). A match inside a sent message opens it. Delegated (soft page swaps).
(() => {
    const fold = text => (text || "").replace(/[đĐ]/g, "d").normalize("NFD").replace(/\p{M}/gu, "").toLowerCase().replace(/\s+/g, " ");
    document.addEventListener("input", e => {
        const input = e.target;
        if (!input.matches?.("[data-cp-history-search]")) return;
        const box = input.closest("[data-cp-order-history]");
        if (!box) return;
        const words = fold(input.value).trim().split(" ").filter(Boolean);
        let shown = 0;
        const items = box.querySelectorAll("[data-cp-history-item]");
        items.forEach(item => {
            const hit = words.every(w => fold(item.textContent).includes(w));
            item.hidden = !hit;
            if (hit) shown++;
            const content = item.querySelector("[data-cp-history-content]");
            if (content) content.open = words.length > 0 && hit && words.some(w => fold(content.querySelector("pre")?.textContent).includes(w));
        });
        const empty = box.querySelector("[data-cp-history-empty]");
        if (empty) empty.hidden = shown > 0;
        const count = box.querySelector("[data-cp-history-count]");
        if (count) count.textContent = words.length ? `${shown}/${items.length} mục khớp` : "";
    });
})();

// Field notes as "?" tooltips (operator 2026-12-07: "làm một cái dấu chấm hỏi với cả cái tiêu đề … click vào thì nó sẽ hiện các
// tooltip để cho không chiếm nhiều cái nội dung", for the whole system). Inside the signed-in pages (#cpMain), a plain
// .cp-hint under a field that has a label becomes a "?" button next to the label; hover, focus or a tap shows the note.
// Notes kept inline: those the page script updates (data-*, id, role, aria-live, hidden), those holding a control, those
// outside a labelled field, and any marked data-cp-hint-inline. The button sits beside the label, not in it, so scripts that
// rewrite a label's text keep working. Runs on each page load and soft page swap (ta:load).
(() => {
    let seq = 0;
    const plain = hint => [...hint.attributes].every(a => a.name === "class" || a.name === "style")
        && !hint.querySelector("input, select, textarea, button");
    const close = except => document.querySelectorAll(".cp-tip.is-open").forEach(t => { if (t !== except) { t.classList.remove("is-open"); t.querySelector("button")?.setAttribute("aria-expanded", "false"); } });
    const place = tip => {
        const bubble = tip.querySelector(".cp-tip__bubble");
        bubble.style.setProperty("--cp-tip-shift", "0px");
        const r = bubble.getBoundingClientRect(), room = document.documentElement.clientWidth - 8;
        const shift = r.right > room ? room - r.right : r.left < 8 ? 8 - r.left : 0;
        bubble.style.setProperty("--cp-tip-shift", shift + "px");
    };
    const open = tip => { close(tip); tip.classList.add("is-open"); tip.querySelector("button").setAttribute("aria-expanded", "true"); place(tip); };
    const build = root => {
        root.querySelectorAll(".cp-hint").forEach(hint => {
            if (hint.closest("[data-cp-hint-inline]") || !plain(hint)) return;
            const field = hint.closest(".cp-field");
            const label = field?.querySelector(".cp-label");
            if (!label || label.closest(".cp-field") !== field || label.compareDocumentPosition(hint) & Node.DOCUMENT_POSITION_PRECEDING) return;
            let tip = label.nextElementSibling?.classList.contains("cp-tip") ? label.nextElementSibling : null;
            if (!tip) {
                const id = "cp-tip-" + (++seq);
                const row = document.createElement("div");
                row.className = "cp-label-row";
                label.replaceWith(row);
                row.append(label);
                tip = document.createElement("span");
                tip.className = "cp-tip";
                const name = (label.textContent || "").replace(/\*/g, "").trim();
                tip.innerHTML = `<button type="button" class="cp-tip__btn" aria-expanded="false" aria-describedby="${id}">?</button><span class="cp-tip__bubble" role="tooltip" id="${id}"></span>`;
                tip.querySelector("button").setAttribute("aria-label", "Giải thích" + (name ? ": " + name : ""));
                row.append(tip);
            }
            const bubble = tip.querySelector(".cp-tip__bubble");
            const part = document.createElement("span");
            part.className = "cp-tip__part";
            part.append(...hint.childNodes);
            bubble.append(part);
            hint.remove();
        });
    };
    const run = () => { const main = document.getElementById("cpMain"); if (main) build(main); };
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", run); else run();
    document.addEventListener("ta:load", run);
    document.addEventListener("click", e => {
        const btn = e.target.closest?.(".cp-tip__btn");
        if (!btn) { if (!e.target.closest?.(".cp-tip__bubble")) close(null); return; }
        e.preventDefault();
        const tip = btn.closest(".cp-tip");
        if (tip.classList.contains("is-open") && tip.dataset.pinned) { delete tip.dataset.pinned; close(null); }
        else { tip.dataset.pinned = "1"; open(tip); }
    });
    document.addEventListener("keydown", e => { if (e.key === "Escape") close(null); });
    document.addEventListener("mouseover", e => { const tip = e.target.closest?.(".cp-tip"); if (tip && !tip.classList.contains("is-open")) open(tip); });
    document.addEventListener("mouseout", e => {
        const tip = e.target.closest?.(".cp-tip");
        if (tip && !tip.contains(e.relatedTarget) && !tip.dataset.pinned) { tip.classList.remove("is-open"); tip.querySelector("button")?.setAttribute("aria-expanded", "false"); }
    });
    document.addEventListener("focusin", e => { const btn = e.target.closest?.(".cp-tip__btn"); if (btn) open(btn.closest(".cp-tip")); });
    document.addEventListener("focusout", e => {
        const tip = e.target.closest?.(".cp-tip");
        if (tip && !tip.contains(e.relatedTarget) && !tip.dataset.pinned) { tip.classList.remove("is-open"); tip.querySelector("button")?.setAttribute("aria-expanded", "false"); }
    });
})();

// Xác nhận pháp lý (operator 2026-12-14): the document tabs show one panel at a time; ticked boxes in hidden panels are still sent.
document.addEventListener('click', function (e) {
    var tab = e.target.closest && e.target.closest('[data-cp-consent-tab]');
    if (!tab) return;
    var kind = tab.getAttribute('data-cp-consent-tab');
    document.querySelectorAll('[data-cp-consent-tab]').forEach(function (t) { t.setAttribute('aria-selected', t === tab ? 'true' : 'false'); });
    document.querySelectorAll('[data-cp-consent]').forEach(function (p) { p.hidden = p.getAttribute('data-cp-consent') !== kind; });
});

// Hiệu quả kinh doanh (operator 2026-12-15): a compact card shows one line of hint; the whole text is its tooltip.
document.querySelectorAll('[data-cp-biz-kpis] .cp-stat__hint, [data-cp-biz-kpis] .cp-stat__value').forEach(function (el) {
    el.title = el.textContent.replace(/\s+/g, ' ').trim();
});
