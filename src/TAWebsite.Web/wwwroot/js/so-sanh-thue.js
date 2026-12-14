// WEBSITE-TA: công cụ "So sánh cách tính thuế" (/cong-cu/so-sanh-thue). The estimate is computed by the server
// (POST /cong-cu/so-sanh-thue/tinh, TAWebsite.Core.Tools.TaxCompare); this script only reads the form and draws the result.
(function () {
    'use strict';
    var form = document.getElementById('tc-form');
    if (!form) return;
    var root = form.closest('.tc');
    var linesBox = document.getElementById('tc-lines');
    var cardsBox = document.getElementById('tc-cards');
    var summaryBox = document.getElementById('tc-summary');
    var chartBox = document.getElementById('tc-chart-box');
    var errorBox = document.getElementById('tc-error');
    var token = form.querySelector('input[name="__RequestVerificationToken"]');
    var COLORS = { 'hkd-revenue': '#0b5a91', 'hkd-income': '#d7a407', 'dn-profit': '#08742c', 'dn-revenue': '#9b51e0' };
    var SHORT = { 'hkd-revenue': 'Hộ – theo doanh thu', 'hkd-income': 'Hộ – theo lợi nhuận', 'dn-profit': 'DN – TNDN theo lợi nhuận', 'dn-revenue': 'DN – TNDN theo % doanh thu' };

    function digits(s) { return (s || '').replace(/\D/g, '').slice(0, 15); }
    function num(input) { var d = digits(input && input.value); return d ? Number(d) : 0; }
    function fmt(n) { return Math.round(n).toLocaleString('vi-VN'); }
    function money(n) { return fmt(n) + ' đ'; }
    function short(n) {
        var a = Math.abs(n);
        if (a >= 1e9) return (n / 1e9).toLocaleString('vi-VN', { maximumFractionDigits: 2 }) + ' tỷ';
        if (a >= 1e6) return (n / 1e6).toLocaleString('vi-VN', { maximumFractionDigits: 1 }) + ' tr';
        return fmt(n);
    }
    function esc(s) { var d = document.createElement('div'); d.textContent = s == null ? '' : String(s); return d.innerHTML; }
    function val(name) { var el = form.elements[name]; return el ? el.value : ''; }
    function radio(name) { var el = form.querySelector('input[name="' + name + '"]:checked'); return el ? el.value : ''; }

    // Money inputs keep thousand separators while typing.
    form.addEventListener('input', function (e) {
        var t = e.target;
        if (t.closest && t.closest('.tc-money')) {
            var d = digits(t.value);
            t.value = d ? Number(d).toLocaleString('vi-VN') : '';
        }
    });

    function revenueTotal() {
        var sum = 0;
        linesBox.querySelectorAll('input[name="revenue"]').forEach(function (i) { sum += num(i); });
        return sum;
    }

    function costTotal() {
        if (radio('costMode') === 'detail') {
            return ['costGoods', 'costStaff', 'costRent', 'costDep', 'costOther'].reduce(function (s, n) { return s + num(form.elements[n]); }, 0);
        }
        return Math.round(revenueTotal() * (100 - Number(val('margin'))) / 100);
    }

    function input() {
        var lines = [];
        linesBox.querySelectorAll('.tc-line').forEach(function (row) {
            lines.push({ code: row.querySelector('select[name="code"]').value, revenue: num(row.querySelector('input')), vat: Number(row.querySelector('select[name="vat"]').value) });
        });
        var prior = digits(val('priorRevenue'));
        return {
            lines: lines,
            cost: costTotal(),
            invoicedCostPercent: Number(val('invoiced')),
            hkdBookkeepingCost: num(form.elements.hkdBook),
            dnComplianceCost: num(form.elements.dnCost),
            priorYearRevenue: prior ? Number(prior) : null,
            newSmeExemption: form.elements.newSme.checked,
            vatCredit: form.elements.vatCredit.checked,
            priceIncludesVat: radio('vatPrice') !== 'excl',
            vatInvoicedCostPercent: Number(val('vatInvoiced')),
            inputVatPercent: Number(val('inputVat')),
            withdrawPercent: Number(val('withdraw'))
        };
    }

    function card(s, best) {
        var cls = 'tc-card' + (s.available ? '' : ' is-off') + (s.key === best ? ' is-best' : '');
        var h = '<article class="' + cls + '"><h3>' + esc(s.name) + '</h3>';
        if (!s.available) return h + '<p class="tc-off">' + esc(s.reason) + '</p></article>';
        h += '<div class="tc-total">' + money(s.totalTax + s.compliance) + '<small>' + (s.compliance > 0 ? 'thuế + chi phí kế toán' : 'tổng thuế phải nộp') + ' · thuế bằng ' + s.effectiveRate.toLocaleString('vi-VN') + '% doanh thu</small></div>';
        h += '<ul class="tc-rows">';
        var dn = s.key.indexOf('dn') === 0;
        if (dn && s.vatMethod === 'credit') {
            h += '<li class="sub"><span>GTGT đầu ra</span><b>' + money(s.vatOutput) + '</b></li>';
            h += '<li class="sub"><span>Trừ GTGT đầu vào được khấu trừ</span><b>−' + money(s.vatInput) + '</b></li>';
            h += '<li><span>Thuế GTGT phải nộp (khấu trừ)</span><b>' + money(s.vat) + '</b></li>';
        } else {
            h += '<li><span>' + (dn ? 'Thuế GTGT (trực tiếp)' : 'Thuế GTGT') + '</span><b>' + money(s.vat) + '</b></li>';
        }
        h += '<li><span>' + (s.key.indexOf('hkd') === 0 ? 'Thuế TNCN' : 'Thuế TNDN') + '</span><b>' + money(s.incomeTax) + '</b></li>';
        if (s.key.indexOf('dn') === 0) h += '<li><span>Thuế khi rút lợi nhuận</span><b>' + money(s.dividendTax) + '</b></li>';
        if (s.compliance > 0) h += '<li><span>Chi phí kế toán, sổ sách</span><b>' + money(s.compliance) + '</b></li>';
        h += '<li class="net"><span>Chủ thực nhận</span><b>' + money(s.ownerNet) + '</b></li></ul>';
        if (s.notes && s.notes.length) h += '<details class="tc-notes"><summary>Ghi chú (' + s.notes.length + ')</summary><ul>' + s.notes.map(function (n) { return '<li>' + esc(n) + '</li>'; }).join('') + '</ul></details>';
        return h + '</article>';
    }

    function summary(r) {
        if (!r.revenue) return '<p class="tc-help">Nhập doanh thu để xem kết quả.</p>';
        var byKey = {};
        r.scenarios.forEach(function (s) { byKey[s.key] = s; });
        var h = '';
        var best = byKey[r.best];
        if (best) {
            var others = r.scenarios.filter(function (s) { return s.available && s.key !== best.key && s.key !== 'dn-revenue'; })
                .map(function (s) { return s.ownerNet; });
            var gap = others.length ? Math.min.apply(null, others.map(function (n) { return best.ownerNet - n; })) : 0;
            h += '<p class="tc-best">Có lợi nhất: <b>' + esc(best.name) + '</b>' + (gap > 0 ? '<br><small>Chủ nhận nhiều hơn phương án kế tiếp <b>' + money(gap) + '</b>/năm</small>' : '') + '</p>';
        }
        h += '<p class="tc-facts"><span>Doanh thu <b>' + short(r.revenue) + '</b></span><span>Chi phí <b>' + short(r.cost) + '</b></span><span>Lãi trước thuế <b>' + short(r.profit) + '</b></span>';
        if (r.deductibleCost < r.cost) h += '<span>Chi phí được trừ <b>' + short(r.deductibleCost) + '</b></span>';
        h += '</p>';
        if (r.breakEven) {
            h += '<p class="tc-hint">Hộ kinh doanh: lãi dưới <b>' + short(r.breakEven.profit) + '</b> (khoảng ' + r.breakEven.marginPercent.toLocaleString('vi-VN') +
                '% doanh thu) thì tính theo lợi nhuận có lợi hơn.</p>';
        }
        return h;
    }

    // Horizontal bars: total tax (+ accounting cost) of each scenario at the visitor's own numbers.
    function bars(r) {
        var box = document.getElementById('tc-bars');
        var list = r.scenarios;
        var max = 0;
        list.forEach(function (s) { if (s.available && s.totalTax + s.compliance > max) max = s.totalTax + s.compliance; });
        if (max <= 0) max = 1;
        box.innerHTML = list.map(function (s) {
            var total = s.totalTax + s.compliance;
            var cls = 'tc-bar' + (!s.available ? ' is-off' : s.key === r.best ? ' is-best' : s.key === 'dn-revenue' ? ' is-ref' : '');
            var width = s.available ? Math.max(2, Math.round(total / max * 100)) : 0;
            var value = s.available ? money(total) : 'Không áp dụng';
            return '<div class="' + cls + '"><div class="tc-bar-label"><span>' + esc(SHORT[s.key] + (s.key === 'dn-revenue' && s.available ? ' (tham khảo)' : '')) + '</span><b>' + esc(value) + '</b></div>' +
                '<div class="tc-bar-track"><i style="width:' + width + '%"></i></div></div>';
        }).join('');
    }

    // "Thuế GTGT nếu là doanh nghiệp": the method the revenue requires, decided on the server (credit from 1 tỷ a year).
    var vatStatusBox = document.getElementById('tc-vat-status'), moreSum = document.getElementById('tc-more-sum');
    function vatStatus(v) {
        if (!v) return;
        vatStatusBox.textContent = v.text;
        moreSum.textContent = v.method === 'credit' ? 'GTGT khấu trừ · ' + val('vatInvoiced') + '% chi phí có hóa đơn GTGT' : 'GTGT trực tiếp trên doanh thu';
        vatStatusBox.classList.toggle('is-credit', v.method === 'credit');
        document.getElementById('tc-vat-voluntary').hidden = v.mandatory;
        document.getElementById('tc-vat-credit').hidden = v.method !== 'credit';
    }

    function chart(points) {
        if (!points || !points.length) { chartBox.hidden = true; return; }
        var keys = Object.keys(COLORS).filter(function (k) { return points.some(function (p) { return p.totals[k] != null; }); });
        var max = 0;
        points.forEach(function (p) { keys.forEach(function (k) { if (p.totals[k] != null && p.totals[k] > max) max = p.totals[k]; }); });
        if (max <= 0) max = 1;
        var W = 560, H = 230, L = 58, R = 12, T = 12, B = 30;
        function x(m) { return L + (W - L - R) * m / 40; }
        function y(v) { return T + (H - T - B) * (1 - v / max); }
        var s = '<svg viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Biểu đồ tổng thuế theo tỷ lệ lợi nhuận">';
        for (var g = 0; g <= 4; g++) {
            var v = max * g / 4, yy = y(v);
            s += '<line x1="' + L + '" x2="' + (W - R) + '" y1="' + yy + '" y2="' + yy + '" stroke="#e6eef5"/>';
            s += '<text x="' + (L - 6) + '" y="' + (yy + 4) + '" text-anchor="end" font-size="10.5" fill="#60758b">' + esc(short(v)) + '</text>';
        }
        for (var m = 0; m <= 40; m += 10) s += '<text x="' + x(m) + '" y="' + (H - 10) + '" text-anchor="middle" font-size="10.5" fill="#60758b">' + m + '%</text>';
        keys.forEach(function (k) {
            var d = '', pen = false;
            points.forEach(function (p) {
                var v = p.totals[k];
                if (v == null) { pen = false; return; }
                d += (pen ? 'L' : 'M') + x(p.margin).toFixed(1) + ' ' + y(v).toFixed(1);
                pen = true;
            });
            if (d) s += '<path d="' + d + '" fill="none" stroke="' + COLORS[k] + '" stroke-width="2.4" stroke-linejoin="round" stroke-linecap="round"/>';
        });
        var margin = radio('costMode') === 'margin' ? Number(val('margin')) : null;
        if (margin != null && margin <= 40) s += '<line x1="' + x(margin) + '" x2="' + x(margin) + '" y1="' + T + '" y2="' + (H - B) + '" stroke="#052b50" stroke-dasharray="3 3"/>';
        s += '</svg><div class="tc-legend">' + keys.map(function (k) { return '<span><i style="background:' + COLORS[k] + '"></i>' + esc(SHORT[k]) + '</span>'; }).join('') + '</div>';
        document.getElementById('tc-chart').innerHTML = s;
        chartBox.hidden = false;
    }

    var timer = 0, seq = 0;
    function schedule() { clearTimeout(timer); timer = setTimeout(function () { timer = 0; run(); }, 450); }

    // Busy state: the same box as the systems' "Đang kết nối lại" notice (T.A logo in a ring, turning slowly: once per 2 s) fades
    // in over the results while they are recalculated, stays at least 1 s so it reads calmly, fades out, then the new
    // figures fade up and the "updated at" stamp refreshes.
    var busyBox = document.getElementById('tc-busy'), stamp = document.getElementById('tc-stamp'), busySince = 0, busyTimer = 0;
    var outBox = document.getElementById('tc-output');
    function busy(on) {
        clearTimeout(busyTimer);
        if (on) { busySince = Date.now(); root.classList.add('is-loading'); busyBox.classList.add('is-on'); return Promise.resolve(); }
        var wait = Math.max(0, 1000 - (Date.now() - busySince));
        return new Promise(function (done) {
            busyTimer = setTimeout(function () { root.classList.remove('is-loading'); busyBox.classList.remove('is-on'); done(); }, wait);
        });
    }
    function flash() {
        outBox.classList.remove('is-fresh');
        void outBox.offsetWidth;
        outBox.classList.add('is-fresh');
        var t = new Date();
        stamp.textContent = 'Vừa cập nhật ' + ('0' + t.getHours()).slice(-2) + ':' + ('0' + t.getMinutes()).slice(-2) + ':' + ('0' + t.getSeconds()).slice(-2);
        stamp.hidden = false;
    }

    function run() {
        var body = input();
        if (!body.lines.some(function (l) { return l.revenue > 0; })) {
            summaryBox.innerHTML = summary({ revenue: 0 });
            cardsBox.innerHTML = '';
            chartBox.hidden = true;
            document.getElementById('tc-bars-box').hidden = true;
            return;
        }
        var mine = ++seq;
        busy(true);
        fetch(form.dataset.endpoint, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token ? token.value : '' },
            credentials: 'same-origin',
            body: JSON.stringify(body)
        }).then(function (res) {
            return res.json().catch(function () { return { ok: false }; }).then(function (data) { return { res: res, data: data }; });
        }).then(function (x) {
            if (mine !== seq) return;
            return busy(false).then(function () { if (mine === seq) return x; });
        }).then(function (x) {
            if (!x) return;
            if (!x.res.ok || !x.data.ok) throw new Error((x.data && x.data.error) || 'Chưa tính được, vui lòng tải lại trang và thử lại.');
            errorBox.hidden = true;
            var r = x.data.result;
            summaryBox.innerHTML = summary(r);
            cardsBox.innerHTML = r.scenarios.map(function (s) { return card(s, r.best); }).join('');
            bars(r);
            vatStatus(r.dnVat);
            document.getElementById('tc-bars-box').hidden = false;
            chart(r.chart);
            flash();
        }).catch(function (err) {
            if (mine !== seq) return;
            busy(false);
            errorBox.textContent = err.message || 'Chưa tính được, vui lòng thử lại.';
            errorBox.hidden = false;
        });
    }

    // Industry lines: add / remove (at most 6).
    function refreshRemove() {
        var rows = linesBox.querySelectorAll('.tc-line');
        rows.forEach(function (r) { r.querySelector('.tc-remove').hidden = rows.length < 2; });
        document.getElementById('tc-add').hidden = rows.length >= 6;
    }
    document.getElementById('tc-add').addEventListener('click', function () {
        var first = linesBox.querySelector('.tc-line');
        var row = first.cloneNode(true);
        row.querySelector('input').value = '';
        row.querySelector('select[name="vat"]').value = '10';
        var sel = row.querySelector('select[name="code"]');
        sel.selectedIndex = Math.min(linesBox.children.length, sel.options.length - 1);
        linesBox.appendChild(row);
        refreshRemove();
        row.querySelector('input').focus();
        schedule();
    });
    linesBox.addEventListener('click', function (e) {
        if (!e.target.classList.contains('tc-remove')) return;
        e.target.closest('.tc-line').remove();
        refreshRemove();
        schedule();
    });

    // Cost mode, VAT method, slider labels.
    function sync() {
        var mode = radio('costMode');
        form.querySelectorAll('.tc-cost').forEach(function (b) { b.hidden = b.dataset.mode !== mode; });
        suggestVatInvoiced();
        document.getElementById('tc-vatinv-out').textContent = val('vatInvoiced') + '%';
        document.getElementById('tc-margin-out').textContent = val('margin') + '%';
        document.getElementById('tc-invoiced-out').textContent = val('invoiced') + '%';
        document.getElementById('tc-withdraw-out').textContent = val('withdraw') + '%';
    }
    // With detailed costs the share bought with VAT invoices is suggested from them (goods, rent, depreciation, other: yes; wages: no),
    // never above the share with valid invoices, until the visitor moves that slider.
    var vatTouched = false;
    function suggestVatInvoiced() {
        if (vatTouched || radio('costMode') !== 'detail') return;
        var total = costTotal();
        if (total <= 0) return;
        var withVat = total - num(form.elements.costStaff);
        var share = Math.min(Number(val('invoiced')), Math.round(withVat / total * 100 / 5) * 5);
        form.elements.vatInvoiced.value = share;
    }
    form.elements.vatInvoiced.addEventListener('input', function () { vatTouched = true; });

    // Typing in the AI assistant box is not a change of the figures.
    function inAssistant(e) { return e.target.closest && e.target.closest('.tc-ai'); }
    form.addEventListener('input', function (e) { if (inAssistant(e)) return; sync(); schedule(); });
    form.addEventListener('change', function (e) {
        if (inAssistant(e)) return;
        sync();
        schedule();
    });

    // Filled in by the AI assistant (tro-ly-thue.js) with the values Claude read from the visitor's description.
    function setMoney(input, v) { input.value = v > 0 ? Math.round(v).toLocaleString('vi-VN') : ''; }
    function fill(f) {
        var rows = linesBox.querySelectorAll('.tc-line');
        for (var i = rows.length - 1; i > 0; i--) rows[i].remove();
        var first = linesBox.querySelector('.tc-line');
        (f.lines || []).slice(0, 6).forEach(function (l, i) {
            var row = i === 0 ? first : first.cloneNode(true);
            row.querySelector('select[name="code"]').value = l.code;
            row.querySelector('select[name="vat"]').value = String([10, 8, 5, 0, -1].indexOf(Number(l.vat)) >= 0 ? Number(l.vat) : (f.outputVat || 10));
            setMoney(row.querySelector('input'), l.revenue);
            if (i > 0) linesBox.appendChild(row);
        });
        refreshRemove();
        var mode = form.querySelector('input[name="costMode"][value="' + (f.costMode === 'detail' ? 'detail' : 'margin') + '"]');
        if (mode) mode.checked = true;
        form.elements.margin.value = f.margin;
        setMoney(form.elements.costGoods, f.costGoods);
        setMoney(form.elements.costStaff, f.costStaff);
        setMoney(form.elements.costRent, f.costRent);
        setMoney(form.elements.costDep, f.costDep);
        setMoney(form.elements.costOther, f.costOther);
        form.elements.invoiced.value = f.invoiced;
        form.elements.vatCredit.checked = f.vatMethod === 'credit';
        var price = form.querySelector('input[name="vatPrice"][value="' + (f.priceIncludesVat === false ? 'excl' : 'incl') + '"]');
        if (price) price.checked = true;
        if (f.vatInvoiced != null) { form.elements.vatInvoiced.value = f.vatInvoiced; vatTouched = true; }
        form.elements.inputVat.value = String([10, 8, 5].indexOf(Number(f.inputVat)) >= 0 ? Number(f.inputVat) : 10);
        form.elements.withdraw.value = f.withdraw;
        form.elements.newSme.checked = !!f.newSme;
        setMoney(form.elements.priorRevenue, f.priorRevenue || 0);
        if (f.newSme || f.priorRevenue || f.withdraw < 100) document.getElementById('tc-more').open = true;
        sync();
        clearTimeout(timer);
        timer = 0;
        run();
    }
    // The figures now in the form, in the same shape as fill() takes (used by the assistant's follow-up questions).
    function current() {
        var body = input();
        return {
            lines: body.lines.filter(function (l) { return l.revenue > 0; }),
            costMode: radio('costMode'), margin: Number(val('margin')),
            costGoods: num(form.elements.costGoods), costStaff: num(form.elements.costStaff), costRent: num(form.elements.costRent),
            costDep: num(form.elements.costDep), costOther: num(form.elements.costOther),
            invoiced: body.invoicedCostPercent, vatMethod: body.vatCredit ? 'credit' : 'auto', outputVat: 10,
            priceIncludesVat: body.priceIncludesVat, vatInvoiced: body.vatInvoicedCostPercent, inputVat: body.inputVatPercent,
            withdraw: body.withdrawPercent, newSme: body.newSmeExemption, priorRevenue: body.priorYearRevenue || 0
        };
    }
    // Results: hidden until "Xem kết quả". Wide screens: split view beside the form, kept up to date while the figures
    // change. Narrower screens: a full-screen sheet; "Sửa số liệu" closes it.
    var wide = window.matchMedia('(min-width: 1100px)');
    var goBtn = document.getElementById('tc-go');
    function lock() { document.documentElement.classList.toggle('tc-lock', root.classList.contains('is-open') && !wide.matches); }
    function open() {
        if (timer) { clearTimeout(timer); timer = 0; run(); }
        var was = root.classList.contains('is-open');
        outBox.hidden = false;
        root.classList.add('is-open');
        lock();
        if (!was) {
            outBox.scrollTop = 0;
            var title = document.getElementById('tc-out-title');
            if (title) title.focus({ preventScroll: true });
            if (wide.matches) {
                var top = root.getBoundingClientRect().top;
                if (top > window.innerHeight * .5 || top < -form.offsetHeight + 200) root.scrollIntoView({ behavior: 'smooth', block: 'start' });
            }
        }
    }
    function close() {
        if (!root.classList.contains('is-open')) return;
        root.classList.remove('is-open');
        outBox.hidden = true;
        lock();
        goBtn.focus({ preventScroll: true });
    }
    document.getElementById('tc-close').addEventListener('click', close);
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && root.classList.contains('is-open') && !wide.matches) close(); });
    if (wide.addEventListener) wide.addEventListener('change', lock);

    // "?" buttons show the explanation right after their row.
    form.addEventListener('click', function (e) {
        var tip = e.target.closest && e.target.closest('.tc-tip');
        if (!tip) return;
        e.preventDefault();
        var text = tip.parentElement.nextElementSibling;
        if (!text || !text.classList.contains('tc-tip-text')) return;
        text.hidden = !text.hidden;
        tip.setAttribute('aria-expanded', String(!text.hidden));
    });

    window.TATaxTool = { show: function (onlyWide) { if (!onlyWide || wide.matches) open(); }, fill: fill, current: current, industries: function () {
        return Array.prototype.map.call(linesBox.querySelector('select[name="code"]').options, function (o) { return { code: o.value, label: o.textContent }; });
    }, token: function () { return token ? token.value : ''; } };

    // ?f=<base64url JSON>: link from TA Portal (Trợ lý AI thuế → history) that reopens the figures the assistant filled.
    (function fromLink() {
        var m = /[?&]f=([A-Za-z0-9_-]{8,4000})/.exec(location.search);
        if (!m) return;
        var f;
        try {
            var b64 = m[1].replace(/-/g, '+').replace(/_/g, '/');
            while (b64.length % 4) b64 += '=';
            var bytes = Uint8Array.from(atob(b64), function (c) { return c.charCodeAt(0); });
            f = JSON.parse(new TextDecoder().decode(bytes));
        } catch (e) { return; }
        function num(v, lo, hi) { v = Number(v); return isFinite(v) ? Math.min(hi, Math.max(lo, Math.round(v))) : lo; }
        if (!f || !Array.isArray(f.lines) || !f.lines.length) return;
        var codes = Array.prototype.map.call(linesBox.querySelector('select[name="code"]').options, function (o) { return o.value; });
        var big = 1e13;
        var clean = {
            lines: f.lines.filter(function (l) { return l && codes.indexOf(l.code) >= 0; }).slice(0, 6).map(function (l) { return { code: l.code, revenue: num(l.revenue, 0, big), vat: l.vat }; }),
            costMode: f.costMode === 'detail' ? 'detail' : 'margin', margin: num(f.margin, 0, 60),
            costGoods: num(f.costGoods, 0, big), costStaff: num(f.costStaff, 0, big), costRent: num(f.costRent, 0, big), costDep: num(f.costDep, 0, big), costOther: num(f.costOther, 0, big),
            invoiced: num(f.invoiced, 0, 100), vatMethod: f.vatMethod === 'credit' ? 'credit' : 'direct', outputVat: [10, 8, 5].indexOf(Number(f.outputVat)) >= 0 ? Number(f.outputVat) : 10,
            withdraw: num(f.withdraw, 0, 100), newSme: f.newSme === true, priorRevenue: f.priorRevenue ? num(f.priorRevenue, 0, big) : 0,
            priceIncludesVat: f.priceIncludesVat !== false, vatInvoiced: f.vatInvoiced != null ? num(f.vatInvoiced, 0, 100) : null,
            inputVat: [10, 8, 5].indexOf(Number(f.inputVat)) >= 0 ? Number(f.inputVat) : 10
        };
        if (!clean.lines.length) return;
        fill(clean);
        open();
    })();
    form.addEventListener('submit', function (e) { e.preventDefault(); open(); });

    refreshRemove();
    sync();
    run();
})();
