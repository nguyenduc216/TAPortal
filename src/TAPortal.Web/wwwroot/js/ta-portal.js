(() => {
    'use strict';

    const setButtonLoading = (button) => {
        if (!button || button.classList.contains('ta-action-loading')) return;
        const width = button.getBoundingClientRect().width;
        const loadingText = button.dataset.taLoadingText || 'Đang xử lý...';
        button.dataset.taOriginalHtml = button.innerHTML;
        if (width) button.style.minWidth = `${Math.ceil(width)}px`;
        button.disabled = true;
        button.setAttribute('aria-busy', 'true');
        button.classList.add('ta-action-loading');
        button.innerHTML = `<span class="spinner-border spinner-border-sm" aria-hidden="true"></span><span>${loadingText}</span>`;
    };

    // Full-page submits only (login page): forms inside the shell are submitted in the background by ta-shell.js.
    document.addEventListener('submit', (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || event.defaultPrevented) return;
        if (form.dataset.taSubmitting === 'true') {
            event.preventDefault();
            return;
        }
        form.dataset.taSubmitting = 'true';
        setButtonLoading(event.submitter || form.querySelector('[type="submit"]'));
    });

    // Bootstrap modals live at <body> level so no ancestor stacking context (page transition, sticky shell) can put
    // the modal under its own backdrop.
    document.addEventListener('hidden.bs.modal', (event) => {
        event.target.querySelectorAll('.password-rules li').forEach((item) => item.classList.remove('ok', 'fail'));
    });

    // Searchable dropdowns: every select.form-select gets a combobox with live search. The native <select> stays in
    // the form (hidden) and remains the submitted value, so model binding, onchange handlers and validation are unchanged.
    const fold = (text) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLocaleLowerCase('vi');
    const iconHtml = (id) => document.getElementById(id)?.innerHTML ?? '';
    let selectSeq = 0;
    let openSelect = null;

    const enhanceSelect = (select) => {
        if (select.dataset.taEnhanced || select.multiple || select.hasAttribute('data-ta-native')) return;
        select.dataset.taEnhanced = 'true';
        const uid = `taSelect${++selectSeq}`;
        const small = select.classList.contains('form-select-sm');
        const wrap = document.createElement('div');
        wrap.className = 'ta-select' + (small ? ' ta-select--sm' : '');
        if (select.style.width) wrap.style.width = select.style.width;
        select.parentNode.insertBefore(wrap, select);
        wrap.appendChild(select);
        select.classList.add('ta-select__native');
        select.tabIndex = -1;
        select.setAttribute('aria-hidden', 'true');

        const trigger = document.createElement('button');
        trigger.type = 'button';
        trigger.id = `${uid}Trigger`;
        trigger.className = `form-select ta-select__trigger${small ? ' form-select-sm' : ''}`;
        trigger.setAttribute('aria-haspopup', 'listbox');
        trigger.setAttribute('aria-expanded', 'false');
        wrap.appendChild(trigger);
        const label = select.id ? document.querySelector(`label[for="${CSS.escape(select.id)}"]`) : null;
        if (label) label.htmlFor = trigger.id;
        const name = () => label?.textContent.trim() || select.getAttribute('aria-label') || '';

        const popup = document.createElement('div');
        popup.className = 'ta-select__popup';
        popup.hidden = true;
        popup.innerHTML = `<div class="ta-input-icon">${iconHtml('taIconSearch')}<input type="text" class="form-control form-control-sm" role="combobox" aria-autocomplete="list" aria-expanded="true" aria-controls="${uid}List" autocomplete="off" placeholder="Tìm kiếm..." aria-label="Tìm trong danh sách" /></div><ul class="ta-select__list" role="listbox" id="${uid}List"></ul><div class="ta-select__empty" hidden>Không tìm thấy kết quả</div>`;
        popup.dataset.taTransient = 'true';
        (select.closest('.modal, dialog') || document.body).appendChild(popup);
        const search = popup.querySelector('input');
        const list = popup.querySelector('ul');
        const empty = popup.querySelector('.ta-select__empty');
        let items = [];
        let active = -1;

        const sync = () => {
            const option = select.options[select.selectedIndex];
            const text = option ? option.text : '';
            trigger.textContent = text || ' ';
            trigger.disabled = select.disabled;
            trigger.setAttribute('aria-label', name() ? `${name()}: ${text}` : text);
        };
        const build = () => {
            list.innerHTML = '';
            items = [];
            Array.from(select.children).forEach((node) => {
                const options = node.tagName === 'OPTGROUP' ? Array.from(node.children) : [node];
                if (node.tagName === 'OPTGROUP') {
                    const group = document.createElement('li');
                    group.className = 'ta-select__group';
                    group.setAttribute('role', 'presentation');
                    group.textContent = node.label;
                    list.appendChild(group);
                }
                options.forEach((option) => {
                    const li = document.createElement('li');
                    li.id = `${uid}Opt${items.length}`;
                    li.className = 'ta-select__option';
                    li.setAttribute('role', 'option');
                    li.setAttribute('aria-selected', String(option.selected));
                    if (option.disabled) li.setAttribute('aria-disabled', 'true');
                    li.innerHTML = `<span class="ta-select__text"></span>${option.selected ? iconHtml('taIconCheck') : ''}`;
                    li.querySelector('.ta-select__text').textContent = option.text;
                    li.addEventListener('mousedown', (event) => event.preventDefault());
                    li.addEventListener('click', () => choose(option));
                    list.appendChild(li);
                    items.push({ li, option, key: fold(option.text) });
                });
            });
        };
        const visible = () => items.filter((item) => !item.li.hidden && !item.option.disabled);
        const setActive = (index) => {
            const pool = visible();
            items.forEach((item) => item.li.classList.remove('is-active'));
            active = pool.length === 0 ? -1 : Math.max(0, Math.min(index, pool.length - 1));
            if (active < 0) { search.removeAttribute('aria-activedescendant'); return; }
            pool[active].li.classList.add('is-active');
            search.setAttribute('aria-activedescendant', pool[active].li.id);
            pool[active].li.scrollIntoView({ block: 'nearest' });
        };
        const filter = () => {
            const query = fold(search.value.trim());
            items.forEach((item) => { item.li.hidden = query !== '' && !item.key.includes(query); });
            list.querySelectorAll('.ta-select__group').forEach((group) => {
                let next = group.nextElementSibling, any = false;
                while (next && !next.classList.contains('ta-select__group')) { if (!next.hidden) any = true; next = next.nextElementSibling; }
                group.hidden = !any;
            });
            empty.hidden = items.some((item) => !item.li.hidden);
            setActive(0);
        };
        const place = () => {
            const rect = trigger.getBoundingClientRect();
            popup.style.minWidth = `${Math.max(rect.width, 240)}px`;
            popup.style.left = `${Math.min(rect.left, window.innerWidth - Math.max(rect.width, 240) - 8)}px`;
            const below = window.innerHeight - rect.bottom;
            const height = popup.offsetHeight;
            popup.style.top = below < height + 8 && rect.top > below ? `${rect.top - height - 4}px` : `${rect.bottom + 4}px`;
        };
        const close = (focusTrigger) => {
            if (popup.hidden) return;
            popup.hidden = true;
            trigger.setAttribute('aria-expanded', 'false');
            if (openSelect === api) openSelect = null;
            if (focusTrigger) trigger.focus();
        };
        const open = () => {
            if (select.disabled) return;
            openSelect?.close(false);
            build();
            search.value = '';
            popup.hidden = false;
            filter();
            const selected = visible().findIndex((item) => item.option.selected);
            setActive(selected < 0 ? 0 : selected);
            place();
            trigger.setAttribute('aria-expanded', 'true');
            openSelect = api;
            search.focus();
        };
        const choose = (option) => {
            if (option.disabled) return;
            const changed = select.value !== option.value;
            select.value = option.value;
            trigger.classList.remove('is-invalid');
            wrap.querySelector('.ta-select__error')?.remove();
            sync();
            close(true);
            if (changed) select.dispatchEvent(new Event('change', { bubbles: true }));
        };
        const api = { close, place, popup, wrap };

        trigger.addEventListener('click', () => (popup.hidden ? open() : close(true)));
        trigger.addEventListener('keydown', (event) => {
            if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(event.key)) { event.preventDefault(); open(); }
        });
        search.addEventListener('input', filter);
        search.addEventListener('keydown', (event) => {
            const pool = visible();
            if (event.key === 'ArrowDown') { event.preventDefault(); setActive(active + 1); }
            else if (event.key === 'ArrowUp') { event.preventDefault(); setActive(active - 1); }
            else if (event.key === 'Home') { event.preventDefault(); setActive(0); }
            else if (event.key === 'End') { event.preventDefault(); setActive(pool.length - 1); }
            else if (event.key === 'Enter') { event.preventDefault(); if (active >= 0) choose(pool[active].option); }
            else if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); close(true); }
            else if (event.key === 'Tab') close(false);
        });
        // Required selects are hidden from the browser's own bubble: show the message on the visible control instead.
        select.addEventListener('invalid', (event) => {
            event.preventDefault();
            trigger.classList.add('is-invalid');
            if (!wrap.querySelector('.ta-select__error')) wrap.insertAdjacentHTML('beforeend', '<div class="invalid-feedback d-block ta-select__error">Vui lòng chọn một mục trong danh sách.</div>');
            trigger.focus();
        });
        select.addEventListener('change', sync);
        sync();
    };

    document.addEventListener('mousedown', (event) => {
        if (openSelect && !openSelect.popup.contains(event.target) && !openSelect.wrap.contains(event.target)) openSelect.close(false);
    });
    window.addEventListener('resize', () => openSelect?.place());
    document.addEventListener('scroll', (event) => {
        if (openSelect && !openSelect.popup.contains(event.target)) openSelect.place();
    }, true);
    document.addEventListener('hide.bs.modal', () => openSelect?.close(false));

    // Page initialisation: runs on first load and again after every soft navigation (ta:load from ta-shell.js).
    const init = () => {
        // Bootstrap modals live at <body> level so no ancestor stacking context can put a modal under its own backdrop.
        document.querySelectorAll('.ta-content .modal').forEach((modal) => {
            modal.dataset.taTransient = 'true';
            document.body.appendChild(modal);
        });
        document.querySelectorAll('select.form-select').forEach(enhanceSelect);
        // Reopen a modal re-rendered by the server after a validation error (keeps the entered values).
        document.querySelectorAll('.modal[data-ta-open="true"]').forEach((element) => {
            if (window.bootstrap?.Modal) window.bootstrap.Modal.getOrCreateInstance(element).show();
        });
        document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach((element) => {
            if (window.bootstrap?.Tooltip) window.bootstrap.Tooltip.getOrCreateInstance(element);
        });
    };
    // Before content is swapped: close popups/modals of the old page and drop everything it moved to <body>.
    document.addEventListener('ta:before-swap', () => {
        openSelect?.close(false);
        document.querySelectorAll('.modal.show').forEach((modal) => window.bootstrap?.Modal.getInstance(modal)?.dispose());
        document.querySelectorAll('.modal-backdrop, [data-ta-transient]').forEach((element) => element.remove());
        document.body.classList.remove('modal-open');
        document.body.style.removeProperty('overflow');
        document.body.style.removeProperty('padding-right');
        document.querySelectorAll('.tooltip').forEach((element) => element.remove());
    });
    document.addEventListener('ta:load', init);
    init();
    window.addEventListener('pageshow', () => {
        document.querySelectorAll('form[data-ta-submitting="true"]').forEach((form) => delete form.dataset.taSubmitting);
        document.querySelectorAll('.ta-action-loading').forEach((button) => {
            if (button.dataset.taOriginalHtml) button.innerHTML = button.dataset.taOriginalHtml;
            button.disabled = false;
            button.removeAttribute('aria-busy');
            button.style.minWidth = '';
            button.classList.remove('ta-action-loading');
        });
    });
})();

