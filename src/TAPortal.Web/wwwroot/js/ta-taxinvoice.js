// Hóa đơn cổng thuế (customer workspace):
// - loads the tax portal CAPTCHA image for the staff member to read and type ("Đổi mã" fetches another);
// - shows a busy label on the clicked submit button while a download runs (it can take minutes);
// - cash-register invoices: each page needs its own CAPTCHA, so the step form posts by fetch, shows the progress and
//   loads the next CAPTCHA at once; when the download ends the tab reloads with the result.
// The admin shell swaps page content in place (ta-shell.js) and then fires "ta:load", so everything is set up again on
// every ta:load as well as on the first load; data-ta-bound keeps an element from being set up twice.
(function () {
    'use strict';

    function loadCaptcha(box) {
        var img = box.querySelector('[data-ta-captcha-img]');
        var key = box.querySelector('[data-ta-captcha-key]');
        var status = box.querySelector('[data-ta-captcha-status]');
        var input = box.querySelector('input[name="captchaValue"]');
        img.hidden = true;
        key.value = '';
        status.hidden = false;
        status.textContent = 'Đang lấy mã captcha…';
        return fetch(box.getAttribute('data-url'), { headers: { 'Accept': 'application/json' }, credentials: 'same-origin', cache: 'no-store' })
            .then(function (r) { return r.json().then(function (body) { return { ok: r.ok, body: body }; }, function () { return { ok: false, body: null }; }); })
            .then(function (res) {
                if (!res.ok || !res.body || !res.body.key || !res.body.image || res.body.image.indexOf('data:image/svg+xml;base64,') !== 0) {
                    status.textContent = (res.body && res.body.error) || 'Không lấy được mã captcha. Bấm "Đổi mã" để thử lại.';
                    return;
                }
                key.value = res.body.key;
                img.src = res.body.image;
                img.hidden = false;
                status.hidden = true;
                if (input) { input.value = ''; }
            })
            .catch(function () { status.textContent = 'Không kết nối được cổng thuế. Bấm "Đổi mã" để thử lại.'; });
    }

    function busy(button) {
        if (!button || !button.hasAttribute('data-ta-busy')) return;
        var label = button.querySelector('span');
        if (label) { label.textContent = button.getAttribute('data-ta-busy'); }
        button.classList.add('disabled');
        button.setAttribute('aria-disabled', 'true');
    }

    function missingCaptcha(form) {
        var key = form.querySelector('[data-ta-captcha-key]');
        if (key && !key.value) {
            window.alert('Chưa có mã captcha. Bấm "Đổi mã" để lấy mã rồi nhập lại.');
            return true;
        }
        return false;
    }

    function once(element) {
        if (element.dataset.taBound === '1') return false;
        element.dataset.taBound = '1';
        return true;
    }

    function setupScoForm(scoForm) {
        var box = scoForm.querySelector('[data-ta-captcha]');
        var progress = scoForm.querySelector('[data-ta-sco-progress]');
        var current = scoForm.querySelector('[data-ta-sco-current]');
        var submit = scoForm.querySelector('[data-ta-sco-submit]');
        var input = scoForm.querySelector('input[name="captchaValue"]');
        var running = false;
        scoForm.addEventListener('submit', function (event) {
            event.preventDefault();
            if (running || missingCaptcha(scoForm)) return;
            running = true;
            submit.classList.add('disabled');
            progress.textContent = 'Đang tải lượt này từ cổng thuế…';
            fetch(scoForm.action, { method: 'POST', body: new FormData(scoForm), headers: { 'Accept': 'application/json' }, credentials: 'same-origin', cache: 'no-store' })
                .then(function (r) { return r.json(); })
                .then(function (p) {
                    progress.textContent = 'Đã nhận ' + p.received + ' hóa đơn (' + p.inserted + ' mới) qua ' + p.pages + ' lượt. ' + p.message;
                    if (!p.active || p.done) {
                        if (current) { current.textContent = p.done ? 'Đã tải xong.' : 'Đã dừng.'; }
                        window.setTimeout(function () { window.location.href = scoForm.getAttribute('data-reload'); }, 1500);
                        return;
                    }
                    if (current && p.current) { current.textContent = 'Đang tải: ' + p.current; }
                    return loadCaptcha(box).then(function () { if (input) { input.focus(); } });
                })
                .catch(function () { progress.textContent = 'Không gửi được yêu cầu. Kiểm tra kết nối rồi bấm "Tải lượt này" lại.'; })
                .then(function () { running = false; submit.classList.remove('disabled'); });
        });
    }

    function init() {
        document.querySelectorAll('[data-ta-captcha]').forEach(function (box) {
            if (!once(box)) return;
            loadCaptcha(box);
            var refresh = box.querySelector('[data-ta-captcha-refresh]');
            if (refresh) { refresh.addEventListener('click', function () { loadCaptcha(box); }); }
        });
        document.querySelectorAll('[data-ta-taxinvoice-sync] form').forEach(function (form) {
            if (!once(form)) return;
            form.addEventListener('submit', function (event) {
                if (form.dataset.taSubmitted === '1') { event.preventDefault(); return; }
                if (missingCaptcha(form)) { event.preventDefault(); return; }
                form.dataset.taSubmitted = '1';
                busy(event.submitter || form.querySelector('button[type="submit"][data-ta-busy]'));
            });
        });
        document.querySelectorAll('[data-ta-sco-form]').forEach(function (form) {
            if (!once(form)) return;
            setupScoForm(form);
            var input = form.querySelector('input[name="captchaValue"]');
            if (input) { input.focus(); }
        });
    }

    document.addEventListener('ta:load', init);
    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', init); } else { init(); }
})();
