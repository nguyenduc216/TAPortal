// WEBSITE-TA: "Trợ lý AI" of the tax comparison tool. The visitor types or speaks (browser speech recognition, vi-VN) a
// description of the business; POST /cong-cu/so-sanh-thue/tro-ly sends it to Claude on the server, which returns the form
// values; TATaxTool.fill (so-sanh-thue.js) puts them in the form and calculates. Turns per day are limited on the server;
// this script sends a browser-storage id and a browser fingerprint so the limit holds across IPs and private windows.
(function () {
    'use strict';
    var box = document.getElementById('tc-ai');
    if (!box || !window.fetch || !window.TATaxTool) return;
    var text = document.getElementById('tc-ai-text');
    var mic = document.getElementById('tc-ai-mic');
    var go = document.getElementById('tc-ai-go');
    var turns = document.getElementById('tc-ai-turns');
    var answer = document.getElementById('tc-ai-answer');
    var endpoint = box.dataset.endpoint;
    var usedVoice = false, busy = false, fp = null;

    function hex(bytes) { return Array.prototype.map.call(new Uint8Array(bytes), function (b) { return ('0' + b.toString(16)).slice(-2); }).join(''); }
    function localId() {
        try {
            var id = localStorage.getItem('ta-tool-lid');
            if (!/^[0-9a-f]{32}$/.test(id || '')) {
                var a = new Uint8Array(16); crypto.getRandomValues(a); id = hex(a);
                localStorage.setItem('ta-tool-lid', id);
            }
            return id;
        } catch (e) { return null; }
    }
    // Browser traits that stay the same in a private window or behind another IP/proxy.
    function fingerprint() {
        if (fp) return Promise.resolve(fp);
        var parts = [navigator.userAgent, navigator.language, (navigator.languages || []).join(','), navigator.platform, screen.width + 'x' + screen.height + 'x' + screen.colorDepth,
            window.devicePixelRatio, new Date().getTimezoneOffset(), (Intl.DateTimeFormat().resolvedOptions() || {}).timeZone, navigator.hardwareConcurrency, navigator.deviceMemory, navigator.maxTouchPoints];
        try {
            var c = document.createElement('canvas'); c.width = 240; c.height = 40;
            var g = c.getContext('2d');
            g.textBaseline = 'top'; g.font = '16px Arial'; g.fillStyle = '#d7a407'; g.fillRect(10, 5, 90, 20);
            g.fillStyle = '#052b50'; g.fillText('T.A thuế ✓ 2026', 4, 12);
            parts.push(c.toDataURL());
        } catch (e) { }
        if (!window.crypto || !crypto.subtle) return Promise.resolve(null);
        return crypto.subtle.digest('SHA-256', new TextEncoder().encode(parts.join('|'))).then(function (d) { fp = hex(d); return fp; }, function () { return null; });
    }
    function post(url, body) {
        return fingerprint().then(function (f) {
            body.localId = localId(); body.fp = f;
            return fetch(url, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': window.TATaxTool.token() }, body: JSON.stringify(body) });
        }).then(function (res) { return res.json().catch(function () { return { ok: false }; }); });
    }
    function showTurns(n) {
        if (n <= 0) {
            turns.textContent = 'Máy này đã dùng hết lượt trợ lý AI hôm nay. Bạn vẫn tự nhập và tính không giới hạn ở các ô bên dưới.';
            go.disabled = true; text.disabled = true; if (mic) mic.disabled = true;
        } else {
            turns.textContent = 'Hôm nay máy này còn ' + n + ' lượt.';
        }
    }
    function say(kind, title, lines) {
        answer.hidden = false;
        answer.className = 'tc-ai-answer is-' + kind;
        answer.textContent = '';
        var b = document.createElement('b'); b.textContent = title; answer.appendChild(b);
        if (lines && lines.length) {
            var ul = document.createElement('ul');
            lines.forEach(function (l) { var li = document.createElement('li'); li.textContent = l; ul.appendChild(li); });
            answer.appendChild(ul);
        }
    }

    // Follow-up questions: figures the description did not give that change the result. Each becomes a small control in the
    // answer, prefilled with what the assistant assumed (or what is in the tool now); "Cập nhật kết quả" puts the answers into the
    // tool and recalculates, without asking the assistant again (no turn used).
    function el(tag, cls, textValue) { var e = document.createElement(tag); if (cls) e.className = cls; if (textValue != null) e.textContent = textValue; return e; }
    function fmtMoney(v) { return v > 0 ? Math.round(v).toLocaleString('vi-VN') : ''; }
    function moneyInput(value, label) {
        var wrap = el('span', 'tc-money'), input = el('input');
        input.inputMode = 'numeric'; input.placeholder = '0'; input.value = fmtMoney(value); input.setAttribute('aria-label', label);
        wrap.appendChild(input); wrap.appendChild(el('span', null, 'đ'));
        return { node: wrap, get: function () { var d = input.value.replace(/\D/g, '').slice(0, 15); return d ? Number(d) : 0; } };
    }
    function pctInput(value, max, step, label) {
        var wrap = el('span', 'tc-ai-pct'), input = el('input');
        input.type = 'number'; input.min = 0; input.max = max; input.step = step; input.value = value; input.setAttribute('aria-label', label);
        wrap.appendChild(input); wrap.appendChild(el('span', null, '%'));
        return { node: wrap, get: function () { var n = Math.round(Number(input.value) / step) * step; return isFinite(n) ? Math.min(max, Math.max(0, n)) : 0; } };
    }
    function select(options, value, label) {
        var s = el('select');
        s.setAttribute('aria-label', label);
        options.forEach(function (o) { var op = el('option', null, o[1]); op.value = String(o[0]); s.appendChild(op); });
        s.value = String(value);
        return { node: s, get: function () { return s.value; } };
    }
    var VAT_OUT = [[10, '10%'], [8, '8%'], [5, '5%'], [0, '0% (xuất khẩu)'], [-1, 'Không chịu thuế']];
    function shortLabel(label) { var cut = label.search(/[,(:]/); return cut > 0 ? label.slice(0, cut).trim() : label; }

    function ask(questions, filled) {
        if (!questions || !questions.length) return;
        var cur = window.TATaxTool.current();
        var industries = window.TATaxTool.industries();
        var lines = filled && cur.lines.length ? cur.lines.map(function (l) { return { code: l.code, revenue: l.revenue, vat: l.vat }; })
            : [{ code: industries[0].code, revenue: 0, vat: 10 }];
        var box = el('div', 'tc-ai-ask');
        box.appendChild(el('b', null, 'Trợ lý cần bạn bổ sung để tính chính xác hơn:'));
        var readers = [];
        questions.forEach(function (q, i) {
            var item = el('div', 'tc-ai-q');
            item.appendChild(el('p', null, (i + 1) + '. ' + q.question));
            var row = el('div', 'tc-ai-q-row');
            switch (q.field) {
                case 'revenue':
                    var revs = lines.map(function (l) {
                        var line = el('div', 'tc-ai-q-line');
                        var ind = select(industries.map(function (x) { return [x.code, shortLabel(x.label)]; }), l.code, 'Ngành nghề');
                        var m = moneyInput(l.revenue, 'Doanh thu năm');
                        line.appendChild(ind.node); line.appendChild(m.node); row.appendChild(line);
                        return { l: l, ind: ind, m: m };
                    });
                    readers.push(function (f) { revs.forEach(function (r) { r.l.code = r.ind.get(); r.l.revenue = r.m.get(); }); });
                    break;
                case 'cost':
                    var margin = pctInput(cur.costMode === 'margin' ? cur.margin : 10, 60, 1, 'Lãi trên doanh thu');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Lãi trên doanh thu')); row.appendChild(margin.node);
                    readers.push(function (f) { f.costMode = 'margin'; f.margin = margin.get(); });
                    break;
                case 'invoiced':
                    var inv = pctInput(cur.invoiced, 100, 5, 'Phần chi phí có hóa đơn');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Chi phí có hóa đơn, chứng từ')); row.appendChild(inv.node);
                    readers.push(function (f) { f.invoiced = inv.get(); });
                    break;
                case 'vatInvoiced':
                    var vinv = pctInput(cur.vatInvoiced, 100, 5, 'Phần chi phí có hóa đơn GTGT');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Chi phí mua vào có hóa đơn GTGT')); row.appendChild(vinv.node);
                    readers.push(function (f) { f.vatInvoiced = vinv.get(); });
                    break;
                case 'outputVat':
                    var outs = lines.map(function (l) {
                        var line = el('div', 'tc-ai-q-line');
                        var name = industries.filter(function (x) { return x.code === l.code; })[0];
                        line.appendChild(el('span', 'tc-ai-q-hint', name ? shortLabel(name.label) : 'Thuế suất bán ra'));
                        var sv = select(VAT_OUT, [10, 8, 5, 0, -1].indexOf(Number(l.vat)) >= 0 ? l.vat : 10, 'Thuế suất GTGT bán ra');
                        line.appendChild(sv.node); row.appendChild(line);
                        return { l: l, sv: sv };
                    });
                    readers.push(function () { outs.forEach(function (o) { o.l.vat = Number(o.sv.get()); }); });
                    break;
                case 'priceIncludesVat':
                    var pr = select([['incl', 'Đã gồm thuế GTGT'], ['excl', 'Chưa gồm, cộng thêm thuế vào giá']], cur.priceIncludesVat ? 'incl' : 'excl', 'Giá bán và thuế GTGT');
                    row.appendChild(pr.node);
                    readers.push(function (f) { f.priceIncludesVat = pr.get() === 'incl'; });
                    break;
                case 'inputVat':
                    var iv = select([[10, '10%'], [8, '8%'], [5, '5%']], cur.inputVat, 'Thuế suất GTGT hàng mua vào');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Thuế suất hàng mua vào')); row.appendChild(iv.node);
                    readers.push(function (f) { f.inputVat = Number(iv.get()); });
                    break;
                case 'priorRevenue':
                    var pr2 = moneyInput(cur.priorRevenue, 'Doanh thu năm trước');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Doanh thu năm trước')); row.appendChild(pr2.node);
                    readers.push(function (f) { f.priorRevenue = pr2.get(); });
                    break;
                case 'withdraw':
                    var wd = pctInput(cur.withdraw, 100, 10, 'Phần lợi nhuận rút về');
                    row.appendChild(el('span', 'tc-ai-q-hint', 'Lợi nhuận sau thuế rút về')); row.appendChild(wd.node);
                    readers.push(function (f) { f.withdraw = wd.get(); });
                    break;
                case 'newSme':
                    var ns = select([['no', 'Không'], ['yes', 'Có, mới thành lập và đủ điều kiện']], cur.newSme ? 'yes' : 'no', 'Doanh nghiệp mới thành lập');
                    row.appendChild(ns.node);
                    readers.push(function (f) { f.newSme = ns.get() === 'yes'; });
                    break;
                default: return;
            }
            item.appendChild(row);
            box.appendChild(item);
        });
        var actions = el('div', 'tc-ai-q-actions');
        var apply = el('button', 'tc-ai-go', 'Cập nhật kết quả');
        apply.type = 'button';
        var note = el('span', 'tc-ai-turns', 'Không tốn thêm lượt trợ lý.');
        actions.appendChild(apply); actions.appendChild(note);
        box.appendChild(actions);
        box.addEventListener('keydown', function (e) { if (e.key === 'Enter' && e.target.tagName !== 'BUTTON') { e.preventDefault(); apply.click(); } });
        apply.addEventListener('click', function () {
            var f = window.TATaxTool.current();
            f.lines = lines;
            readers.forEach(function (read) { read(f); });
            f.lines = lines.filter(function (l) { return l.revenue > 0; });
            if (!f.lines.length) { note.textContent = 'Bạn nhập doanh thu năm để công cụ tính nhé.'; return; }
            window.TATaxTool.fill(f);
            note.textContent = 'Đã cập nhật kết quả theo câu trả lời của bạn.';
            if (window.matchMedia('(max-width: 900px)').matches) { var out = document.querySelector('.tc-output'); if (out) out.scrollIntoView({ behavior: 'smooth', block: 'start' }); }
        });
        answer.hidden = false;
        answer.appendChild(box);
    }

    // Turns left; the box stays hidden when the assistant is off (no key, disabled in TA Portal, no database).
    post(endpoint + '/luot', {}).then(function (r) {
        if (!r || !r.ok || !r.enabled) return;
        if (r.maxChars) text.maxLength = r.maxChars;
        box.hidden = false;
        showTurns(r.remaining);
    }, function () { });

    // Voice: Chrome, Edge, Safari (webkitSpeechRecognition). Firefox has none, so the button stays hidden there.
    var Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (Recognition && mic) {
        var rec = null, base = '';
        mic.hidden = false;
        mic.addEventListener('click', function () {
            if (rec) { rec.stop(); return; }
            rec = new Recognition();
            rec.lang = 'vi-VN'; rec.continuous = true; rec.interimResults = true;
            base = text.value ? text.value.replace(/\s+$/, '') + ' ' : '';
            rec.onresult = function (e) {
                var finalText = '', interim = '';
                for (var i = 0; i < e.results.length; i++) {
                    if (e.results[i].isFinal) finalText += e.results[i][0].transcript; else interim += e.results[i][0].transcript;
                }
                text.value = (base + finalText + interim).slice(0, text.maxLength);
                usedVoice = true;
            };
            rec.onerror = function (e) {
                if (e.error === 'not-allowed' || e.error === 'service-not-allowed') say('warn', 'Trình duyệt chưa cho phép dùng micro. Bạn bấm vào biểu tượng ổ khóa cạnh địa chỉ trang để cho phép, hoặc gõ chữ vào ô.');
            };
            rec.onend = function () { rec = null; mic.classList.remove('is-on'); mic.setAttribute('aria-pressed', 'false'); mic.querySelector('span').textContent = 'Nói'; };
            try {
                rec.start();
                mic.classList.add('is-on'); mic.setAttribute('aria-pressed', 'true'); mic.querySelector('span').textContent = 'Dừng';
            } catch (e) { rec = null; }
        });
    }

    go.addEventListener('click', function () {
        if (busy) return;
        var value = text.value.trim();
        if (value.length < 10) { say('warn', 'Bạn mô tả thêm một chút: làm ngành gì, doanh thu khoảng bao nhiêu một năm hoặc một tháng.'); text.focus(); return; }
        busy = true;
        go.disabled = true;
        go.classList.add('is-busy');
        go.textContent = 'Trợ lý đang đọc mô tả…';
        post(endpoint, { text: value, channel: usedVoice ? 'voice' : 'text' }).then(function (r) {
            if (!r || !r.ok) {
                say('warn', (r && r.error) || 'Trợ lý AI chưa trả lời được, bạn thử lại sau hoặc tự nhập vào các ô bên dưới.');
                if (r && r.remaining === 0) showTurns(0);
                return;
            }
            if (r.form) {
                window.TATaxTool.fill(r.form);
                say('ok', r.reply, (r.assumptions || []).map(function (a) { return 'Giả định: ' + a; }).concat(['Bạn kiểm tra lại các ô bên dưới, sửa nếu chưa đúng: kết quả tự cập nhật.']));
                ask(r.questions, true);
                if (!(r.questions && r.questions.length) && window.matchMedia('(max-width: 900px)').matches) { var out = document.querySelector('.tc-output'); if (out) out.scrollIntoView({ behavior: 'smooth', block: 'start' }); }
            } else {
                say(r.onTopic ? 'warn' : 'off', r.reply);
                if (r.onTopic) ask(r.questions, false);
            }
            showTurns(r.remaining);
        }, function () {
            say('warn', 'Không kết nối được trợ lý AI. Bạn kiểm tra mạng rồi thử lại.');
        }).then(function () {
            busy = false;
            go.classList.remove('is-busy');
            go.textContent = 'Phân tích và điền giúp tôi';
            if (!text.disabled) go.disabled = false;
        });
    });
})();