// Customer form (Admin → Khách hàng): "Tra cứu" fills name and address from the tax code (public business register), and a
// new customer's code is suggested from the name until staff type their own code.
(() => {
    'use strict';
    const lookup = async (button, overwrite) => {
        const form = button.closest('form');
        const input = form?.querySelector('[data-ta-tax-input]');
        const msg = form?.querySelector('[data-ta-tax-msg]');
        const code = (input?.value || '').replace(/\s+/g, '');
        if (!input || !msg) return;
        const say = (text, tone) => { msg.textContent = text; msg.classList.toggle('text-success', tone === 'ok'); msg.classList.toggle('text-danger', tone === 'error'); };
        if (!/^\d{10}(-\d{3})?$/.test(code)) { if (overwrite) say('Chỉ tra cứu được mã số thuế doanh nghiệp 10 chữ số (hoặc 10-3).', 'error'); return; }
        if (button.dataset.busy) return;
        button.dataset.busy = 'true';
        button.disabled = true;
        say('Đang tra cứu mã số thuế…');
        try {
            const r = await fetch(button.dataset.taTaxLookup + '?code=' + encodeURIComponent(code), { credentials: 'same-origin', headers: { Accept: 'application/json' } });
            if (!r.ok) throw new Error();
            const s = await r.json();
            if (!s.ok) { say(s.message, 'error'); return; }
            [[button.dataset.taFillName, s.name], [button.dataset.taFillAddress, s.address]].forEach(([selector, value]) => {
                const target = selector && value ? form.querySelector(selector) : null;
                if (target && (overwrite || !target.value.trim())) { target.value = value; target.dispatchEvent(new Event('input', { bubbles: true })); }
            });
            say(s.message + (s.taxStatus ? ' Tình trạng: ' + s.taxStatus + '.' : ''), 'ok');
        } catch {
            say('Tạm thời chưa tra cứu được. Vui lòng nhập tay.', 'error');
        } finally {
            button.disabled = false;
            delete button.dataset.busy;
        }
    };
    document.addEventListener('click', (event) => {
        const button = event.target.closest?.('[data-ta-tax-lookup]');
        if (button) lookup(button, true);
    });
    document.addEventListener('keydown', (event) => {
        if (event.key !== 'Enter' || !event.target.matches?.('[data-ta-tax-input]')) return;
        event.preventDefault();
        const button = event.target.form?.querySelector('[data-ta-tax-lookup]');
        if (button) lookup(button, true);
    });

    // Code suggestion: fills the code while it is empty or still the last suggestion (never over a code staff typed).
    let timer = 0;
    document.addEventListener('input', (event) => {
        const field = event.target;
        if (!(field instanceof HTMLElement)) return;
        const codeInput = field.form?.querySelector('[data-ta-code-suggest]');
        if (!codeInput) return;
        if (field === codeInput) { codeInput.dataset.taTyped = codeInput.value.trim() !== '' && codeInput.value !== codeInput.dataset.taSuggested ? 'true' : ''; return; }
        if (!field.matches(codeInput.dataset.taCodeFrom || '#Name') || codeInput.dataset.taTyped === 'true') return;
        clearTimeout(timer);
        timer = setTimeout(async () => {
            const name = field.value.trim();
            if (!name) { if (codeInput.value === codeInput.dataset.taSuggested) codeInput.value = ''; return; }
            try {
                const r = await fetch(codeInput.dataset.taCodeSuggest + '?name=' + encodeURIComponent(name), { credentials: 'same-origin', headers: { Accept: 'application/json' } });
                if (!r.ok) return;
                const s = await r.json();
                if (codeInput.dataset.taTyped === 'true' || !s.code) return;
                codeInput.value = s.code;
                codeInput.dataset.taSuggested = s.code;
            } catch { /* suggestion only */ }
        }, 350);
    });
})();


