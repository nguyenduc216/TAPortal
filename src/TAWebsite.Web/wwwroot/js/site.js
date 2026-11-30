// T.A website: mobile menu (map loads on first open), testimonial slider, 3-step quote form (sent to POST /lien-he),
// article reading progress / table of contents. Ported from the approved mockups (dich-vu.js, trang-phu.js, script.js).
(() => {
  'use strict';
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => [...r.querySelectorAll(s)];

  /* ---------- Mobile menu ---------- */
  const toggle = $('.menu-toggle');
  const nav = $('#nav');
  toggle?.addEventListener('click', () => {
    const opened = nav.classList.toggle('open');
    toggle.setAttribute('aria-expanded', String(opened));
    const map = $('.nav-visit-map', nav);
    if (opened && map && !map.src && map.dataset.src && getComputedStyle($('.nav-visit', nav)).display !== 'none') map.src = map.dataset.src;
  });
  nav?.querySelectorAll('a').forEach(a => a.addEventListener('click', () => {
    nav.classList.remove('open');
    toggle?.setAttribute('aria-expanded', 'false');
  }));

  /* ---------- Tabs (service finder, scope by period) ---------- */
  $$('[role="tablist"]').forEach(list => {
    const tabs = $$('[role="tab"]', list);
    const select = tab => tabs.forEach(t => {
      const on = t === tab;
      t.setAttribute('aria-selected', String(on));
      t.tabIndex = on ? 0 : -1;
      const panel = document.getElementById(t.getAttribute('aria-controls'));
      if (panel) panel.hidden = !on;
    });
    tabs.forEach((tab, i) => {
      tab.addEventListener('click', () => select(tab));
      tab.addEventListener('keydown', e => {
        const dir = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[e.key];
        if (!dir) return;
        e.preventDefault();
        const next = tabs[(i + dir + tabs.length) % tabs.length];
        select(next); next.focus();
      });
    });
  });

  /* ---------- Checklist after company setup ---------- */
  const todo = $('.dv-todo');
  if (todo) {
    const boxes = $$('input[type=checkbox]', todo);
    const bar = $('.dv-progress-bar span'), label = $('.dv-progress-count');
    const update = () => {
      const done = boxes.filter(b => b.checked).length;
      if (bar) bar.style.width = (done / boxes.length * 100) + '%';
      if (label) label.textContent = done + '/' + boxes.length;
    };
    boxes.forEach(b => b.addEventListener('change', update));
    update();
  }

  /* ---------- Testimonials ---------- */
  const box = $('.v9-testimonials[data-quotes]');
  if (box) {
    const quotes = JSON.parse(box.dataset.quotes || '[]');
    const note = $('.v9-quote-author', box)?.textContent || '';
    let i = 0;
    const body = $('.v9-quote-body', box);
    const still = window.matchMedia('(prefers-reduced-motion: reduce)');
    let busy = false;
    const show = () => {
      $('.v9-quote-text', box).textContent = quotes[i].text;
      const author = $('.v9-quote-author', box);
      author.textContent = quotes[i].author ? '— ' + quotes[i].author : note;
      author.hidden = !author.textContent;
      $$('.v9-dots span', box).forEach((d, k) => d.classList.toggle('active', k === i));
    };
    // Slide the quote out and the next one in from the side it comes from (dir 1 = next, -1 = previous).
    // Timers, not animation promises, drive the steps, and the incoming animation has no fill: whatever happens to
    // the animations (paused tab, throttled frames), the quote always ends at rest and fully visible.
    const go = (dir) => {
      if (busy || quotes.length < 2) return;
      i = (i + dir + quotes.length) % quotes.length;
      if (still.matches || !body || !body.animate) { show(); return; }
      busy = true;
      const out = body.animate([{ transform: 'translateX(0)', opacity: 1 }, { transform: `translateX(${-dir * 48}px)`, opacity: 0 }],
        { duration: 200, easing: 'ease-in', fill: 'forwards' });
      window.setTimeout(() => {
        show();
        body.animate([{ transform: `translateX(${dir * 48}px)`, opacity: 0 }, { transform: 'translateX(0)', opacity: 1 }],
          { duration: 320, easing: 'cubic-bezier(.2,.7,.2,1)' });
        out.cancel();
        window.setTimeout(() => { busy = false; }, 330);
      }, 200);
    };
    // Auto-advance every 6 s; pauses while the pointer or keyboard focus is on the block or the tab is hidden.
    let timer = 0, paused = false;
    const restart = () => {
      window.clearInterval(timer);
      if (quotes.length > 1 && !still.matches) timer = window.setInterval(() => { if (!paused && !document.hidden) go(1); }, 6000);
    };
    $('.v9-slide-prev', box)?.addEventListener('click', () => { go(-1); restart(); });
    $('.v9-slide-next', box)?.addEventListener('click', () => { go(1); restart(); });
    box.addEventListener('mouseenter', () => { paused = true; });
    box.addEventListener('mouseleave', () => { paused = false; });
    box.addEventListener('focusin', () => { paused = true; });
    box.addEventListener('focusout', () => { paused = false; });
    // Swipe left/right on touch screens.
    let x0 = null;
    box.addEventListener('touchstart', (e) => { x0 = e.touches[0].clientX; }, { passive: true });
    box.addEventListener('touchend', (e) => {
      if (x0 === null) return;
      const dx = e.changedTouches[0].clientX - x0;
      x0 = null;
      if (Math.abs(dx) > 40) { go(dx < 0 ? 1 : -1); restart(); }
    });
    restart();
  }

  /* ---------- Quote request form ---------- */
  const form = $('#quote-form');
  if (form) {
    const panels = $$('.ct-panel', form);
    const stepsUi = $$('.ct-steps li');
    const prev = $('#ct-prev'), next = $('#ct-next'), submit = $('#ct-submit');
    const err = $('#ct-error'), counter = $('#ct-counter');
    let step = 0;

    const labelOf = i => i.closest('label')?.querySelector('b')?.textContent.trim() || i.value;
    const summary = () => {
      $('#sum-service').textContent = $$('input[name=service]:checked', form).map(labelOf).join(', ');
      const type = $('input[name=type]:checked', form);
      $('#sum-type').textContent = type ? labelOf(type) : '';
      const vol = $('#f-volume'), staff = $('#f-staff');
      $('#sum-scale').textContent = [vol.value, staff.value].filter(Boolean).join(' · ');
      $('#sum-time').textContent = $('#f-time').value;
    };

    const show = (i, focus = true) => {
      step = i;
      panels.forEach((p, k) => (p.hidden = k !== i));
      stepsUi.forEach((li, k) => {
        li.classList.toggle('is-active', k === i);
        li.classList.toggle('is-done', k < i);
        if (k === i) li.setAttribute('aria-current', 'step'); else li.removeAttribute('aria-current');
      });
      prev.hidden = i === 0;
      next.hidden = i === panels.length - 1;
      submit.hidden = i !== panels.length - 1;
      counter.textContent = `Bước ${i + 1}/${panels.length}`;
      err.textContent = '';
      if (focus) {
        panels[i].querySelector('h2')?.focus({ preventScroll: true });
        if (form.getBoundingClientRect().top < 100) form.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }
    };

    const validate = () => {
      $$('.ct-field.invalid', form).forEach(f => f.classList.remove('invalid'));
      if (step === 0 && !$('input[name=service]:checked', form)) return 'Vui lòng chọn ít nhất một dịch vụ quan tâm.';
      if (step === 1 && !$('input[name=type]:checked', form)) return 'Vui lòng chọn loại hình / tình trạng doanh nghiệp.';
      if (step === 2) {
        const bad = [];
        const name = $('#f-name'), phone = $('#f-phone'), email = $('#f-email');
        if (!name.value.trim()) bad.push(name);
        if (!/^(0|\+84)[0-9 .]{8,12}$/.test(phone.value.trim())) bad.push(phone);
        if (email.value && !email.checkValidity()) bad.push(email);
        bad.forEach(el => el.closest('.ct-field').classList.add('invalid'));
        if (bad.length) { bad[0].focus(); return 'Vui lòng nhập họ tên và số điện thoại hợp lệ; email (nếu có) cần đúng định dạng.'; }
        if (!$('#f-consent').checked) return 'Vui lòng đồng ý để T.A sử dụng thông tin nhằm liên hệ tư vấn.';
      }
      return '';
    };

    next.addEventListener('click', () => { const m = validate(); if (m) { err.textContent = m; return; } show(step + 1); });
    prev.addEventListener('click', () => show(step - 1));
    form.addEventListener('change', summary);
    form.addEventListener('submit', async e => {
      e.preventDefault();
      const m = validate(); if (m) { err.textContent = m; return; }
      submit.disabled = true;
      submit.textContent = 'ĐANG GỬI…';
      try {
        const response = await fetch(form.action, { method: 'POST', body: new FormData(form), headers: { Accept: 'application/json' }, credentials: 'same-origin' });
        const data = await response.json().catch(() => ({}));
        if (!response.ok || !data.ok) { err.textContent = data.error || 'Chưa gửi được yêu cầu. Vui lòng thử lại hoặc gọi hotline.'; return; }
        $('#ct-done-name').textContent = $('#f-name').value.trim();
        $('.ct-wizard').hidden = true;
        $('#ct-done').hidden = false;
        $('#ct-done h2').focus();
      } catch {
        err.textContent = 'Không kết nối được máy chủ. Vui lòng kiểm tra mạng và thử lại.';
      } finally {
        submit.disabled = false;
        submit.textContent = 'GỬI YÊU CẦU';
      }
    });
    $('#ct-restart')?.addEventListener('click', () => {
      const token = $('input[name=__RequestVerificationToken]', form)?.value;
      form.reset();
      if (token) $('input[name=__RequestVerificationToken]', form).value = token;
      summary();
      $('.ct-wizard').hidden = false; $('#ct-done').hidden = true; show(0);
    });
    summary(); show(0, false);
  }

  /* ---------- Article ---------- */
  const article = $('.ar-body');
  if (article) {
    const bar = $('.ar-progress');
    const links = $$('.ar-toc a');
    const heads = links.map(a => document.getElementById(decodeURIComponent(a.getAttribute('href').slice(1)))).filter(Boolean);
    const onScroll = () => {
      const r = article.getBoundingClientRect();
      const total = r.height - innerHeight * 0.6;
      if (bar) bar.style.width = Math.min(100, Math.max(0, (-r.top / total) * 100)) + '%';
      let idx = 0;
      heads.forEach((h, i) => { if (h.getBoundingClientRect().top < Math.max(260, innerHeight * 0.32)) idx = i; });
      links.forEach((a, i) => a.classList.toggle('is-active', i === idx));
    };
    addEventListener('scroll', onScroll, { passive: true }); onScroll();
    $('#ar-copy')?.addEventListener('click', async e => {
      try { await navigator.clipboard.writeText(location.href); e.target.textContent = 'Đã sao chép ✓'; }
      catch { e.target.textContent = 'Không sao chép được'; }
    });
    $('#ar-print')?.addEventListener('click', () => print());
    // Copy-link button under the title.
    $$('[data-copy-link]').forEach(b => b.addEventListener('click', async () => {
      const label = b.textContent;
      try { await navigator.clipboard.writeText(location.href.split('#')[0]); b.textContent = '✓ Đã sao chép'; }
      catch { window.prompt('Sao chép đường link bài viết:', location.href.split('#')[0]); }
      setTimeout(() => { b.textContent = label; }, 2000);
    }));
  }
})();

