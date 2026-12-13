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
                if (window.matchMedia('(max-width: 900px)').matches) { var out = document.querySelector('.tc-output'); if (out) out.scrollIntoView({ behavior: 'smooth', block: 'start' }); }
            } else {
                say(r.onTopic ? 'warn' : 'off', r.reply);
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