// Customer Workspace → "Tài khoản hệ thống": reveal / copy a stored password or PIN. Each click is one POST (the server
// writes an audit row per request); a revealed value is masked again after 30 seconds and is never cached here.
(() => {
    'use strict';
    const MASK = '••••••••';
    const fetchSecret = async (row) => {
        const scope = row.closest('[data-ta-secret-scope]');
        const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if (!scope || !token) throw new Error('Trang chưa sẵn sàng, vui lòng tải lại.');
        const body = new URLSearchParams({ accountId: row.dataset.taSecretAccount, field: row.dataset.taSecretField, __RequestVerificationToken: token });
        const response = await fetch(scope.dataset.taSecretUrl, { method: 'POST', credentials: 'same-origin', headers: { 'X-TA-Soft': '1' }, body });
        const data = await response.json().catch(() => ({}));
        if (!response.ok || typeof data.value !== 'string') throw new Error(data.error || 'Không lấy được thông tin (mã ' + response.status + ').');
        return data.value;
    };
    document.addEventListener('click', async (event) => {
        const button = event.target.closest('[data-ta-secret-action]');
        const row = button?.closest('[data-ta-secret]');
        if (!row) return;
        event.preventDefault();
        const output = row.querySelector('[data-ta-secret-value]');
        if (button.dataset.taSecretAction === 'reveal' && output.dataset.taShown === 'true') {
            output.textContent = MASK;
            delete output.dataset.taShown;
            return;
        }
        button.disabled = true;
        try {
            const value = await fetchSecret(row);
            if (button.dataset.taSecretAction === 'copy') {
                await navigator.clipboard.writeText(value);
                const label = button.textContent;
                button.textContent = 'Đã chép';
                setTimeout(() => { button.textContent = label; }, 1500);
            } else {
                output.textContent = value;
                output.dataset.taShown = 'true';
                clearTimeout(Number(output.dataset.taTimer));
                output.dataset.taTimer = String(setTimeout(() => { output.textContent = MASK; delete output.dataset.taShown; }, 30000));
            }
        } catch (error) {
            window.alert(error.message);
        } finally {
            button.disabled = false;
        }
    });
})();