// Video posts (Video truyền thông): settings video.autoplay / video.fullscreen. The video first tries to play with sound; when the
// browser refuses (no tap on the site yet) it plays muted and the first tap/key anywhere turns the sound on. The Fullscreen API
// needs a tap, so "full screen" on load is a page overlay; ⛶ asks for real fullscreen. ".vd-strip" = the other videos (slider).
(() => {
  document.querySelectorAll('.vd-strip').forEach(strip => {
    const track = strip.querySelector('.vd-strip-track');
    strip.querySelectorAll('.vd-strip-nav').forEach(b => b.addEventListener('click', e => {
      e.stopPropagation();
      track.scrollBy({ left: Number(b.dataset.dir) * track.clientWidth * 0.8, behavior: 'smooth' });
    }));
  });
  const body = document.querySelector('.ar-body[data-video-autoplay], .ar-body[data-video-full]');
  const video = body?.querySelector('video');
  if (!video) return;
  // Only these events count as a tap for the browser's sound rule (on phones a touch counts when the finger lifts, not on
  // touchstart/pointerdown). The listener stays until the sound is really on, so a swipe or a refused attempt does not use it up.
  const events = ['pointerup', 'touchend', 'click', 'keydown'];
  const unmuteOnTouch = () => {
    const stop = () => events.forEach(t => removeEventListener(t, on, true));
    const on = () => {
      if (!video.muted) { stop(); return; }
      if (navigator.userActivation && !navigator.userActivation.isActive) return;
      video.muted = false;
      video.play().then(() => { if (!video.muted) stop(); })
        .catch(() => { video.muted = true; video.play().catch(() => {}); });
    };
    events.forEach(t => addEventListener(t, on, true));
  };
  if (body.hasAttribute('data-video-autoplay')) {
    video.autoplay = true;
    if (body.hasAttribute('data-video-muted')) {
      // The post asks for no sound on load: muted until the viewer presses Bật tiếng (or the player's own button).
      video.muted = true;
      video.play().catch(() => {});
    } else {
      video.muted = false;
      video.play().catch(() => { video.muted = true; video.play().catch(() => {}); unmuteOnTouch(); });
    }
  }
  if (!body.hasAttribute('data-video-full')) return;
  // Full screen on load (operator 2026-11-30): the video fills the whole screen at once (page overlay); the first tap also
  // asks the browser for real fullscreen (it needs a tap). While the sound is off, "Chạm để bật tiếng" floats on the video.
  const home = document.createComment('video');
  video.before(home);
  const box = document.createElement('div');
  box.className = 'vd-overlay';
  box.setAttribute('role', 'dialog');
  box.setAttribute('aria-label', 'Xem video');
  box.innerHTML = '<div class="vd-stage"><button type="button" class="vd-sound" data-vd="sound">🔇 Chạm để bật tiếng</button>' +
    '<div class="vd-overlay-bar"><button type="button" data-vd="fs" aria-label="Toàn màn hình">⛶</button>' +
    '<button type="button" data-vd="close" aria-label="Đóng video">✕ Đóng</button></div></div>';
  const stage = box.firstElementChild;
  stage.prepend(video);
  const strip = body.querySelector('.vd-strip');
  const stripHome = document.createComment('strip');
  if (strip) { strip.before(stripHome); box.classList.add('has-strip'); box.append(strip); }
  document.body.append(box);
  document.documentElement.classList.add('vd-locked');
  const sound = box.querySelector('[data-vd="sound"]');
  const fsButton = box.querySelector('[data-vd="fs"]');
  const syncSound = () => { sound.hidden = !video.muted; };
  syncSound();
  video.addEventListener('volumechange', syncSound);
  const isFull = () => !!(document.fullscreenElement || document.webkitFullscreenElement);
  // The overlay itself goes fullscreen, so the floating sound button and the bar stay on top of the video. iPhones only
  // let the <video> go fullscreen: there the page overlay already fills the screen, so it is not forced.
  const goFull = () => {
    if (isFull() || !box.isConnected) return;
    const req = box.requestFullscreen || box.webkitRequestFullscreen;
    if (req) Promise.resolve(req.call(box)).catch(() => {});
  };
  const syncFs = () => { fsButton.textContent = isFull() ? '🗗' : '⛶'; fsButton.setAttribute('aria-label', isFull() ? 'Thoát toàn màn hình' : 'Toàn màn hình'); };
  document.addEventListener('fullscreenchange', syncFs);
  document.addEventListener('webkitfullscreenchange', syncFs);
  const unmute = () => { video.muted = false; video.play().catch(() => {}); };
  sound.addEventListener('click', () => { unmute(); goFull(); });
  fsButton.addEventListener('click', () => {
    if (isFull()) { (document.exitFullscreen || document.webkitExitFullscreen)?.call(document); return; }
    unmute();
    if (box.requestFullscreen || box.webkitRequestFullscreen) goFull();
    else video.webkitEnterFullscreen?.();
  });
  const close = () => {
    if (!box.isConnected) return;
    if (isFull()) (document.exitFullscreen || document.webkitExitFullscreen)?.call(document)?.catch?.(() => {});
    home.replaceWith(video);
    if (strip) stripHome.replaceWith(strip);
    box.remove();
    document.documentElement.classList.remove('vd-locked');
    removeEventListener('keydown', onKey);
    document.removeEventListener('fullscreenchange', syncFs);
    document.removeEventListener('webkitfullscreenchange', syncFs);
  };
  const onKey = e => { if (e.key === 'Escape' && !isFull()) close(); };
  addEventListener('keydown', onKey);
  box.querySelector('[data-vd="close"]').addEventListener('click', close);
  // The first tap on the video (not on Đóng / the other videos) also takes the real fullscreen.
  stage.addEventListener('click', e => { if (!e.target.closest('[data-vd="close"], [data-vd="fs"]')) goFull(); });
  // With the slider the overlay stays open at the end so the next video can be picked.
})();

