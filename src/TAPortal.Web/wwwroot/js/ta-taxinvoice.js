// Hóa đơn cổng thuế (customer workspace): loads the tax portal CAPTCHA image for the staff member to read and type
// ("Đổi mã" fetches another), and shows a busy label on the submit button while a download runs (it can take minutes).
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
        fetch(box.getAttribute('data-url'), { headers: { 'Accept': 'application/json' }, credentials: 'same-origin', cache: 'no-store' })
            .then(function (r) { return r.json().then(function (body) { return { ok: r.ok, body: body }; }); })
            .then(function (res) {
                if (!res.ok || !res.body.key || !res.body.image || res.body.image.indexOf('data:image/svg+xml;base64,') !== 0) {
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

    document.querySelectorAll('[data-ta-captcha]').forEach(function (box) {
        loadCaptcha(box);
        var refresh = box.querySelector('[data-ta-captcha-refresh]');
        if (refresh) { refresh.addEventListener('click', function () { loadCaptcha(box); }); }
    });

    document.querySelectorAll('[data-ta-taxinvoice-sync] form').forEach(function (form) {
        form.addEventListener('submit', function (event) {
            if (form.dataset.taSubmitted === '1') { event.preventDefault(); return; }
            var key = form.querySelector('[data-ta-captcha-key]');
            if (key && !key.value) {
                event.preventDefault();
                window.alert('Chưa có mã captcha. Bấm "Đổi mã" để lấy mã rồi nhập lại.');
                return;
            }
            form.dataset.taSubmitted = '1';
            var button = form.querySelector('button[type="submit"][data-ta-busy]');
            if (button) {
                var label = button.querySelector('span');
                if (label) { label.textContent = button.getAttribute('data-ta-busy'); }
                button.classList.add('disabled');
                button.setAttribute('aria-disabled', 'true');
            }
        });
    });
})();
