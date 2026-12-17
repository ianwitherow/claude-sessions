// Shared helpers for the demo pages. Each page builds its scene once, then
// window.render(t) sets everything from the time alone, so render.py can step
// through it frame by frame.

const W = 1280, H = 720;
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
const ease = x => (x < 0.5 ? 4 * x * x * x : 1 - Math.pow(-2 * x + 2, 3) / 2);
const prog = (t, start, dur) => clamp((t - start) / dur);
const lerp = (a, b, p) => a + (b - a) * p;
const esc = s => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
const $ = id => document.getElementById(id);

// Text typed so far: one character every 1/cps seconds from start.
function typed(text, t, start, cps = 12) {
  if (t < start) return "";
  return text.slice(0, Math.floor((t - start) * cps) + 1);
}
const typeTime = (text, cps = 12) => (text.length - 1) / cps;

// The latest [time, value] at or before t.
function latest(events, t, initial) {
  let v = initial;
  for (const [at, val] of events) if (at <= t) v = val;
  return v;
}
function latestAt(events, t) {
  let at = -Infinity;
  for (const [time] of events) if (time <= t) at = time;
  return at;
}

// Zoom keyframes: [start, duration, {s: scale, x, y: the point to centre}].
// Each one must finish before the next starts.
function zoomAt(keys, t) {
  let cur = { s: 1, x: W / 2, y: H / 2 };
  for (const [start, dur, to] of keys) {
    if (t < start) break;
    const p = ease(prog(t, start, dur));
    cur = { s: lerp(cur.s, to.s, p), x: lerp(cur.x, to.x, p), y: lerp(cur.y, to.y, p) };
  }
  return cur;
}
// How much of each zoom to apply: 0 turns zooming off, 1 is full strength.
// render.py --zoom overrides it.
window.ZOOM_AMOUNT = 0;

function applyZoom(el, z) {
  z = { s: 1 + (z.s - 1) * window.ZOOM_AMOUNT, x: z.x, y: z.y };
  const tx = clamp(W / 2 - z.x * z.s, W - W * z.s, 0);
  const ty = clamp(H / 2 - z.y * z.s, H - H * z.s, 0);
  el.style.transform = `translate(${tx}px, ${ty}px) scale(${z.s})`;
}

// Caption at the top: [time, text or null].
function renderCaption(el, events, t) {
  const text = latest(events, t, null);
  const age = t - latestAt(events, t);
  if (!text) { el.style.opacity = 0; return; }
  if (el.dataset.text !== text) { el.innerHTML = text; el.dataset.text = text; }
  el.style.opacity = ease(clamp(age / 0.35));
  el.style.transform = `translate(-50%, ${(1 - ease(clamp(age / 0.35))) * -6}px)`;
}

// Key presses shown at the bottom: [time, label].
function renderKeys(el, events, t) {
  let shown = null, age = 0;
  for (const [at, label] of events) if (at <= t && t - at < 0.9) { shown = label; age = t - at; }
  if (!shown) { el.style.opacity = 0; return; }
  if (el.dataset.text !== shown) {
    el.innerHTML = shown.split("+").map(k => `<span class="key">${k.trim()}</span>`).join('<span class="plus">+</span>');
    el.dataset.text = shown;
  }
  el.style.opacity = Math.min(clamp(age / 0.08), clamp((0.9 - age) / 0.25));
  el.style.transform = `scale(${1 + 0.06 * (1 - clamp(age / 0.12))})`;
}

// A glow that fades out after a window or tab is brought forward.
const glow = (events, t, dur = 1.3) => {
  const at = latestAt(events, t);
  return at === -Infinity ? 0 : 1 - ease(prog(t, at, dur));
};

// ---- terminal content

// A Claude Code screen: ["u", prompt], ["a", reply], ["dim", detail],
// ["done", "Worked for 2m"], ["busy", "Running tests… (48s)"].
function claudeScreen(items, t, { hint = "? for shortcuts", cursor = true } = {}) {
  const spin = "·✢✳✶✻✽"[Math.floor(t * 6) % 6];
  const out = items.map(([kind, text]) => {
    if (kind === "u") return `<div class="ln cc-u"><span class="cc-pr">❯</span> ${esc(text)}</div>`;
    if (kind === "a") return `<div class="ln cc-a">● ${esc(text)}</div>`;
    if (kind === "dim") return `<div class="ln cc-dim">  ${esc(text)}</div>`;
    if (kind === "done") return `<div class="ln cc-dim">✻ ${esc(text)}</div>`;
    if (kind === "busy") return `<div class="ln cc-busy"><span class="cc-spin">${spin}</span> ${esc(text)}</div>`;
    if (kind === "raw") return `<div class="ln">${text}</div>`;
    return "";
  });
  out.push(`<div class="cc-rule"></div><div class="ln"><span class="cc-pr">❯</span> ${cursor ? '<span class="cur"></span>' : ""}</div><div class="cc-rule"></div><div class="ln cc-dim">  ${esc(hint)}</div>`);
  return out.join("");
}

// The c picker, as claude-sessions draws it.
function pickerScreen(entries, sel, terms, footer) {
  const hl = (text, base) => {
    if (!terms.length) return esc(text);
    const re = new RegExp("(" + terms.map(x => x.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")).join("|") + ")", "gi");
    return text.split(re).map((part, i) => (i % 2 ? `<span class="c-hl">${esc(part)}</span>` : esc(part))).join("");
  };
  const rows = entries.map((e, i) => {
    const on = i === sel;
    const flags = (e.open ? ' <span class="c-green">● open</span>' : "") + (e.flag ? " " + e.flag : "");
    return `<div class="ln">${on ? '<span class="c-sel">›</span>' : " "}<span class="c-dim">${String(i + 1).padStart(2)}</span> ` +
      `<span class="${on ? "c-sel" : "c-b"}">${hl(e.title)}</span>${flags}</div>` +
      `<div class="ln">     <span class="${on ? "c-mag" : "c-dim"}">${esc(e.meta)}</span></div>` +
      `<div class="ln c-dim">     ${hl(e.snip)}</div>`;
  });
  return rows.join("") + `<div class="ln c-dim">  ↑↓ move · enter resume · 1-9 pick · esc cancel   ${esc(footer)}</div>`;
}
