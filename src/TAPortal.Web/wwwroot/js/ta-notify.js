// Cài đặt thông báo → Zalo OA → "Doanh nghiệp dùng chung OA" (operator 2026-11-30): typing shows the companies of
// Hóa đơn tự động whose name or tax code contains every typed word (accents optional); a click / Enter adds the company to
// the list, × removes it. The hidden field keeps the tax codes (comma separated) that the server validates and saves.
(() => {
    'use strict';
    const TAX = /^[0-9]{10}(-[0-9]{3})?$/;
    const fold = (text) => (text || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase();
    const boxOf = (el) => el?.closest?.('[data-ns-companies]');
    const find = (box) => box.querySelector('[data-ns-companies-find]');
    const list = (box) => box.querySelector('.ta-combo__list');
    const options = (box) => [...box.querySelectorAll('.ta-combo__option')];
    const picked = (box) => [...box.querySelectorAll('[data-ns-companies-picked] [data-tax]')].map((li) => li.dataset.tax);

    const show = (box, open) => { list(box).hidden = !open; find(box).setAttribute('aria-expanded', open ? 'true' : 'false'); };

    const filter = (box) => {
        const words = fold(find(box).value).split(/\s+/).filter(Boolean);
        const taken = new Set(picked(box));
        let shown = 0;
        options(box).forEach((o) => {
            o.hidden = taken.has(o.dataset.tax) || !words.every((w) => fold(o.textContent).includes(w));
            o.classList.remove('is-active');
            o.setAttribute('aria-selected', 'false');
            if (!o.hidden) shown++;
        });
        box.querySelector('[data-ns-companies-empty]').hidden = shown > 0;
        show(box, true);
    };

    const sync = (box) => {
        const codes = picked(box);
        box.querySelector('[data-ns-companies-value]').value = codes.join(', ');
        box.querySelector('[data-ns-companies-none]').hidden = codes.length > 0;
    };

    const add = (box, tax, name) => {
        if (!picked(box).includes(tax)) {
            const li = document.createElement('li');
            li.className = 'ta-chip';
            li.dataset.tax = tax;
            const label = document.createElement('span');
            label.textContent = (name || 'Chưa có tài khoản Hóa đơn tự động') + ' · ' + tax;
            label.title = name || 'Mã số thuế này chưa có tài khoản Hóa đơn tự động';
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'ta-oa-companies__remove';
            remove.setAttribute('aria-label', 'Bỏ ' + (name || tax));
            remove.setAttribute('data-ns-companies-remove', '');
            remove.textContent = '×';
            li.append(label, remove);
            box.querySelector('[data-ns-companies-picked]').append(li);
            sync(box);
        }
        find(box).value = '';
        show(box, false);
    };

    const move = (box, step) => {
        const visible = options(box).filter((o) => !o.hidden);
        if (visible.length === 0) return;
        const index = visible.findIndex((o) => o.classList.contains('is-active'));
        const next = visible[(index + step + visible.length) % visible.length];
        visible.forEach((o) => { o.classList.toggle('is-active', o === next); o.setAttribute('aria-selected', o === next ? 'true' : 'false'); });
        next.scrollIntoView({ block: 'nearest' });
    };

    document.addEventListener('input', (event) => {
        const box = boxOf(event.target);
        if (box && event.target.matches('[data-ns-companies-find]')) filter(box);
    });
    document.addEventListener('focusin', (event) => {
        const box = boxOf(event.target);
        if (box && event.target.matches('[data-ns-companies-find]')) filter(box);
    });
    document.addEventListener('focusout', (event) => {
        const box = boxOf(event.target);
        if (box && !box.contains(event.relatedTarget)) show(box, false);
    });
    // pointerdown, not click: the company is added before the search box loses focus and the list closes.
    document.addEventListener('pointerdown', (event) => {
        const option = event.target.closest?.('.ta-combo__option');
        const box = boxOf(option);
        if (option && box) { event.preventDefault(); add(box, option.dataset.tax, option.dataset.name); }
    });
    document.addEventListener('click', (event) => {
        const remove = event.target.closest?.('[data-ns-companies-remove]');
        const box = boxOf(remove);
        if (!remove || !box) return;
        remove.closest('[data-tax]').remove();
        sync(box);
        find(box).focus();
    });
    document.addEventListener('keydown', (event) => {
        if (!event.target.matches?.('[data-ns-companies-find]')) return;
        const box = boxOf(event.target);
        const open = !list(box).hidden;
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') { event.preventDefault(); if (!open) filter(box); move(box, event.key === 'ArrowDown' ? 1 : -1); }
        else if (event.key === 'Enter') {
            // Enter never sends the channel form from the search box.
            event.preventDefault();
            const active = box.querySelector('.ta-combo__option.is-active:not([hidden])') || options(box).find((o) => !o.hidden);
            const typed = event.target.value.trim();
            if (active && typed !== '') add(box, active.dataset.tax, active.dataset.name);
            else if (TAX.test(typed)) add(box, typed, null);
        }
        else if (event.key === 'Escape' && open) { event.preventDefault(); show(box, false); }
        else if (event.key === 'Backspace' && event.target.value === '') {
            const last = box.querySelector('[data-ns-companies-picked] [data-tax]:last-child');
            if (last) { last.remove(); sync(box); }
        }
    });
})();
