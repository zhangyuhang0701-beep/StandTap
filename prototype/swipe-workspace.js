/* 划线工作区。点击模式的圆点、面板、闪绿和调度不在这个文件里。
   未标明已拍板的交互按 PRODUCT.md 7.5 的建议默认：手动启动回放、边/角长按、划线自己的间隔。 */
(() => {
  const EDGE_SLOP = 14;
  const MIN_BOX = 120;
  const MARGIN = 8;
  const LONG_MS = 2000;
  const REC_MAX_MS = 10000;
  const PLAY = `<svg viewBox="0 0 26 26"><path fill="currentColor" d="M8 5.2v15.6c0 .9 1 1.4 1.7.9l11.2-7.8a1.1 1.1 0 0 0 0-1.8L9.7 4.3A1.1 1.1 0 0 0 8 5.2z"/></svg>`;
  const PAUSE = `<svg viewBox="0 0 26 26" fill="currentColor"><rect x="7" y="5" width="4.2" height="16" rx="1.4"/><rect x="14.8" y="5" width="4.2" height="16" rx="1.4"/></svg>`;

  function hintText() {
    const lang = window.StandTapHome && window.StandTapHome.lang
      ? window.StandTapHome.lang()
      : ((navigator.language || "en").toLowerCase().startsWith("zh") ? "zh" : "en");
    return lang === "zh"
      ? "在框内滑一次；抬手即结束录制"
      : "Swipe once inside the box; lift to finish recording";
  }

  const $ = (id) => document.getElementById(id);
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
  const primary = (e) => !(e.pointerType === "mouse" && e.button !== 0);

  function emptyProbe() {
    return {
      underIn: 0, underOut: 0, centerPass: false, outPass: false,
      didResize: false, didLong: false, didMove: false,
      unsafePlay: false, stopArmed: false, drewAfterStop: false,
    };
  }

  const sw = {
    on: false,
    phase: "idle",
    box: { x: 0, y: 0, w: 240, h: 180 },
    gesture: null,
    raw: [],
    drawing: false,
    interval: 1,
    countInfinite: true,
    countCustom: 10,
    lastCustom: 10,
    rounds: 0,
    plays: 0,
    moveCount: 0,
    freeDrags: 0,
    moveArmed: false,
    menuOpen: false,
    hintOn: true,
    wholeBoxLong: false,
    stoppedHard: false,
    gen: 0,
    timer: null,
    raf: 0,
    recTimer: null,
    animFinish: null,
    waitResolve: null,
    probe: emptyProbe(),
  };

  function stageSize() {
    const s = $("sw-stage");
    return { w: s.clientWidth, h: s.clientHeight };
  }

  function flash(el) {
    if (!el) return;
    el.classList.remove("flash");
    void el.offsetWidth;
    el.classList.add("flash");
  }

  function formatNum(sec) {
    const n = Math.round(sec * 10) / 10;
    return Number.isInteger(n) ? String(n) : n.toFixed(1);
  }

  function setPoints(id, pts) {
    const el = $(id);
    if (!el) return;
    el.setAttribute("points", pts && pts.length ? pts.map((p) => p.nx + "," + p.ny).join(" ") : "");
  }

  function hideFinger() {
    const f = $("sw-finger");
    if (f) f.classList.remove("on");
  }

  function placeFinger(nx, ny) {
    const f = $("sw-finger");
    f.classList.add("on");
    f.style.left = (nx * 100) + "%";
    f.style.top = (ny * 100) + "%";
  }

  function layoutChrome() {
    const ch = $("sw-chrome");
    const h = ch && ch.classList.contains("visible") ? ch.offsetHeight : 0;
    document.documentElement.style.setProperty("--sw-chrome-h", h + "px");
    const n = $("sw-notif");
    const nh = n && n.classList.contains("visible") ? n.offsetHeight + 16 : 0;
    document.documentElement.style.setProperty("--sw-notif-h", nh + "px");
  }

  function layout() {
    const g = $("sw-glass");
    if (!g) return;
    g.style.left = sw.box.x + "px";
    g.style.top = sw.box.y + "px";
    g.style.width = sw.box.w + "px";
    g.style.height = sw.box.h + "px";
    g.classList.toggle("compact", sw.box.w < 260 || sw.box.h < 210);
    const p = $("sw-params");
    if (!p || !p.classList.contains("show")) return;
    const m = stageSize();
    const inset = (sw.box.w < 260 || sw.box.h < 210) ? 10 : 40;
    p.style.maxWidth = Math.max(140, sw.box.w - inset * 2) + "px";
    const ph = p.offsetHeight || 52;
    const pw = p.offsetWidth || 180;
    let left = sw.box.x + inset;
    let top = sw.box.y + inset;
    if (left + pw > m.w - 8) left = Math.max(8, m.w - pw - 8);
    if (top + ph > m.h - 8) top = Math.max(8, m.h - ph - 8);
    p.style.left = left + "px";
    p.style.top = top + "px";
  }

  function placeInitial() {
    const m = stageSize();
    const maxW = Math.max(MIN_BOX, m.w - MARGIN * 2);
    const maxH = Math.max(MIN_BOX, m.h - MARGIN * 2);
    let w = Math.round(m.w * 0.4);
    let h = Math.round(m.h * 0.3);
    if (w < 240) w = Math.min(maxW, 240);
    if (h < 200) h = Math.min(maxH, 220);
    w = clamp(w, Math.min(MIN_BOX, maxW), maxW);
    h = clamp(h, Math.min(MIN_BOX, maxH), maxH);
    sw.box = {
      x: Math.round((m.w - w) / 2),
      y: Math.round((m.h - h) / 2),
      w: w,
      h: h,
    };
    layout();
  }

  function sync() {
    const g = $("sw-glass");
    if (!g) return;
    g.classList.toggle("playing", sw.phase === "playing");
    g.classList.toggle("recording", sw.phase === "recording");
    g.classList.toggle("move-armed", sw.moveArmed);
    const hint = $("sw-hint");
    hint.textContent = hintText();
    hint.classList.toggle("show", sw.on && sw.phase === "idle" && sw.hintOn);
    $("sw-capture").classList.toggle("on", sw.on && sw.phase === "recording");
    const faceOn = sw.on && sw.wholeBoxLong && sw.phase === "idle" && !sw.moveArmed && !sw.menuOpen;
    $("sw-face").classList.toggle("on", faceOn);
    const holdOn = sw.on && (sw.phase === "ready" || sw.phase === "playing") && !sw.moveArmed && !sw.menuOpen;
    const hold = $("sw-hold");
    hold.classList.toggle("on", holdOn);
    hold.classList.toggle("free", holdOn && sw.phase === "ready");
    $("sw-grab").classList.toggle("on", sw.on && sw.moveArmed);
    $("sw-params").classList.toggle("show", sw.on && sw.phase === "ready" && !sw.moveArmed);
    const hideActs = !sw.on || sw.phase === "recording" || sw.moveArmed;
    $("sw-main").classList.toggle("show", !hideActs);
    $("sw-rerecord").classList.toggle("show", sw.on && sw.phase === "ready" && !sw.moveArmed);
    $("sw-close").classList.toggle("show", sw.on && sw.phase === "playing" && !sw.moveArmed);
    $("sw-main").innerHTML = sw.phase === "playing" ? PAUSE : PLAY;
    $("sw-main").setAttribute("aria-label", sw.phase === "playing" ? "Pause" : (sw.phase === "ready" ? "Play" : "Record"));
    $("sw-shield").classList.toggle("on", sw.menuOpen);
    $("sw-menu").classList.toggle("on", sw.menuOpen);
    layout();
  }

  function fillParams() {
    $("sw-interval").value = formatNum(sw.interval);
    $("sw-count-inf").classList.toggle("on", sw.countInfinite);
    $("sw-count-custom-btn").classList.toggle("on", !sw.countInfinite);
    $("sw-count-custom-wrap").classList.toggle("show", !sw.countInfinite);
    $("sw-count-num").value = String(sw.countCustom);
  }

  function commitInterval() {
    const input = $("sw-interval");
    const v = Number(String(input.value).trim());
    const bad = () => {
      flash($("sw-interval-mod"));
      input.value = formatNum(sw.interval);
      return false;
    };
    if (!Number.isFinite(v)) return bad();
    const rounded = Math.round(v * 10) / 10;
    if (rounded < 0.2 || rounded > 60) return bad();
    sw.interval = rounded;
    input.value = formatNum(rounded);
    return true;
  }

  function commitCount() {
    if (sw.countInfinite) return true;
    const input = $("sw-count-num");
    const n = Math.round(Number(String(input.value).trim()));
    if (!Number.isFinite(n) || n < 1 || n > 9999) {
      flash(input);
      input.value = String(sw.countCustom);
      return false;
    }
    sw.countCustom = n;
    sw.lastCustom = n;
    return true;
  }

  function clearSched() {
    sw.gen++;
    if (sw.timer) { clearTimeout(sw.timer); sw.timer = null; }
    if (sw.raf) { cancelAnimationFrame(sw.raf); sw.raf = 0; }
    if (sw.recTimer) { clearTimeout(sw.recTimer); sw.recTimer = null; }
    const finish = sw.animFinish;
    sw.animFinish = null;
    if (finish) finish(false);
    const wr = sw.waitResolve;
    sw.waitResolve = null;
    if (wr) wr();
  }

  function norm(cx, cy) {
    const st = $("sw-stage").getBoundingClientRect();
    const w = Math.max(1, sw.box.w);
    const h = Math.max(1, sw.box.h);
    return {
      nx: clamp((cx - st.left - sw.box.x) / w, 0, 1),
      ny: clamp((cy - st.top - sw.box.y) / h, 0, 1),
    };
  }

  function pathPixels(raw) {
    let n = 0;
    for (let i = 1; i < raw.length; i++) {
      n += Math.hypot((raw[i].nx - raw[i - 1].nx) * sw.box.w, (raw[i].ny - raw[i - 1].ny) * sw.box.h);
    }
    return n;
  }

  function pushRaw(e, force) {
    const p = norm(e.clientX, e.clientY);
    const prev = sw.raw[sw.raw.length - 1];
    if (!force && prev) {
      const dx = (p.nx - prev.nx) * sw.box.w;
      const dy = (p.ny - prev.ny) * sw.box.h;
      if (Math.hypot(dx, dy) < 1.5) return;
    }
    sw.raw.push({ nx: p.nx, ny: p.ny, t: performance.now() });
    setPoints("sw-poly-live", sw.raw);
  }

  function finishStroke() {
    if (!sw.drawing) return;
    sw.drawing = false;
    if (sw.recTimer) { clearTimeout(sw.recTimer); sw.recTimer = null; }
    const raw = sw.raw.slice();
    sw.raw = [];
    if (raw.length < 2 || pathPixels(raw) < 12) {
      sw.gesture = null;
      sw.phase = "idle";
      setPoints("sw-poly-base", []);
      setPoints("sw-poly-live", []);
      flash($("sw-glass"));
    } else {
      const t0 = raw[0].t;
      sw.gesture = {
        points: raw.map((p) => ({ nx: p.nx, ny: p.ny, t: Math.max(0, p.t - t0) })),
      };
      sw.phase = "ready";
      setPoints("sw-poly-base", sw.gesture.points);
      setPoints("sw-poly-live", []);
      fillParams();
    }
    sync();
    updateAccept();
  }

  function armRecording() {
    clearSched();
    sw.hintOn = false;
    sw.gesture = null;
    sw.raw = [];
    sw.drawing = false;
    sw.stoppedHard = false;
    sw.phase = "recording";
    sw.moveArmed = false;
    sw.menuOpen = false;
    setPoints("sw-poly-base", []);
    setPoints("sw-poly-live", []);
    hideFinger();
    sync();
  }

  function pointAt(pts, t) {
    if (!pts.length) return { nx: 0, ny: 0 };
    if (t <= pts[0].t) return pts[0];
    for (let i = 1; i < pts.length; i++) {
      if (t <= pts[i].t) {
        const a = pts[i - 1];
        const b = pts[i];
        const u = (t - a.t) / Math.max(1, b.t - a.t);
        return { nx: a.nx + (b.nx - a.nx) * u, ny: a.ny + (b.ny - a.ny) * u };
      }
    }
    return pts[pts.length - 1];
  }

  function partial(pts, t) {
    const out = [];
    for (let i = 0; i < pts.length; i++) {
      if (pts[i].t <= t) out.push(pts[i]);
      else break;
    }
    const tip = pointAt(pts, t);
    const last = out[out.length - 1];
    if (!last || Math.abs(last.nx - tip.nx) > 0.0001 || Math.abs(last.ny - tip.ny) > 0.0001) out.push(tip);
    if (!out.length) out.push(tip);
    return out;
  }

  function animateGesture(gen) {
    return new Promise((resolve) => {
      const pts = sw.gesture && sw.gesture.points;
      if (!pts || pts.length < 2) { resolve(false); return; }
      let settled = false;
      const finish = (v) => {
        if (settled) return;
        settled = true;
        if (sw.animFinish === finish) sw.animFinish = null;
        resolve(v);
      };
      sw.animFinish = finish;
      const dur = Math.max(16, pts[pts.length - 1].t);
      const t0 = performance.now();
      const step = (now) => {
        if (settled) return;
        if (gen !== sw.gen || sw.phase !== "playing" || sw.stoppedHard) { finish(false); return; }
        const t = Math.min(dur, now - t0);
        setPoints("sw-poly-base", pts);
        setPoints("sw-poly-live", partial(pts, t));
        placeFinger(pointAt(pts, t).nx, pointAt(pts, t).ny);
        if (t >= dur) { finish(true); return; }
        sw.raf = requestAnimationFrame(step);
      };
      sw.raf = requestAnimationFrame(step);
    });
  }

  function wait(ms, gen) {
    return new Promise((resolve) => {
      let settled = false;
      const done = (v) => {
        if (settled) return;
        settled = true;
        if (sw.timer) { clearTimeout(sw.timer); sw.timer = null; }
        sw.waitResolve = null;
        resolve(v);
      };
      sw.waitResolve = () => done(false);
      sw.timer = setTimeout(() => {
        done(gen === sw.gen && sw.phase === "playing" && !sw.stoppedHard);
      }, ms);
    });
  }

  async function runLoop(gen) {
    while (gen === sw.gen && sw.phase === "playing" && !sw.stoppedHard) {
      const ok = await animateGesture(gen);
      if (!ok || gen !== sw.gen || sw.phase !== "playing" || sw.stoppedHard) return;
      sw.rounds++;
      setPoints("sw-poly-base", sw.gesture.points);
      setPoints("sw-poly-live", []);
      hideFinger();
      const limit = sw.countInfinite ? Infinity : sw.countCustom;
      if (sw.rounds >= limit) {
        sw.phase = "ready";
        sw.probe.stopArmed = true;
        fillParams();
        sync();
        updateAccept();
        return;
      }
      const cont = await wait(Math.max(0, Math.round(sw.interval * 1000)), gen);
      if (!cont || gen !== sw.gen || sw.phase !== "playing" || sw.stoppedHard) return;
    }
  }

  function startPlayback() {
    if (sw.phase !== "ready" || !sw.gesture || sw.gesture.points.length < 2) return;
    if (!commitInterval() || !commitCount()) return;
    clearSched();
    const gen = sw.gen;
    sw.phase = "playing";
    sw.stoppedHard = false;
    sw.rounds = 0;
    sw.plays++;
    sw.probe.stopArmed = false;
    sw.probe.drewAfterStop = false;
    sw.menuOpen = false;
    sw.moveArmed = false;
    hideFinger();
    sync();
    updateAccept();
    runLoop(gen);
  }

  function pausePlayback() {
    const wasRec = sw.phase === "recording";
    const wasPlay = sw.phase === "playing";
    sw.drawing = false;
    sw.raw = [];
    clearSched();
    hideFinger();
    sw.menuOpen = false;
    sw.moveArmed = false;
    if (wasRec) {
      sw.gesture = null;
      sw.phase = "idle";
      setPoints("sw-poly-base", []);
      setPoints("sw-poly-live", []);
    } else if (sw.gesture) {
      sw.phase = "ready";
      setPoints("sw-poly-base", sw.gesture.points);
      setPoints("sw-poly-live", []);
      fillParams();
    } else {
      sw.phase = "idle";
    }
    if (wasRec || wasPlay) sw.probe.stopArmed = true;
    sync();
    updateAccept();
  }

  function emergency() {
    const wasRec = sw.phase === "recording";
    const wasPlay = sw.phase === "playing";
    sw.stoppedHard = true;
    sw.drawing = false;
    sw.raw = [];
    clearSched();
    hideFinger();
    sw.menuOpen = false;
    sw.moveArmed = false;
    if (wasRec) sw.gesture = null;
    if (sw.gesture && sw.gesture.points.length > 1) {
      sw.phase = "ready";
      setPoints("sw-poly-base", sw.gesture.points);
      setPoints("sw-poly-live", []);
      fillParams();
    } else {
      sw.gesture = null;
      sw.phase = "idle";
      setPoints("sw-poly-base", []);
      setPoints("sw-poly-live", []);
    }
    if (wasRec || wasPlay) sw.probe.stopArmed = true;
    sync();
    updateAccept();
  }

  function teardown() {
    sw.drawing = false;
    sw.raw = [];
    clearSched();
    sw.moveArmed = false;
    sw.menuOpen = false;
    sw.on = false;
    sw.phase = "idle";
    sw.gesture = null;
    hideFinger();
    setPoints("sw-poly-base", []);
    setPoints("sw-poly-live", []);
    const root = $("swipe-work");
    if (root) root.classList.remove("active");
    const ch = $("sw-chrome");
    if (ch) ch.classList.remove("visible");
    const n = $("sw-notif");
    if (n) n.classList.remove("visible");
    sync();
  }

  function showProductHome() {
    $("home").classList.remove("hidden");
    const settings = $("settings");
    if (settings) settings.classList.add("hidden");
    $("work").classList.remove("active");
    $("chrome").classList.remove("visible");
    $("notif").classList.remove("visible");
  }

  function leave() {
    sw.probe.stopArmed = true;
    teardown();
    showProductHome();
  }

  function hide() {
    if (!$("swipe-work")) return;
    teardown();
  }

  function rerecord() {
    if (sw.phase === "playing" || sw.phase === "recording") return;
    clearSched();
    sw.gesture = null;
    sw.phase = "idle";
    sw.hintOn = false;
    sw.menuOpen = false;
    setPoints("sw-poly-base", []);
    setPoints("sw-poly-live", []);
    hideFinger();
    sync();
  }

  function openMenu(clientX, clientY) {
    sw.menuOpen = true;
    sync();
    const menu = $("sw-menu");
    const st = $("sw-stage").getBoundingClientRect();
    const mw = menu.offsetWidth || 220;
    const mh = menu.offsetHeight || 80;
    const m = stageSize();
    let x = clientX - st.left - mw / 2;
    let y = clientY - st.top - mh - 18;
    if (y < 8) y = (clientY - st.top) + 18;
    x = clamp(x, 8, Math.max(8, m.w - mw - 8));
    y = clamp(y, 8, Math.max(8, m.h - mh - 8));
    menu.style.left = x + "px";
    menu.style.top = y + "px";
  }

  function applyResize(kind, b, dx, dy) {
    const m = stageSize();
    const maxW = Math.max(MIN_BOX, m.w - MARGIN * 2);
    const maxH = Math.max(MIN_BOX, m.h - MARGIN * 2);
    let L = b.x;
    let T = b.y;
    let w = b.w;
    let h = b.h;
    const west = kind === "w" || kind === "nw" || kind === "sw";
    const east = kind === "e" || kind === "ne" || kind === "se";
    const north = kind === "n" || kind === "nw" || kind === "ne";
    const south = kind === "s" || kind === "sw" || kind === "se";
    if (east) w = clamp(b.w + dx, MIN_BOX, maxW);
    if (west) {
      w = clamp(b.w - dx, MIN_BOX, maxW);
      L = b.x + b.w - w;
    }
    if (south) h = clamp(b.h + dy, MIN_BOX, maxH);
    if (north) {
      h = clamp(b.h - dy, MIN_BOX, maxH);
      T = b.y + b.h - h;
    }
    if (L < MARGIN) L = MARGIN;
    if (T < MARGIN) T = MARGIN;
    if (L + w > m.w - MARGIN) {
      if (west) L = m.w - MARGIN - w;
      else w = Math.max(MIN_BOX, m.w - MARGIN - L);
    }
    if (T + h > m.h - MARGIN) {
      if (north) T = m.h - MARGIN - h;
      else h = Math.max(MIN_BOX, m.h - MARGIN - T);
    }
    if (L < MARGIN) L = MARGIN;
    if (T < MARGIN) T = MARGIN;
    sw.box = { x: L, y: T, w: w, h: h };
    layout();
  }

  function bindHandle(el, kind) {
    let mode = "none";
    let sx = 0;
    let sy = 0;
    let box0 = null;
    let timer = 0;
    const clearT = () => { if (timer) { clearTimeout(timer); timer = 0; } };
    const endPressVisual = () => $("sw-glass").classList.remove("pressing");

    el.addEventListener("pointerdown", (e) => {
      if (!primary(e)) return;
      if (!sw.on || sw.menuOpen || sw.moveArmed || sw.phase === "recording") return;
      e.preventDefault();
      e.stopPropagation();
      el.setPointerCapture(e.pointerId);
      mode = "pending";
      sx = e.clientX;
      sy = e.clientY;
      box0 = { x: sw.box.x, y: sw.box.y, w: sw.box.w, h: sw.box.h };
      $("sw-glass").classList.add("pressing");
      clearT();
      timer = setTimeout(() => {
        timer = 0;
        if (mode !== "pending") return;
        mode = "long";
        endPressVisual();
        openMenu(sx, sy);
        sw.probe.didLong = true;
        updateAccept();
      }, LONG_MS);
    });

    el.addEventListener("pointermove", (e) => {
      if (mode !== "pending" && mode !== "resize") return;
      const dx = e.clientX - sx;
      const dy = e.clientY - sy;
      if (mode === "pending" && Math.hypot(dx, dy) > EDGE_SLOP) {
        clearT();
        endPressVisual();
        if (kind === "face" || sw.phase === "playing") {
          mode = "blocked";
          return;
        }
        mode = "resize";
        sw.probe.didResize = true;
      }
      if (mode === "resize") applyResize(kind, box0, e.clientX - sx, e.clientY - sy);
    });

    const finish = () => {
      clearT();
      endPressVisual();
      mode = "none";
      updateAccept();
    };
    el.addEventListener("pointerup", finish);
    el.addEventListener("pointercancel", finish);
  }

  function moveBoxBy(box0, dx, dy) {
    const m = stageSize();
    sw.box.x = clamp(box0.x + dx, MARGIN, Math.max(MARGIN, m.w - box0.w - MARGIN));
    sw.box.y = clamp(box0.y + dy, MARGIN, Math.max(MARGIN, m.h - box0.h - MARGIN));
    sw.box.w = box0.w;
    sw.box.h = box0.h;
    layout();
  }

  function bindHold() {
    const hold = $("sw-hold");
    let mode = "none";
    let sx = 0;
    let sy = 0;
    let box0 = null;
    hold.addEventListener("pointerdown", (e) => {
      if (!primary(e)) return;
      if (!sw.on || sw.menuOpen || sw.moveArmed) return;
      if (sw.phase !== "ready" && sw.phase !== "playing") return;
      e.preventDefault();
      e.stopPropagation();
      hold.setPointerCapture(e.pointerId);
      mode = "pending";
      sx = e.clientX;
      sy = e.clientY;
      box0 = { x: sw.box.x, y: sw.box.y, w: sw.box.w, h: sw.box.h };
    });
    hold.addEventListener("pointermove", (e) => {
      if (mode === "none" || mode === "blocked") return;
      const dx = e.clientX - sx;
      const dy = e.clientY - sy;
      if (mode === "pending" && Math.hypot(dx, dy) > EDGE_SLOP) {
        if (sw.phase !== "ready") {
          mode = "blocked";
          return;
        }
        mode = "drag";
      }
      if (mode === "drag") moveBoxBy(box0, e.clientX - sx, e.clientY - sy);
    });
    const end = () => {
      const was = mode;
      mode = "none";
      if (was === "drag") {
        sw.freeDrags++;
        updateAccept();
      }
    };
    hold.addEventListener("pointerup", end);
    hold.addEventListener("pointercancel", end);
  }

  function bindGrab() {
    const grab = $("sw-grab");
    let dragging = false;
    let sx = 0;
    let sy = 0;
    let box0 = null;
    grab.addEventListener("pointerdown", (e) => {
      if (!sw.moveArmed || !primary(e)) return;
      e.preventDefault();
      grab.setPointerCapture(e.pointerId);
      dragging = true;
      sx = e.clientX;
      sy = e.clientY;
      box0 = { x: sw.box.x, y: sw.box.y, w: sw.box.w, h: sw.box.h };
    });
    grab.addEventListener("pointermove", (e) => {
      if (!dragging) return;
      moveBoxBy(box0, e.clientX - sx, e.clientY - sy);
    });
    const end = () => {
      if (!dragging) return;
      dragging = false;
      sw.moveArmed = false;
      sw.moveCount++;
      sw.probe.didMove = true;
      sync();
      updateAccept();
    };
    grab.addEventListener("pointerup", end);
    grab.addEventListener("pointercancel", end);
  }

  function bindCapture() {
    const cap = $("sw-capture");
    cap.addEventListener("pointerdown", (e) => {
      if (sw.phase !== "recording" || sw.drawing || !primary(e)) return;
      e.preventDefault();
      cap.setPointerCapture(e.pointerId);
      sw.drawing = true;
      sw.raw = [];
      pushRaw(e, true);
      if (sw.recTimer) clearTimeout(sw.recTimer);
      sw.recTimer = setTimeout(() => finishStroke(), REC_MAX_MS);
    });
    cap.addEventListener("pointermove", (e) => {
      if (!sw.drawing) return;
      pushRaw(e, false);
    });
    cap.addEventListener("pointerup", (e) => {
      if (!sw.drawing) return;
      pushRaw(e, true);
      finishStroke();
    });
    cap.addEventListener("pointercancel", () => {
      if (!sw.drawing) return;
      finishStroke();
    });
  }

  function bindPress(id, fn) {
    const el = $(id);
    el.addEventListener("click", (e) => {
      e.preventDefault();
      e.stopPropagation();
      fn();
    });
  }

  function setBadge(el, status) {
    if (!el) return;
    if (el.dataset.lock === "pass" && status === "unk") return;
    if (el.dataset.lock === "fail" && status !== "fail") return;
    if (status === "pass" || status === "fail") el.dataset.lock = status;
    el.className = "badge " + status;
    el.textContent = status === "pass" ? "OK" : status === "fail" ? "NG" : "…";
  }

  function probeHit() {
    if (!sw.on || sw.phase === "recording" || sw.menuOpen || sw.moveArmed) return;
    const st = $("sw-stage").getBoundingClientRect();
    if (st.width < 40 || st.height < 40 || sw.box.w < 40) return;
    const under = (el) => !!(el && el.closest && el.closest("#sw-fake"));
    const center = document.elementFromPoint(st.left + sw.box.x + sw.box.w / 2, st.top + sw.box.y + sw.box.h / 2);
    const outside = document.elementFromPoint(st.left + 10, st.top + 10);
    sw.probe.centerPass = under(center);
    sw.probe.outPass = under(outside);
  }

  function updateAccept() {
    const a1 = $("sw-a1");
    if (!a1) return;
    probeHit();
    if (sw.probe.outPass || sw.probe.underOut > 0) setBadge(a1, "pass");
    else setBadge(a1, "unk");
    const idleLike = sw.phase === "idle" || sw.phase === "ready";
    if (sw.wholeBoxLong && idleLike && !sw.moveArmed && !sw.menuOpen && sw.probe.centerPass) setBadge($("sw-a2"), "fail");
    else if (!sw.wholeBoxLong && (sw.probe.centerPass || sw.probe.underIn > 0)) setBadge($("sw-a2"), "pass");
    else setBadge($("sw-a2"), "unk");
    if (sw.probe.unsafePlay) setBadge($("sw-a3"), "fail");
    else if (sw.probe.didResize || sw.probe.didLong || sw.probe.didMove) setBadge($("sw-a3"), "pass");
    else setBadge($("sw-a3"), "unk");
    if (sw.probe.drewAfterStop) setBadge($("sw-a4"), "fail");
    else if (sw.probe.stopArmed) setBadge($("sw-a4"), "pass");
    else setBadge($("sw-a4"), "unk");
  }

  function resetBadges() {
    ["sw-a1", "sw-a2", "sw-a3", "sw-a4"].forEach((id) => {
      const el = $(id);
      if (!el) return;
      el.dataset.lock = "";
      el.className = "badge unk";
      el.textContent = "…";
    });
  }

  function enter() {
    if (window.StandTapClick && window.StandTapClick.isOn()) window.StandTapClick.exitIfOn();
    clearSched();
    sw.on = true;
    sw.phase = "idle";
    sw.gesture = null;
    sw.raw = [];
    sw.drawing = false;
    sw.interval = 1;
    sw.countInfinite = true;
    sw.countCustom = sw.lastCustom || 10;
    sw.rounds = 0;
    sw.plays = 0;
    sw.moveCount = 0;
    sw.freeDrags = 0;
    sw.moveArmed = false;
    sw.menuOpen = false;
    sw.hintOn = true;
    sw.stoppedHard = false;
    sw.wholeBoxLong = $("sw-opt-long").value === "box";
    sw.probe = emptyProbe();
    setPoints("sw-poly-base", []);
    setPoints("sw-poly-live", []);
    hideFinger();
    resetBadges();
    $("home").classList.add("hidden");
    $("work").classList.remove("active");
    $("chrome").classList.remove("visible");
    $("notif").classList.remove("visible");
    $("swipe-work").classList.add("active");
    $("sw-chrome").classList.add("visible");
    $("sw-notif").classList.add("visible");
    layoutChrome();
    placeInitial();
    fillParams();
    sync();
    updateAccept();
  }

  function onResize() {
    if (!sw.on) return;
    layoutChrome();
    const m = stageSize();
    const maxW = Math.max(MIN_BOX, m.w - MARGIN * 2);
    const maxH = Math.max(MIN_BOX, m.h - MARGIN * 2);
    sw.box.w = clamp(sw.box.w, Math.min(MIN_BOX, maxW), maxW);
    sw.box.h = clamp(sw.box.h, Math.min(MIN_BOX, maxH), maxH);
    sw.box.x = clamp(sw.box.x, MARGIN, Math.max(MARGIN, m.w - sw.box.w - MARGIN));
    sw.box.y = clamp(sw.box.y, MARGIN, Math.max(MARGIN, m.h - sw.box.h - MARGIN));
    layout();
  }

  if (!$("sw-glass")) return;

  document.querySelectorAll("#sw-glass [data-handle]").forEach((el) => bindHandle(el, el.dataset.handle));
  bindHandle($("sw-face"), "face");
  bindHold();
  bindGrab();
  bindCapture();
  $("sw-glass").addEventListener("contextmenu", (e) => e.preventDefault());

  bindPress("sw-main", () => {
    if (sw.phase === "playing") pausePlayback();
    else if (sw.phase === "ready") startPlayback();
    else if (sw.phase === "idle") armRecording();
  });
  bindPress("sw-rerecord", rerecord);
  bindPress("sw-close", leave);
  bindPress("sw-m-cancel", leave);
  bindPress("sw-m-pause", pausePlayback);
  bindPress("sw-m-move", () => {
    sw.menuOpen = false;
    sw.moveArmed = true;
    sync();
  });
  bindPress("sw-n-pause", pausePlayback);
  bindPress("sw-n-close", leave);
  bindPress("sw-n-emergency", emergency);

  const shield = $("sw-shield");
  const eat = (e) => { e.preventDefault(); e.stopPropagation(); };
  shield.addEventListener("pointerdown", eat);
  shield.addEventListener("pointerup", eat);
  shield.addEventListener("click", (e) => {
    eat(e);
    sw.menuOpen = false;
    sync();
  });

  const interval = $("sw-interval");
  interval.addEventListener("blur", () => { if (sw.on) commitInterval(); });
  interval.addEventListener("keydown", (e) => {
    if (e.key === "Enter") { e.preventDefault(); interval.blur(); }
  });
  $("sw-count-inf").addEventListener("click", (e) => {
    e.stopPropagation();
    sw.countInfinite = true;
    fillParams();
  });
  $("sw-count-custom-btn").addEventListener("click", (e) => {
    e.stopPropagation();
    sw.countInfinite = false;
    sw.countCustom = sw.lastCustom || sw.countCustom;
    fillParams();
    $("sw-count-num").focus();
    $("sw-count-num").select();
  });
  const countInput = $("sw-count-num");
  countInput.addEventListener("blur", () => { if (sw.on) commitCount(); });
  countInput.addEventListener("keydown", (e) => {
    if (e.key === "Enter") { e.preventDefault(); countInput.blur(); }
  });

  $("sw-fake").addEventListener("click", (e) => {
    const btn = e.target.closest(".app-btn, .list-item");
    $("sw-fake").querySelectorAll(".app-btn.hit").forEach((b) => b.classList.remove("hit"));
    const name = btn ? (btn.dataset.name || "list") : "blank";
    if (btn && btn.classList.contains("app-btn")) btn.classList.add("hit");
    const st = $("sw-stage").getBoundingClientRect();
    const x = e.clientX - st.left;
    const y = e.clientY - st.top;
    const inside = x >= sw.box.x && x <= sw.box.x + sw.box.w && y >= sw.box.y && y <= sw.box.y + sw.box.h;
    if (inside) sw.probe.underIn++;
    else sw.probe.underOut++;
    $("sw-log").textContent = name + " (" + Math.round(x) + "," + Math.round(y) + ") · in " + sw.probe.underIn + " · out " + sw.probe.underOut;
    updateAccept();
  });

  $("sw-opt-long").addEventListener("change", () => {
    sw.wholeBoxLong = $("sw-opt-long").value === "box";
    sync();
    updateAccept();
  });

  window.addEventListener("resize", onResize);
  if (window.ResizeObserver) new ResizeObserver(() => { if (sw.on) layoutChrome(); }).observe($("sw-chrome"));

  $("sw-hint").textContent = hintText();
  sync();

  window.StandTapSwipe = {
    enter: enter,
    hide: hide,
    leave: leave,
    refreshHint: () => {
      const hint = $("sw-hint");
      if (hint) hint.textContent = hintText();
    },
    debug: () => ({
      on: sw.on,
      phase: sw.phase,
      box: { x: sw.box.x, y: sw.box.y, w: sw.box.w, h: sw.box.h },
      points: sw.gesture ? sw.gesture.points.length : 0,
      interval: sw.interval,
      countInfinite: sw.countInfinite,
      countCustom: sw.countCustom,
      moveArmed: sw.moveArmed,
      menuOpen: sw.menuOpen,
      whole: sw.wholeBoxLong,
      rounds: sw.rounds,
      plays: sw.plays,
      moveCount: sw.moveCount,
      freeDrags: sw.freeDrags,
      stoppedHard: sw.stoppedHard,
      hint: $("sw-hint").textContent,
    }),
  };
})();
