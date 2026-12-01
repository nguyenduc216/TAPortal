// Hóa đơn tự động — step-by-step product tour (operator 2026-11-28, modelled on the "Thả hóa đơn vào đây" guide of other
// e-invoice apps): the page is dimmed, one part is highlighted, and a small card explains it with "Quay lại" / "Tiếp (Enter)",
// the step number and "Đánh dấu đã đọc, không hiển thị lại".
//
// A page opts in with ViewData["Tour"] (rendered as data-cp-tour on <main>). The tour starts by itself the first time the
// page is opened, and again on a later visit until it is finished or marked as read; within one browser session a closed
// tour does not pop up again. The "?" button in the top bar replays it at any time. Steps whose element is missing or
// hidden (no permission, empty list, menu folded away on a phone) are skipped. Read-state is kept for the account on the
// server (operator 2026-12-01: once marked as read, a guide never opens by itself again, on any browser or device, even after
// its version is raised), with a copy in this browser (localStorage).
(() => {
    'use strict';

    // ---- Tour content -------------------------------------------------------------------------------------------------
    // target: CSS selector (first visible match inside the page); up: take the closest ancestor matching it; none = centred.
    const nav = (path) => `#cpNav a[href$="${path}" i]`;
    const side = 'right';
    const tours = {
        dashboard: {
            version: 2,
            steps: [
                { title: 'Chào mừng đến Hóa đơn tự động', text: 'Hướng dẫn nhanh này giúp bạn làm quen trong khoảng một phút. Bấm Tiếp hoặc phím Enter để xem từng bước.' },
                { target: '[data-cp-setup]', title: 'Cài đặt ban đầu', text: 'Làm lần lượt từng bước: thông tin doanh nghiệp, tài khoản ngân hàng, tài khoản hóa đơn điện tử và đơn hàng đầu tiên. Bấm vào một bước để mở trang thực hiện; mỗi trang có hướng dẫn riêng ở lần đầu. Bước xong tự chuyển xanh.' },
                { target: '.cp-hero', title: 'Doanh nghiệp đang làm việc', text: 'Tên, mã và mã số thuế của doanh nghiệp bạn đang thao tác. Đơn hàng, giao dịch và hóa đơn đều thuộc doanh nghiệp này.' },
                { target: '#cpWorkspace .cp-workspace', side, title: 'Đổi doanh nghiệp', text: 'Bạn quản lý nhiều doanh nghiệp? Bấm vào đây để chuyển sang doanh nghiệp khác.' },
                { target: nav('/Banks'), side, title: 'Bước 1: Tài khoản nhận tiền', text: 'Liên kết tài khoản ngân hàng của doanh nghiệp. Tiền khách trả qua mã QR chuyển thẳng vào tài khoản này.' },
                { target: nav('/Orders'), side, title: 'Bước 2: Đơn hàng & QR', text: 'Tạo đơn hàng và mã QR thanh toán. Khách quét mã để trả, hệ thống tự ghi nhận số tiền đã thu.' },
                { target: nav('/EInvoice'), side, title: 'Bước 3: Hóa đơn điện tử', text: 'Kết nối phần mềm hóa đơn của doanh nghiệp để hóa đơn tự xuất ngay khi đơn được thanh toán đủ.' },
                { target: nav('/Transactions'), side, title: 'Đối soát giao dịch', text: 'Xem mọi khoản tiền đã về, đơn nào đã đủ, đơn nào còn thiếu hoặc trả dư.' },
                { target: '[data-cp-tour-help]', title: 'Xem lại hướng dẫn', text: 'Mỗi trang chính đều có hướng dẫn riêng. Bấm nút này bất cứ lúc nào để xem lại.' },
            ],
        },
        company: {
            version: 1,
            steps: [
                { target: '#companyInfo', up: '.cp-card', title: 'Thông tin doanh nghiệp', text: 'Tên, mã số thuế và địa chỉ dùng trên đơn hàng và hóa đơn. Thông tin chưa đúng? Liên hệ bộ phận hỗ trợ Hóa đơn tự động để cập nhật.' },
                { target: '[data-cp-company-logo]', title: 'Logo doanh nghiệp', text: 'Tải logo lên (PNG, JPG hoặc WEBP, tối đa 1 MB) rồi bấm "Lưu logo". Logo hiện trên trang thanh toán mà khách mở từ mã QR.' },
                { target: '#yourRole', up: '.cp-card', title: 'Quyền của bạn', text: 'Chủ sở hữu và quản trị được cài đặt và tạo đơn; người xem chỉ xem được.' },
                { target: nav('/Account/ChangePassword'), side, title: 'Mật khẩu riêng', text: 'Đổi mật khẩu bất cứ lúc nào ở mục Bảo mật & mật khẩu. Mật khẩu tạm được yêu cầu đổi ngay lần đăng nhập đầu.' },
            ],
        },
        password: {
            version: 1,
            steps: [
                { target: '#CurrentPassword', up: '.cp-field', title: 'Mật khẩu hiện tại', text: 'Nhập mật khẩu đang dùng, hoặc mật khẩu tạm được gửi khi tạo tài khoản.' },
                { target: '#NewPassword', up: '.cp-field', title: 'Mật khẩu mới', text: 'Ít nhất 8 ký tự, có chữ và số. Các điều kiện bên dưới chuyển xanh khi đạt.' },
                { target: 'main button[type="submit"]', title: 'Cập nhật mật khẩu', text: 'Bấm để lưu. Bạn sẽ đăng nhập lại bằng mật khẩu mới.' },
            ],
        },
        banks: {
            version: 1,
            steps: [
                { target: 'main a[href$="/Banks/Add" i], main .cp-toolbar__end button[disabled]', title: 'Liên kết tài khoản', text: 'Bấm "Liên kết tài khoản", chọn ngân hàng và loại tài khoản (doanh nghiệp hoặc cá nhân) rồi nhập số tài khoản. Tiền khách trả qua mã QR chuyển thẳng vào tài khoản này.' },
                { target: '[data-cp-empty], main .cp-table-wrap', title: 'Tài khoản đã liên kết', text: 'Tài khoản đang hoạt động dùng được để nhận tiền. Nhiều tài khoản thì chọn một tài khoản làm mặc định cho đơn hàng mới.' },
                { target: 'main form[action$="/Banks/Sync" i] button', title: 'Đồng bộ trạng thái', text: 'Ngân hàng xác nhận liên kết xong thì bấm để cập nhật trạng thái mới nhất.' },
            ],
        },
        // Public payment page (operator 2026-11-30): "Hướng dẫn sử dụng" in the bank list walks the payer through the
        // transfer. Started by hand only (data-cp-tour-start); steps of the other mode (prefilled / scan) are skipped.
        'pay-transfer': {
            version: 1,
            steps: [
                { title: 'Hướng dẫn chuyển khoản', text: 'Bạn đã bấm "Chuyển khoản" và đang ở danh sách ứng dụng ngân hàng. Làm theo các bước sau để chuyển đúng số tiền và được xác nhận tự động.' },
                { target: '[data-cp-apps-fill]', title: 'Cách nhanh nhất: ngân hàng điền sẵn', text: 'Dùng một trong các ngân hàng này? Bấm vào ngân hàng của bạn: ứng dụng mở màn hình chuyển khoản với số tài khoản, số tiền và nội dung đã điền sẵn, bạn chỉ cần xác nhận.' },
                { target: '#bankApps [data-cp-save-qr]', title: 'Bước 1: Tải ảnh mã QR', text: 'Bấm "Tải ảnh mã QR" để lưu ảnh mã vào máy (hoặc chụp màn hình mã QR trên trang thanh toán).' },
                { target: '[data-cp-apps-open]', title: 'Bước 2: Mở ứng dụng ngân hàng', text: 'Bấm vào ngân hàng bạn đang dùng để mở ứng dụng. Chưa thấy ngân hàng của bạn? Kéo xuống để xem thêm, hoặc tự mở ứng dụng trên điện thoại.' },
                { image: '/img/tour/scan-from-photo.svg', imageAlt: 'Màn hình quét QR: bấm biểu tượng ảnh rồi chọn ảnh mã QR vừa tải', title: 'Bước 3: Quét mã QR từ ảnh', text: 'Trong ứng dụng, chọn "Quét QR", rồi bấm biểu tượng ảnh / Thư viện (thường ở góc màn hình quét) và chọn ảnh mã QR vừa tải.' },
                { image: '/img/tour/confirm-transfer.svg', imageAlt: 'Màn hình xác nhận: đối chiếu người nhận, số tiền, nội dung rồi bấm Xác nhận', title: 'Bước 4: Kiểm tra và xác nhận', text: 'Kiểm tra người nhận, số tiền và nội dung chuyển khoản trùng với trang thanh toán rồi xác nhận. Không sửa nội dung chuyển khoản. Khi tiền về, hệ thống tự xác nhận đơn hàng.' },
            ],
        },
        orders: {
            version: 1,
            steps: [
                { target: '[data-cp-order-cards]', title: 'Tổng hợp theo trạng thái', text: 'Số đơn và số tiền theo từng trạng thái. Bấm một thẻ để lọc danh sách bên dưới.' },
                { target: 'main .cp-search', title: 'Tìm đơn hàng', text: 'Gõ mã đơn, tên khách hàng hoặc mô tả để tìm nhanh.' },
                { target: 'main a[href$="/Orders/Create" i]', title: 'Tạo đơn hàng', text: 'Tạo đơn mới, rồi tạo mã QR thanh toán trên trang chi tiết đơn. Khách có thể trả nhiều lần đến khi đủ số tiền.' },
                { target: '#ordersTable, [data-cp-empty]', up: '.cp-table-wrap, .cp-empty', title: 'Danh sách đơn hàng', text: 'Chấm màu cho biết trạng thái thanh toán, cột Hóa đơn cho biết hóa đơn đã xuất chưa. Bấm mã đơn để xem mã QR, gửi cho khách hoặc xuất hóa đơn.' },
            ],
        },
        'order-create': {
            version: 1,
            steps: [
                { target: '#ContactId', up: '.cp-field', title: 'Khách hàng', text: 'Chọn khách đã lưu để hóa đơn ghi đúng tên và mã số thuế. Để "Khách lẻ" nếu người mua không cần hóa đơn đứng tên.' },
                { target: '#BankAccountId', up: '.cp-field', title: 'Tài khoản nhận tiền', text: 'Tài khoản ngân hàng sẽ nhận tiền của đơn này. Mã QR được tạo theo tài khoản bạn chọn.' },
                { target: '[data-cp-duration]', up: '.cp-field', title: 'Thời hạn mã QR', text: 'Thời hạn của mã QR khi bạn tạo mã cho đơn này. Mặc định lấy theo Cài đặt thanh toán, tối đa 30 ngày.' },
                { target: '#orderLines', up: '.cp-card', title: 'Hàng hóa / dịch vụ', text: 'Bấm "Chọn sản phẩm" để lấy nhanh từ danh mục, hoặc "Thêm dòng nhập tay". Ô ở đầu danh sách chọn đơn giá chưa gồm hay đã gồm VAT.' },
                { target: 'input[type="radio"][name="InvoiceMode"]', up: '.cp-seg', title: 'Hóa đơn điện tử', text: 'Chọn một trong ba: xuất hóa đơn (ký số), xuất hóa đơn nháp (duyệt và ký thủ công) hoặc không xuất. Hệ thống làm theo lựa chọn ngay khi đơn nhận đủ tiền.' },
                { target: '[data-cp-order-total]', up: '.cp-total', title: 'Lưu đơn hàng', text: 'Kiểm tra tổng thanh toán rồi bấm "Lưu đơn hàng". Mã QR tạo ở bước sau, trên trang chi tiết đơn; khi chưa có QR, đơn vẫn sửa được.' },
            ],
        },
        'payment-settings': {
            version: 1,
            steps: [
                { target: 'input[type="checkbox"][name="AutoIssueInvoiceDefault"]', up: '.cp-check', title: 'Xuất hóa đơn tự động', text: 'Bật để mọi đơn hàng mới mặc định tự xuất hóa đơn khi được thanh toán đủ. Vẫn có thể tắt riêng từng đơn.' },
                { target: '[data-cp-vat-default]', title: 'Đơn giá chưa gồm / đã gồm VAT', text: 'Chọn cách nhập đơn giá mặc định cho đơn hàng mới. Mỗi đơn vẫn đổi được khi tạo.' },
                { target: '[data-cp-duration]', up: '.cp-field', title: 'Thời hạn QR mặc định', text: 'Thời hạn mã QR áp dụng cho đơn hàng mới, tính theo ngày, giờ và phút.' },
                { target: 'main .cp-note', title: 'Kết nối hóa đơn điện tử', text: 'Hóa đơn chỉ xuất được sau khi doanh nghiệp kết nối phần mềm hóa đơn tại trang Hóa đơn điện tử.' },
            ],
        },
        einvoice: {
            version: 1,
            steps: [
                { target: '[data-cp-einvoice-account]', title: '1. Kết nối phần mềm hóa đơn', text: 'Chọn phần mềm hóa đơn doanh nghiệp đang dùng và nhập tài khoản để Hóa đơn tự động xuất hóa đơn thay bạn.' },
                { target: '[data-cp-einvoice-settings]', title: '2. Chọn mẫu và bật xuất tự động', text: 'Chọn mẫu số, ký hiệu hóa đơn và bật xuất tự động. Bấm "Xem thử hóa đơn nháp" để kiểm tra nội dung trước.' },
                { target: '[data-cp-readiness]', title: 'Sẵn sàng xuất tự động', text: 'Danh sách kiểm tra cho biết còn thiếu gì. Khi tất cả chuyển xanh, hóa đơn được xuất hoàn toàn tự động.' },
                { target: '[data-cp-einvoice-guide]', title: 'Các bước chuẩn bị', text: 'Những việc cần làm với nhà cung cấp hóa đơn và cơ quan thuế, như chữ ký số từ xa và ký hiệu hóa đơn mỗi năm.' },
            ],
        },
    };

    // ---- Read-state ---------------------------------------------------------------------------------------------------
    const store = (area) => { try { return window[area]; } catch { return null; } };
    const get = (area, key) => { try { return store(area)?.getItem(key); } catch { return null; } };
    const set = (area, key, value) => { try { store(area)?.setItem(key, value); } catch { /* storage unavailable: the tour simply shows again */ } };
    const keyOf = (id) => `cp.tour.${document.getElementById('cpMain')?.dataset.cpTourUser || ''}.${id}.v${tours[id].version}`;
    // Guides the account marked as read, kept on the server (operator 2026-12-01); fetched once per full page load.
    const main = () => document.getElementById('cpMain');
    const readIds = new Set();
    let serverReads = null;
    const loadReads = () => serverReads ??= (async () => {
        const url = main()?.dataset.cpTourReads;
        if (!url) return [];
        try {
            const response = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
            const ids = response.ok ? await response.json() : [];
            ids.forEach((id) => readIds.add(id));
            return ids;
        } catch { return []; }
    })();
    const isRead = (id) => readIds.has(id) || get('localStorage', keyOf(id)) === '1';
    const markRead = (id) => {
        readIds.add(id);
        set('localStorage', keyOf(id), '1');
        const url = main()?.dataset.cpTourRead;
        const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if (!url || !token) return;
        const body = new FormData();
        body.set('id', id);
        body.set('__RequestVerificationToken', token);
        fetch(url, { method: 'POST', body, credentials: 'same-origin' }).catch(() => { /* kept in this browser */ });
    };
    const closedThisSession = (id) => get('sessionStorage', keyOf(id)) === '1';
    const markClosedThisSession = (id) => set('sessionStorage', keyOf(id), '1');

    // ---- Elements -----------------------------------------------------------------------------------------------------
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const sheet = window.matchMedia('(max-width: 640px)');
    const visible = (el) => !!el && el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden'
        && !el.closest('[hidden], details:not([open]) > :not(summary)');
    const resolve = (step) => {
        if (!step.target) return null;
        const match = Array.from(document.querySelectorAll(step.target)).find(visible);
        const el = match && step.up ? match.closest(step.up) || match : match;
        if (!el) return undefined; // missing: the step is skipped
        // A link inside the folded sidebar (phone drawer closed) is not on screen.
        const r = el.getBoundingClientRect();
        if (r.right <= 0 || r.left >= window.innerWidth) return undefined;
        return el;
    };

    let state = null; // { id, steps: [{step, el}], index, root, spot, pop, check, lastFocus }

    const build = () => {
        const root = document.createElement('div');
        root.className = 'cp-tour';
        root.innerHTML = `<div class="cp-tour__spot" aria-hidden="true"></div>
<div class="cp-tour__pop" role="dialog" aria-modal="true" aria-labelledby="cpTourTitle" aria-describedby="cpTourText" tabindex="-1">
  <button type="button" class="cp-tour__close" data-cp-tour-close aria-label="Đóng hướng dẫn">×</button>
  <h2 class="cp-tour__title" id="cpTourTitle"></h2>
  <img class="cp-tour__figure" alt="" hidden />
  <p class="cp-tour__text" id="cpTourText"></p>
  <div class="cp-tour__foot">
    <span class="cp-tour__count" aria-live="polite"></span>
    <button type="button" class="cp-btn cp-btn--ghost cp-btn--sm" data-cp-tour-back>Quay lại</button>
    <button type="button" class="cp-btn cp-btn--primary cp-btn--sm" data-cp-tour-next></button>
  </div>
  <label class="cp-check cp-tour__read"><input type="checkbox" data-cp-tour-read /><span>Đánh dấu đã đọc, không hiển thị lại</span></label>
</div>`;
        // A guide over an open <dialog> (the bank list of the payment page) lives inside it: a modal dialog sits in the top
        // layer, above anything appended to <body>.
        (document.querySelector('dialog[open]') || document.body).appendChild(root);
        return root;
    };

    const place = () => {
        if (!state) return;
        const { root, spot, pop } = state;
        const { step, el } = state.steps[state.index];
        root.classList.toggle('is-sheet', sheet.matches);
        if (!el) {
            root.classList.add('is-centered');
            spot.style.cssText = '';
            pop.style.left = pop.style.top = '';
            return;
        }
        root.classList.remove('is-centered');
        const pad = 6;
        const r = el.getBoundingClientRect();
        const vw = window.innerWidth, vh = window.innerHeight;
        const top = Math.max(r.top - pad, 4), left = Math.max(r.left - pad, 4);
        const width = Math.min(r.right + pad, vw - 4) - left, height = Math.min(r.bottom + pad, vh - 4) - top;
        spot.style.cssText = `top:${top}px;left:${left}px;width:${Math.max(width, 0)}px;height:${Math.max(height, 0)}px`;
        if (sheet.matches) { pop.style.left = pop.style.top = ''; return; }
        const pw = pop.offsetWidth, ph = pop.offsetHeight, gap = 14, edge = 12;
        let x, y;
        const roomRight = vw - (left + width) >= pw + gap + edge;
        if (step.side === 'right' && roomRight) { x = left + width + gap; y = top; }                   // beside a menu item
        else if (vh - (top + height) >= ph + gap + edge) { y = top + height + gap; x = left; }                 // below
        else if (top >= ph + gap + edge) { y = top - ph - gap; x = left; }                                // above
        else if (roomRight) { x = left + width + gap; y = top; }              // right
        else if (left >= pw + gap + edge) { x = left - pw - gap; y = top; }                               // left
        else { x = (vw - pw) / 2; y = vh - ph - edge; }                                                   // over it, at the bottom
        pop.style.left = `${Math.round(Math.min(Math.max(x, edge), vw - pw - edge))}px`;
        pop.style.top = `${Math.round(Math.min(Math.max(y, edge), vh - ph - edge))}px`;
    };

    let frame = 0;
    const schedule = () => { if (!frame) frame = window.requestAnimationFrame(() => { frame = 0; place(); }); };

    const show = (index) => {
        if (!state) return;
        state.index = index;
        const { step, el } = state.steps[index];
        const { pop } = state;
        const last = index === state.steps.length - 1;
        pop.querySelector('.cp-tour__title').textContent = step.title;
        pop.querySelector('.cp-tour__text').textContent = step.text;
        // A step that happens outside the page (inside the bank app) shows a drawing instead of a highlight.
        const figure = pop.querySelector('.cp-tour__figure');
        figure.hidden = !step.image;
        if (step.image) { figure.src = step.image; figure.alt = step.imageAlt || ''; } else figure.removeAttribute('src');
        pop.querySelector('.cp-tour__count').textContent = `${index + 1} / ${state.steps.length}`;
        pop.querySelector('[data-cp-tour-back]').disabled = index === 0;
        pop.querySelector('[data-cp-tour-next]').textContent = last ? 'Hoàn tất' : 'Tiếp (Enter)';
        if (el) {
            const r = el.getBoundingClientRect();
            if (r.top < 70 || r.bottom > window.innerHeight - 20) el.scrollIntoView({ block: 'center', inline: 'nearest', behavior: reduceMotion.matches ? 'auto' : 'smooth' });
        }
        place();
        window.setTimeout(place, reduceMotion.matches ? 0 : 350); // after the smooth scroll settles
        pop.querySelector('[data-cp-tour-next]').focus({ preventScroll: true });
    };

    const close = (finished) => {
        if (!state) return;
        const { id, root, check, lastFocus } = state;
        if (finished || check.checked) markRead(id);
        markClosedThisSession(id);
        state = null;
        window.removeEventListener('resize', schedule);
        window.removeEventListener('scroll', schedule, true);
        root.remove();
        document.documentElement.classList.remove('cp-tour-open');
        if (lastFocus && document.contains(lastFocus)) lastFocus.focus({ preventScroll: true });
    };

    const start = (id) => {
        const tour = tours[id];
        if (!tour) return false;
        if (state) close(false);
        const steps = tour.steps.map((step) => ({ step, el: resolve(step) })).filter((s) => s.el !== undefined);
        if (steps.length === 0 || steps.every((s) => s.el === null)) return false;
        const root = build();
        state = { id, steps, index: 0, root, spot: root.querySelector('.cp-tour__spot'), pop: root.querySelector('.cp-tour__pop'), check: root.querySelector('[data-cp-tour-read]'), lastFocus: document.activeElement };
        state.check.checked = isRead(id);
        document.documentElement.classList.add('cp-tour-open');
        window.addEventListener('resize', schedule);
        window.addEventListener('scroll', schedule, true);
        root.addEventListener('click', (event) => {
            if (event.target.closest('[data-cp-tour-close]')) close(false);
            else if (event.target.closest('[data-cp-tour-back]')) show(Math.max(state.index - 1, 0));
            else if (event.target.closest('[data-cp-tour-next]')) { if (state.index === state.steps.length - 1) close(true); else show(state.index + 1); }
        });
        show(0);
        return true;
    };

    document.addEventListener('keydown', (event) => {
        if (!state) return;
        const onControl = event.target.closest?.('.cp-tour button, .cp-tour input');
        if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); close(false); }
        else if (event.key === 'Enter' && !onControl) { event.preventDefault(); state.pop.querySelector('[data-cp-tour-next]').click(); }
        else if (event.key === 'ArrowRight') { event.preventDefault(); state.pop.querySelector('[data-cp-tour-next]').click(); }
        else if (event.key === 'ArrowLeft' && state.index > 0) { event.preventDefault(); show(state.index - 1); }
        else if (event.key === 'Tab') {
            // Keep focus inside the card while the tour is open.
            const items = Array.from(state.pop.querySelectorAll('button:not(:disabled), input'));
            const first = items[0], lastItem = items[items.length - 1];
            if (!state.pop.contains(document.activeElement)) { event.preventDefault(); first.focus(); }
            else if (event.shiftKey && document.activeElement === first) { event.preventDefault(); lastItem.focus(); }
            else if (!event.shiftKey && document.activeElement === lastItem) { event.preventDefault(); first.focus(); }
        }
    }, true);

    // ---- Page wiring --------------------------------------------------------------------------------------------------
    const currentTour = () => {
        const id = document.getElementById('cpMain')?.dataset.cpTour;
        return id && tours[id] ? id : null;
    };
    const syncHelp = () => {
        const id = currentTour();
        document.querySelectorAll('[data-cp-tour-help]').forEach((button) => { button.hidden = !id; });
    };
    let timer = 0;
    const onPage = () => {
        window.clearTimeout(timer);
        syncHelp();
        const id = currentTour();
        if (!id || closedThisSession(id)) return;
        timer = window.setTimeout(async () => {
            const onServer = await loadReads();
            if (isRead(id)) {
                // Marked in this browser before read-state was kept on the server: send it so other devices know too.
                if (!onServer.includes(id)) markRead(id);
                return;
            }
            if (currentTour() === id && !state && !closedThisSession(id)) start(id);
        }, 700);
    };

    // A button that starts one guide by hand (data-cp-tour-start="id"), opening its dialog first (data-cp-tour-open="dialogId").
    document.addEventListener('click', (event) => {
        const button = event.target.closest?.('[data-cp-tour-start]');
        if (!button) return;
        event.preventDefault();
        const dialog = button.dataset.cpTourOpen ? document.getElementById(button.dataset.cpTourOpen) : null;
        if (dialog && !dialog.open) dialog.showModal?.();
        window.setTimeout(() => start(button.dataset.cpTourStart), dialog ? 60 : 0);
    });
    // The dialog a guide lives in is closed: the guide goes with it.
    document.addEventListener('close', (event) => { if (state && event.target.contains?.(state.root)) close(false); }, true);

    document.addEventListener('click', (event) => {
        const help = event.target.closest('[data-cp-tour-help]');
        if (!help) return;
        event.preventDefault();
        const id = currentTour();
        if (id) start(id);
    });
    document.addEventListener('ta:before-swap', () => { window.clearTimeout(timer); if (state) close(false); });
    document.addEventListener('ta:load', onPage);
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', onPage); else onPage();

    window.cpTour = { start, tours };
})();
