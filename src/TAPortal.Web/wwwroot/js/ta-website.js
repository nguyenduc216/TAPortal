// Admin → Website TA editors: repeatable section items, image picker (library + upload), section order on a page, the
// article rich-text editor and character counters. Loaded on every page (the shell swaps <main> without running page
// scripts), so everything uses delegated listeners and initialises on DOMContentLoaded and ta:load.
(() => {
    'use strict';
    const MEDIA_ADMIN = '/WebsiteMedia/File/';
    const MEDIA_PUBLIC = '/media/';

    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';

    // ---- Media upload ----------------------------------------------------------------------------------------------------
    // Images and PDFs go in one request. An MP4 larger than one part (IIS refuses requests above 30 MB) is sent in 16 MB parts
    // to /WebsiteMedia/UploadChunk; the last part answers with the stored item. Resolves to { ok, data }.
    const CHUNK = 16 * 1024 * 1024;
    const post = async (url, body) => {
        const response = await fetch(url, { method: 'POST', body, credentials: 'same-origin', headers: { Accept: 'application/json' } });
        return { ok: response.ok, data: await response.json().catch(() => ({})) };
    };
    const uploadMedia = async (file, kind, alt, progress) => {
        if (kind !== 'video' || file.size <= CHUNK) {
            const body = new FormData();
            body.append('file', file);
            body.append('kind', kind);
            if (alt) body.append('alt', alt);
            body.append('__RequestVerificationToken', token());
            return post('/WebsiteMedia/Upload', body);
        }
        const upload = crypto.randomUUID ? crypto.randomUUID() : Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2, '0')).join('');
        const parts = Math.ceil(file.size / CHUNK);
        let last = { ok: false, data: {} };
        for (let i = 0; i < parts; i++) {
            progress?.(Math.round(i * 100 / parts));
            const body = new FormData();
            body.append('chunk', file.slice(i * CHUNK, Math.min(file.size, (i + 1) * CHUNK)), file.name);
            body.append('upload', upload);
            body.append('index', String(i));
            body.append('total', String(file.size));
            body.append('name', file.name);
            if (alt) body.append('alt', alt);
            body.append('__RequestVerificationToken', token());
            last = await post('/WebsiteMedia/UploadChunk', body);
            if (!last.ok) return last;
        }
        progress?.(100);
        return last;
    };
    // Media page form: videos above one part are sent in parts (capture phase, before the Portal shell sends the form).
    document.addEventListener('submit', async (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || form.dataset.mediaUpload !== 'video') return;
        const file = form.querySelector('input[type=file]')?.files?.[0];
        if (!file || file.size <= CHUNK) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        const button = form.querySelector('button[type=submit]');
        const label = button?.querySelector('span');
        const text = label?.textContent;
        if (file.size > 200 * 1024 * 1024) { window.alert('Video MP4 tối đa 200 MB. Video lớn hơn hãy đưa lên YouTube rồi dán link.'); return; }
        if (button) button.disabled = true;
        try {
            const result = await uploadMedia(file, 'video', form.querySelector('[name=alt]')?.value || '', p => { if (label) label.textContent = `Đang tải ${p}%`; });
            if (!result.ok) { window.alert(result.data.error || 'Không tải lên được (thiếu quyền hoặc lỗi máy chủ).'); return; }
            window.location.assign('/WebsiteMedia?kind=video');
        } catch { window.alert('Không kết nối được máy chủ.'); }
        finally { if (button) button.disabled = false; if (label) label.textContent = text; }
    }, true);

    // ---- Repeatable list items (section editor) --------------------------------------------------------------------
    // Names look like c.items[3].title; nested lists are not used. Items are renumbered 0..n-1 in DOM order.
    const renumber = (list) => {
        const base = list.dataset.taWebList;
        const items = [...list.querySelector('.ta-web-list__items').children];
        items.forEach((item, i) => {
            item.querySelector('.ta-web-item__no').textContent = '#' + (i + 1);
            item.querySelectorAll('[name]').forEach((el) => {
                if (el.name.startsWith(base + '[')) el.name = el.name.replace(/^([^\[]+)\[(\d+|__i__)\]/, `$1[${i}]`);
            });
            item.querySelectorAll('[id]').forEach((el) => {
                const label = item.querySelector(`label[for="${el.id}"]`);
                const id = el.name ? el.name.replace(/[.\[\]]/g, '_') : el.id;
                if (label) label.htmlFor = id;
                el.id = id;
            });
        });
        const count = list.querySelector('.ta-web-list__head small');
        if (count) count.textContent = `${items.length} / tối đa ${list.dataset.max} mục`;
        const add = list.querySelector('[data-ta-item="add"]');
        if (add) add.disabled = items.length >= Number(list.dataset.max || 99);
    };

    document.addEventListener('click', (event) => {
        const button = event.target.closest('[data-ta-item]');
        if (!button) return;
        const list = button.closest('[data-ta-web-list]');
        if (!list) return;
        const container = list.querySelector('.ta-web-list__items');
        const item = button.closest('[data-ta-web-item]');
        const action = button.dataset.taItem;
        if (action === 'add') {
            const template = list.querySelector('template[data-ta-web-template]');
            const node = template.content.firstElementChild.cloneNode(true);
            container.appendChild(node);
            renumber(list);
            node.querySelector('input,textarea')?.focus();
        } else if (action === 'remove' && item) {
            const filled = [...item.querySelectorAll('input:not([type=hidden]),textarea')].some((el) => el.value.trim());
            if (filled && !window.confirm('Xóa mục này?')) return;
            item.remove();
            renumber(list);
        } else if (action === 'copy' && item) {
            const clone = item.cloneNode(true);
            item.querySelectorAll('textarea').forEach((t, i) => { clone.querySelectorAll('textarea')[i].value = t.value; });
            item.after(clone);
            renumber(list);
        } else if (action === 'up' && item?.previousElementSibling) {
            item.previousElementSibling.before(item);
            renumber(list);
        } else if (action === 'down' && item?.nextElementSibling) {
            item.nextElementSibling.after(item);
            renumber(list);
        }
    });

    // ---- Section order on a page -----------------------------------------------------------------------------------
    document.addEventListener('click', (event) => {
        const button = event.target.closest('[data-ta-move]');
        if (!button) return;
        const row = button.closest('.ta-web-section');
        if (!row) return;
        if (button.dataset.taMove === '-1' && row.previousElementSibling) row.previousElementSibling.before(row);
        if (button.dataset.taMove === '1' && row.nextElementSibling) row.nextElementSibling.after(row);
        row.closest('form')?.classList.add('is-dirty');
        button.focus();
    });
    document.addEventListener('change', (event) => {
        const box = event.target.closest('[data-ta-web-visible]');
        if (box) box.closest('.ta-web-section')?.classList.toggle('is-hidden', !box.checked);
    });

    // ---- Media picker (images, videos, PDF files) ------------------------------------------------------------------------
    const KINDS = {
        image: { title: 'Chọn ảnh', search: 'Tìm ảnh...', upload: 'Tải ảnh mới', accept: 'image/png,image/jpeg,image/webp,image/gif', max: 5, empty: 'Thư viện chưa có ảnh. Bấm "Tải ảnh mới".' },
        video: { title: 'Chọn video', search: 'Tìm video...', upload: 'Tải video MP4', accept: 'video/mp4', max: 200, empty: 'Chưa có video. Tải MP4 lên hoặc thêm link YouTube ở trang Media.' },
        file: { title: 'Chọn tệp PDF', search: 'Tìm tệp...', upload: 'Tải PDF mới', accept: 'application/pdf', max: 10, empty: 'Chưa có tệp PDF. Bấm "Tải PDF mới".' }
    };
    let dialog = null;
    let onPick = null;
    let kind = 'image';

    const ensureDialog = () => {
        if (dialog && document.body.contains(dialog)) return dialog;
        dialog = document.createElement('dialog');
        dialog.className = 'ta-web-picker';
        dialog.innerHTML = `
            <div class="ta-web-picker__head"><b data-picker-title>Chọn ảnh</b><button class="btn btn-sm" type="button" data-picker-close aria-label="Đóng">✕</button></div>
            <div class="ta-web-picker__tools">
                <input class="form-control" type="search" data-picker-search />
                <label class="btn btn-ta-gold mb-0"><span data-picker-upload-label>Tải ảnh mới</span><input type="file" hidden data-picker-upload /></label>
            </div>
            <p class="ta-web-picker__msg" data-picker-msg></p>
            <div class="ta-web-picker__grid" data-picker-grid></div>`;
        document.body.appendChild(dialog);
        let timer = 0;
        dialog.querySelector('[data-picker-search]').addEventListener('input', (e) => {
            window.clearTimeout(timer);
            timer = window.setTimeout(() => load(e.target.value), 250);
        });
        dialog.querySelector('[data-picker-upload]').addEventListener('change', async (e) => {
            const file = e.target.files[0];
            if (!file) return;
            const msg = dialog.querySelector('[data-picker-msg]');
            const k = KINDS[kind];
            if (file.size > k.max * 1024 * 1024) { msg.textContent = `Tệp tối đa ${k.max} MB.`; e.target.value = ''; return; }
            msg.textContent = 'Đang tải lên...';
            try {
                const { ok, data } = await uploadMedia(file, kind, '', p => { msg.textContent = `Đang tải lên... ${p}%`; });
                if (!ok) { msg.textContent = data.error || 'Không tải lên được (thiếu quyền hoặc lỗi máy chủ).'; return; }
                msg.textContent = '';
                choose(data);
            } catch { msg.textContent = 'Không kết nối được máy chủ.'; }
            e.target.value = '';
        });
        // A plain button, not <form method="dialog">: the Portal shell intercepts every form submit and would navigate.
        dialog.addEventListener('click', (e) => {
            if (e.target.closest('[data-picker-close]')) { dialog.close(); return; }
            const tile = e.target.closest('[data-picker-item]');
            if (tile) choose(JSON.parse(tile.dataset.pickerItem));
        });
        return dialog;
    };

    const choose = (item) => {
        dialog.close();
        if (onPick) onPick(item);
    };

    const load = async (q) => {
        const grid = dialog.querySelector('[data-picker-grid]');
        const msg = dialog.querySelector('[data-picker-msg]');
        grid.innerHTML = '';
        msg.textContent = 'Đang tải...';
        try {
            const response = await fetch('/WebsiteMedia/Picker?kind=' + kind + '&q=' + encodeURIComponent(q || ''), { credentials: 'same-origin', headers: { Accept: 'application/json' } });
            if (!response.ok) { msg.textContent = 'Không đọc được thư viện Media.'; return; }
            const items = await response.json();
            msg.textContent = items.length ? '' : KINDS[kind].empty;
            for (const item of items) {
                const tile = document.createElement('button');
                tile.type = 'button';
                tile.className = 'ta-web-picker__item';
                tile.dataset.pickerItem = JSON.stringify(item);
                if (item.thumb) {
                    const img = document.createElement('img');
                    img.src = item.thumb;
                    img.alt = item.alt || '';
                    img.loading = 'lazy';
                    tile.append(img);
                } else {
                    const badge = document.createElement('span');
                    badge.className = 'ta-web-picker__badge';
                    badge.textContent = item.kind === 'file' ? 'PDF' : 'MP4';
                    tile.append(badge);
                }
                const name = document.createElement('span');
                name.textContent = item.name;
                tile.append(name);
                grid.appendChild(tile);
            }
        } catch { msg.textContent = 'Không kết nối được máy chủ.'; }
    };

    const openPicker = (callback, pickKind = 'image') => {
        ensureDialog();
        kind = KINDS[pickKind] ? pickKind : 'image';
        const k = KINDS[kind];
        onPick = callback;
        dialog.querySelector('[data-picker-title]').textContent = k.title;
        dialog.querySelector('[data-picker-upload-label]').textContent = k.upload;
        dialog.querySelector('[data-picker-upload]').accept = k.accept;
        const search = dialog.querySelector('[data-picker-search]');
        search.value = '';
        search.placeholder = k.search;
        dialog.showModal();
        load('');
    };

    const esc = (text) => String(text || '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

    document.addEventListener('click', (event) => {
        const pick = event.target.closest('[data-ta-image-pick]');
        const clear = event.target.closest('[data-ta-image-clear]');
        const box = (pick || clear)?.closest('[data-ta-web-image]');
        if (!box) return;
        const value = box.querySelector('[data-ta-image-value]');
        const preview = box.querySelector('[data-ta-image-preview]');
        const empty = box.querySelector('[data-ta-image-empty]');
        const set = (val, url) => {
            value.value = val;
            preview.src = url || '';
            preview.hidden = !url;
            if (empty) empty.hidden = !!url;
        };
        if (clear) { set('', ''); return; }
        openPicker((item) => set(box.dataset.taImageMode === 'id' ? item.id : item.value, item.url));
    });

    // ---- Article rich-text editor -------------------------------------------------------------------------------------
    const toAdmin = (html) => html.replaceAll('src="' + MEDIA_PUBLIC, 'src="' + MEDIA_ADMIN);
    const toPublic = (html) => html.replaceAll('src="' + MEDIA_ADMIN, 'src="' + MEDIA_PUBLIC).replace(/src="https?:\/\/[^"]*\/WebsiteMedia\/File\//g, 'src="' + MEDIA_PUBLIC);

    const initRte = (root) => {
        root.querySelectorAll('[data-ta-rte]:not([data-ready])').forEach((rte) => {
            rte.dataset.ready = '1';
            const area = rte.querySelector('[data-ta-rte-area]');
            const html = rte.querySelector('[data-ta-rte-html]');
            area.innerHTML = toAdmin(html.value || '<p></p>');
            document.execCommand?.('defaultParagraphSeparator', false, 'p');
        });
    };

    const sync = (rte) => {
        const area = rte.querySelector('[data-ta-rte-area]');
        const html = rte.querySelector('[data-ta-rte-html]');
        if (!html.hidden) { area.innerHTML = toAdmin(html.value); return; }
        html.value = toPublic(area.innerHTML).replace(/<p><br><\/p>$/i, '');
    };

    // Capture phase: runs before the shell's submit handler builds its FormData.
    document.addEventListener('submit', (event) => {
        event.target.querySelectorAll?.('[data-ta-rte]').forEach((rte) => {
            const html = rte.querySelector('[data-ta-rte-html]');
            if (html.hidden) sync(rte); else html.value = toPublic(html.value);
        });
    }, true);

    document.addEventListener('click', (event) => {
        const button = event.target.closest('[data-ta-rte] [data-cmd]');
        if (!button) return;
        event.preventDefault();
        const rte = button.closest('[data-ta-rte]');
        const area = rte.querySelector('[data-ta-rte-area]');
        const html = rte.querySelector('[data-ta-rte-html]');
        const cmd = button.dataset.cmd;
        if (cmd === 'html') {
            if (html.hidden) { sync(rte); html.hidden = false; area.hidden = true; button.classList.add('active'); }
            else { area.innerHTML = toAdmin(html.value); html.hidden = true; area.hidden = false; button.classList.remove('active'); }
            return;
        }
        if (!html.hidden) return;
        area.focus();
        if (cmd === 'link') {
            const url = window.prompt('Địa chỉ liên kết (https://... hoặc /lien-he):', 'https://');
            if (url && /^(https?:\/\/|\/|#|mailto:|tel:)/i.test(url)) document.execCommand('createLink', false, url);
        } else if (cmd === 'image') {
            const selection = window.getSelection();
            const range = selection.rangeCount ? selection.getRangeAt(0).cloneRange() : null;
            openPicker((item) => {
                area.focus();
                if (range) { selection.removeAllRanges(); selection.addRange(range); }
                const alt = (item.alt || '').replace(/"/g, '&quot;');
                document.execCommand('insertHTML', false, `<figure><img src="${MEDIA_ADMIN}${item.id}" alt="${alt}"><figcaption>${alt}</figcaption></figure><p></p>`);
            });
        } else if (cmd === 'video' || cmd === 'file') {
            const selection = window.getSelection();
            const range = selection.rangeCount ? selection.getRangeAt(0).cloneRange() : null;
            openPicker((item) => {
                area.focus();
                if (range) { selection.removeAllRanges(); selection.addRange(range); }
                const label = esc(item.alt || item.name);
                if (cmd === 'video') {
                    document.execCommand('insertHTML', false, `<figure class="ar-video"><a href="${esc(item.publicUrl)}">▶ Video: ${label}</a><figcaption>${label}</figcaption></figure><p></p>`);
                } else {
                    document.execCommand('insertHTML', false, `<p><a class="ar-file" href="${esc(item.publicUrl)}" target="_blank">Tải về: ${label}${item.size ? ' (' + esc(item.size) + ')' : ''}</a></p><p></p>`);
                }
            }, cmd);
        } else if (cmd === 'callout') {
            document.execCommand('insertHTML', false, '<div class="ar-callout"><p><b>Lưu ý:</b> nội dung cần chú ý...</p></div><p></p>');
        } else if (cmd === 'table') {
            document.execCommand('insertHTML', false, '<table><thead><tr><th>Cột 1</th><th>Cột 2</th><th>Cột 3</th></tr></thead><tbody><tr><td></td><td></td><td></td></tr><tr><td></td><td></td><td></td></tr></tbody></table><p></p>');
        } else {
            document.execCommand(cmd, false, button.dataset.arg ? `<${button.dataset.arg}>` : null);
        }
    });

    // Pasted text from Word/websites: keep structure, drop styles (the server sanitizes again on save).
    document.addEventListener('paste', (event) => {
        const area = event.target.closest?.('[data-ta-rte-area]');
        if (!area) return;
        const htmlData = event.clipboardData?.getData('text/html');
        if (!htmlData) return;
        event.preventDefault();
        const doc = new DOMParser().parseFromString(htmlData, 'text/html');
        doc.querySelectorAll('script,style,meta,link,o\\:p').forEach((n) => n.remove());
        doc.body.querySelectorAll('*').forEach((n) => { [...n.attributes].forEach((a) => { if (!['href', 'src', 'alt', 'colspan', 'rowspan'].includes(a.name)) n.removeAttribute(a.name); }); });
        document.execCommand('insertHTML', false, doc.body.innerHTML);
    });

    // ---- Visual section editor (rich-html) ----------------------------------------------------------------------------
    // The section HTML is shown in an iframe with the website stylesheets; the <main> element is contenteditable. Clicking
    // an image opens the library; clicking inside a repeated block (a sibling with the same tag and class exists: card,
    // step, FAQ item, table row...) selects it for duplicate / delete / move. On submit the HTML goes back to the textarea
    // (the server sanitizes it again).
    const EDITOR_CSS = `
        html { scroll-behavior: auto; } body { margin: 0; background: #fff; }
        main[contenteditable] { outline: none; }
        [hidden] { display: block !important; outline: 2px dashed #d7a407; outline-offset: 4px; }
        details:not([open]) > :not(summary) { display: block; }
        .reveal { opacity: 1 !important; transform: none !important; }
        img { cursor: pointer; } img:hover { outline: 3px solid #d7a407; outline-offset: 2px; }
        [data-v-sel] { outline: 2px solid #0b5a91 !important; outline-offset: 3px; }
        a { cursor: text; }`;

    const repeatedBlock = (node, main) => {
        for (let el = node?.nodeType === 1 ? node : node?.parentElement; el && el !== main; el = el.parentElement) {
            const parent = el.parentElement;
            if (!parent || parent === main) return null;
            const same = [...parent.children].filter((c) => c !== el && c.tagName === el.tagName && c.className === el.className);
            if (same.length) return el;
        }
        return null;
    };
    const blockName = (el) => {
        const heading = el.querySelector('h1,h2,h3,b,strong,summary,th,td');
        const text = (heading || el).textContent.trim().replace(/\s+/g, ' ');
        return `${el.tagName.toLowerCase()}${el.classList.length ? '.' + el.classList[0] : ''} – ${text.slice(0, 40) || '(trống)'}`;
    };

    const cleanHtml = (main) => {
        const copy = main.cloneNode(true);
        copy.querySelectorAll('[data-v-sel]').forEach((el) => el.removeAttribute('data-v-sel'));
        return toPublic(copy.innerHTML);
    };

    const initVisual = (root) => {
        root.querySelectorAll('[data-ta-visual]:not([data-ready])').forEach((box) => {
            box.dataset.ready = '1';
            const frame = box.querySelector('[data-v-frame]');
            const html = box.querySelector('[data-v-html]');
            const label = box.querySelector('[data-v-label]');
            const css = (box.dataset.css || '').split('|').filter(Boolean).map((href) => `<link rel="stylesheet" href="${href}">`).join('');
            let selected = null;
            const select = (el) => {
                selected?.removeAttribute('data-v-sel');
                selected = el;
                el?.setAttribute('data-v-sel', '');
                label.textContent = el ? blockName(el) : 'chưa chọn';
                box.querySelectorAll('[data-v=dup],[data-v=del],[data-v=up],[data-v=down]').forEach((b) => { b.disabled = !el; });
            };
            const fit = () => {
                const doc = frame.contentDocument;
                if (doc?.body) frame.style.height = Math.max(420, doc.documentElement.scrollHeight) + 'px';
            };
            frame.addEventListener('load', () => {
                const doc = frame.contentDocument;
                const main = doc.querySelector('main');
                main.innerHTML = toAdmin(html.value);
                main.contentEditable = 'true';
                doc.addEventListener('click', (e) => {
                    const img = e.target.closest('img');
                    if (img) {
                        e.preventDefault();
                        openPicker((item) => { img.src = MEDIA_ADMIN + item.id; if (item.alt) img.alt = item.alt; select(repeatedBlock(img, main)); });
                        return;
                    }
                    if (e.target.closest('a,button,summary,label,input')) e.preventDefault();
                    select(repeatedBlock(e.target, main));
                });
                doc.addEventListener('submit', (e) => e.preventDefault());
                new ResizeObserver(fit).observe(doc.documentElement);
                [300, 1200, 3000].forEach((t) => setTimeout(fit, t));
                frame.taMain = main;
            });
            frame.srcdoc = `<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">${css}<style>${EDITOR_CSS}</style></head><body><main id="top" class="${box.dataset.main || ''}"></main></body></html>`;

            box.addEventListener('click', (e) => {
                const button = e.target.closest('[data-v]');
                if (!button) return;
                const main = frame.taMain;
                const action = button.dataset.v;
                if (action === 'html') {
                    if (html.hidden) { html.value = cleanHtml(main); html.hidden = false; frame.hidden = true; button.classList.add('active'); }
                    else { main.innerHTML = toAdmin(html.value); html.hidden = true; frame.hidden = false; button.classList.remove('active'); select(null); setTimeout(fit, 100); }
                    return;
                }
                if (action === 'mobile') { box.classList.toggle('is-mobile'); setTimeout(fit, 300); return; }
                if (action === 'link') {
                    const doc = frame.contentDocument;
                    const node = doc.getSelection()?.anchorNode;
                    const a = (node?.nodeType === 1 ? node : node?.parentElement)?.closest('a') || selected?.closest('a') || selected?.querySelector('a');
                    if (!a) { window.alert('Đặt con trỏ vào một liên kết (nút, chữ có link) rồi bấm lại.'); return; }
                    const url = window.prompt('Địa chỉ liên kết (/lien-he, #muc, https://...):', a.getAttribute('href') || '');
                    if (url === null) return;
                    if (!/^(https?:\/\/|\/(?!\/)|#|\?|mailto:|tel:)/i.test(url.trim())) { window.alert('Liên kết không hợp lệ.'); return; }
                    a.setAttribute('href', url.trim());
                    return;
                }
                if (!selected) return;
                if (action === 'dup') {
                    const clone = selected.cloneNode(true);
                    clone.removeAttribute('data-v-sel');
                    clone.removeAttribute('id');
                    clone.querySelectorAll('[id]').forEach((el) => el.removeAttribute('id'));
                    selected.after(clone);
                    select(clone);
                } else if (action === 'del') {
                    if (!window.confirm('Xóa khối "' + label.textContent + '"?')) return;
                    const next = selected.nextElementSibling || selected.previousElementSibling;
                    selected.remove();
                    select(next && repeatedBlock(next, main) === next ? next : null);
                } else if (action === 'up' && selected.previousElementSibling) {
                    selected.previousElementSibling.before(selected);
                } else if (action === 'down' && selected.nextElementSibling) {
                    selected.nextElementSibling.after(selected);
                }
                fit();
            });
        });
    };

    document.addEventListener('submit', (event) => {
        event.target.querySelectorAll?.('[data-ta-visual]').forEach((box) => {
            const html = box.querySelector('[data-v-html]');
            const main = box.querySelector('[data-v-frame]').taMain;
            if (html.hidden && main) html.value = cleanHtml(main);
            else html.value = toPublic(html.value);
        });
    }, true);

    // ---- Character counters ----------------------------------------------------------------------------------------
    const updateCount = (field) => {
        const limit = Number(field.dataset.taCount);
        let hint = field.parentElement.querySelector('.ta-web-count');
        if (!hint) { hint = document.createElement('small'); hint.className = 'ta-web-count'; field.after(hint); }
        const n = field.value.length;
        hint.textContent = `${n}/${limit} ký tự`;
        hint.classList.toggle('is-over', n > limit);
    };
    document.addEventListener('input', (event) => { if (event.target.matches?.('[data-ta-count]')) updateCount(event.target); });

    // ---- Article type: the source fields appear only for summaries / republished articles ------------------------------
    document.addEventListener('change', (event) => {
        const select = event.target.closest?.('[data-ta-source-kind]');
        if (!select) return;
        const card = select.closest('[data-ta-source]');
        const fields = card?.querySelector('[data-ta-source-fields]');
        if (fields) fields.hidden = select.value === '0';
        const hint = card?.querySelector('[data-ta-source-hint]');
        if (hint) hint.textContent = select.selectedOptions[0]?.dataset.hint ?? '';
    });

    const init = () => {
        initRte(document);
        initVisual(document);
        document.querySelectorAll('[data-ta-count]').forEach(updateCount);
        document.querySelectorAll('[data-ta-web-list]').forEach(renumber);
    };
    document.addEventListener('DOMContentLoaded', init);
    document.addEventListener('ta:load', init);
})();