// End of a video (operator 2026-11-30): many clips end on black frames, so when a video ends its cover (the poster) or,
// without one, the T.A logo covers the player, with "Xem lại". Playing again (button or the player) hides it.
(() => {
  document.querySelectorAll('.ar-body video, .vd-overlay video').forEach(video => {
    let card = null;
    const hide = () => { if (card) card.hidden = true; };
    video.addEventListener('play', hide);
    video.addEventListener('seeking', () => { if (video.currentTime < video.duration - 0.5) hide(); });
    video.addEventListener('ended', () => {
      if (!card) {
        card = document.createElement('div');
        card.className = 'vd-endcard' + (video.poster ? '' : ' is-logo');
        const img = document.createElement('img');
        img.alt = '';
        img.src = video.poster || '/site-assets/ta-logo.png';
        const again = document.createElement('button');
        again.type = 'button';
        again.textContent = '↻ Xem lại';
        again.addEventListener('click', e => { e.stopPropagation(); hide(); video.currentTime = 0; video.play().catch(() => {}); });
        card.append(img, again);
      }
      // The card sits over the video in its box: the full-screen stage, or a frame added around an article video.
      let host = video.parentElement;
      if (!host.matches('.vd-stage, .vd-frame')) {
        const frame = document.createElement('span');
        frame.className = 'vd-frame';
        video.replaceWith(frame);
        frame.append(video);
        host = frame;
      }
      host.append(card);
      card.hidden = false;
    });
  });
})();