// <form data-ta-confirm="..."> asks before submitting. The text comes from an attribute (HTML-encoded by Razor and
// never evaluated as script), unlike an inline onsubmit="confirm('@value')", where entity-decoded quotes break out of
// the JS string. Capture phase: runs before the loading-button and soft-navigation handlers.
document.addEventListener('submit', (event) => {
    const form = event.target.closest && event.target.closest('form[data-ta-confirm]');
    if (form && !window.confirm(form.dataset.taConfirm)) {
        event.preventDefault();
        event.stopImmediatePropagation();
    }
}, true);

// ⋮ menus in the sticky actions column: lift the open cell above the next rows (fallback for browsers without :has).
(() => {
    const cell = (event) => event.target?.closest?.('td.ta-col-actions');
    document.addEventListener('show.bs.dropdown', (event) => cell(event)?.classList.add('ta-menu-open'));
    document.addEventListener('hidden.bs.dropdown', (event) => cell(event)?.classList.remove('ta-menu-open'));
})();

// Ảnh đại diện: crop the chosen picture to a centred square, shrink it to 320 px JPEG, then send the form.
(() => {
    const SIZE = 320;
    const shrink = (file) => new Promise((resolve, reject) => {
        const url = URL.createObjectURL(file);
        const img = new Image();
        img.onload = () => {
            const side = Math.min(img.naturalWidth, img.naturalHeight);
            const canvas = document.createElement('canvas');
            canvas.width = SIZE; canvas.height = SIZE;
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#fff'; ctx.fillRect(0, 0, SIZE, SIZE);
            ctx.drawImage(img, (img.naturalWidth - side) / 2, (img.naturalHeight - side) / 2, side, side, 0, 0, SIZE, SIZE);
            URL.revokeObjectURL(url);
            canvas.toBlob((blob) => blob ? resolve(blob) : reject(new Error('toBlob')), 'image/jpeg', 0.86);
        };
        img.onerror = () => { URL.revokeObjectURL(url); reject(new Error('decode')); };
        img.src = url;
    });
    document.addEventListener('change', async (event) => {
        const input = event.target;
        if (!(input instanceof HTMLInputElement) || !input.matches('[data-ta-photo-input]') || !input.files?.length) return;
        const form = input.closest('form');
        try {
            const blob = await shrink(input.files[0]);
            const data = new DataTransfer();
            data.items.add(new File([blob], 'avatar.jpg', { type: 'image/jpeg' }));
            input.files = data.files;
        } catch {
            // Not decodable here (e.g. HEIC): send the file as is; the server explains what it accepts.
        }
        form.requestSubmit ? form.requestSubmit() : form.submit();
    });

    // Chụp ảnh: the picture goes into the photo input, whose change handler above shrinks and sends it.
    const use = (form, file) => {
        const input = form.querySelector('[data-ta-photo-input]');
        const data = new DataTransfer();
        data.items.add(file);
        input.files = data.files;
        input.dispatchEvent(new Event('change', { bubbles: true }));
    };
    document.addEventListener('change', (event) => {
        const input = event.target;
        if (input instanceof HTMLInputElement && input.matches('[data-ta-photo-capture]') && input.files?.length)
            use(input.closest('form'), input.files[0]);
    });

    // Phones and tablets: the native camera (capture="user"). Computers: the webcam in a dialog.
    const touch = () => window.matchMedia('(pointer: coarse)').matches;
    const webcam = async (form) => {
        const stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'user', width: { ideal: 1280 }, height: { ideal: 720 } }, audio: false });
        const dialog = document.createElement('dialog');
        dialog.className = 'ta-camera-dialog';
        dialog.innerHTML = '<div class="ta-camera-dialog__body"><video autoplay playsinline muted></video></div>'
            + '<div class="ta-camera-dialog__actions"><button type="button" class="btn" data-cam-cancel>Hủy</button>'
            + '<button type="button" class="btn btn-primary" data-cam-shot>Chụp</button></div>';
        document.body.appendChild(dialog);
        const video = dialog.querySelector('video');
        video.srcObject = stream;
        const close = () => { stream.getTracks().forEach(t => t.stop()); dialog.close(); dialog.remove(); };
        dialog.addEventListener('cancel', close);
        dialog.querySelector('[data-cam-cancel]').addEventListener('click', close);
        dialog.querySelector('[data-cam-shot]').addEventListener('click', () => {
            const canvas = document.createElement('canvas');
            canvas.width = video.videoWidth; canvas.height = video.videoHeight;
            const ctx = canvas.getContext('2d');
            ctx.translate(canvas.width, 0); ctx.scale(-1, 1);              // as seen in the preview (mirror)
            ctx.drawImage(video, 0, 0);
            canvas.toBlob((blob) => { close(); if (blob) use(form, new File([blob], 'camera.jpg', { type: 'image/jpeg' })); }, 'image/jpeg', 0.92);
        });
        dialog.showModal();
    };
    document.addEventListener('click', async (event) => {
        const button = event.target?.closest?.('[data-ta-photo-camera]');
        if (!button) return;
        event.preventDefault();
        const form = button.closest('form');
        const native = form.querySelector('[data-ta-photo-capture]');
        if (touch() || !navigator.mediaDevices?.getUserMedia) { native.click(); return; }
        try { await webcam(form); }
        catch (e) {
            if (e && (e.name === 'NotAllowedError' || e.name === 'SecurityError')) alert('Trình duyệt chưa cho phép dùng camera. Mở cài đặt trang (biểu tượng cạnh thanh địa chỉ) > Camera > Cho phép.');
            else if (e && e.name === 'NotFoundError') alert('Không tìm thấy camera trên máy này. Hãy chọn ảnh có sẵn.');
            else native.click();
        }
    });
})();

// Sign-in captcha (operator 2026-12-07): "Đổi mã khác" draws a new picture and clears the answer.
document.addEventListener('click', function (event) {
    if (!event.target.closest('[data-ta-login-captcha-refresh]')) return;
    var img = document.querySelector('[data-ta-login-captcha-img]');
    if (img) img.src = img.src.split('?')[0] + '?t=' + Date.now();
    var input = document.getElementById('captchaAnswer');
    if (input) { input.value = ''; input.focus(); }
});
