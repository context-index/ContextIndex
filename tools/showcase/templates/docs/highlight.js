// Explainer-video highlights (highlight.html?key=<name>.<lang>.<theme>&style=aurora). The composed documentation picture without
// numbers (shot.html?marks=none) is seen through a camera; one element is emphasised by a combination of effects:
//   spotlight  everything else dims, a rounded cut-out keeps the element bright (the overlay technique of driver.js, drawn here so
//              that it follows the camera frame by frame)
//   ring       a ring draws itself around the element
//   pulse      rings expand from the element and fade, one after the other
//   glow       a soft, breathing glow around the element
//   cursor     a pointer moves to the element and clicks it (a press and a ripple)
//   zoom       the camera moves from the whole picture to the element
//   badge      the element's number (its place in the page's numbered list) pops in beside it
// window.setupHighlight(spec) prepares one highlight; window.renderAt(t) draws the frame at t seconds. Nothing depends on the wall
// clock, so the composer can step through the frames (Docs/DocsHighlights.cs).
const params = new URLSearchParams(location.search);
const key = params.get("key");
const style = params.get("style") || "aurora";
const [lang, theme] = key.split(".").slice(-2);
Object.assign(document.documentElement.dataset, { theme, style });
document.documentElement.lang = lang;

const W = 960, H = 540;
const SVG = "http://www.w3.org/2000/svg";
const frame = document.getElementById("frame");
const world = document.getElementById("world");
const fx = document.getElementById("fx");
fx.setAttribute("viewBox", `0 0 ${W} ${H}`);
fx.innerHTML = `<defs><filter id="blur" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="9"/></filter></defs>`;

world.src = `shot.html?key=${encodeURIComponent(key)}&style=${encodeURIComponent(style)}&marks=none&backdrop=none`;
await new Promise(resolve => world.addEventListener("load", resolve, { once: true }));
await new Promise(resolve => {
    const tick = () => world.contentDocument?.body?.dataset.ready === "true" ? resolve() : setTimeout(tick, 20);
    tick();
});
const layout = world.contentWindow.documentationLayout;
// The iframe is larger than the picture, so the window's shadows are not cut at the picture's edge.
const BLEED = 160;
world.contentDocument.body.style.padding = `${BLEED}px`;
Object.assign(world.style, { width: `${layout.width + 2 * BLEED}px`, height: `${layout.height + 2 * BLEED}px` });
await document.fonts.ready;

const accent = getComputedStyle(document.documentElement).getPropertyValue("--ring-line").trim() || "#0E8F7E";
let spec = null;

// ------------------------------------------------------------------ easing and geometry

const clamp01 = v => Math.max(0, Math.min(1, v));
const progress = (t, from, to) => clamp01((t - from) / (to - from));
const inOut = p => p < 0.5 ? 4 * p * p * p : 1 - Math.pow(-2 * p + 2, 3) / 2;
const outBack = p => { const c = 1.7; return p <= 0 ? 0 : 1 + (c + 1) * Math.pow(p - 1, 3) + c * Math.pow(p - 1, 2); };
const lerp = (a, b, p) => a + (b - a) * p;
const lerpRect = (a, b, p) => ({ x: lerp(a.x, b.x, p), y: lerp(a.y, b.y, p), w: lerp(a.w, b.w, p), h: lerp(a.h, b.h, p) });

function regionBox(name) {
    const b = layout.boxes[name];
    if (!b) throw new Error(`${key}: no region ${name}`);
    const c = layout.content;
    return { l: c.x + b[0] * c.s, t: c.y + b[1] * c.s, r: c.x + (b[0] + b[2]) * c.s, b: c.y + (b[1] + b[3]) * c.s };
}

// The camera: a 16:9 rectangle of the stage. "full" shows the picture (a tall page around the element), "close" the element with
// room around it, never closer than the capture's pixels allow (at most 1.3 device pixels per capture pixel at 2x).
function cameras(R) {
    const aspect = W / H, margin = 40;
    let fw = Math.max(layout.width + 2 * margin, (layout.height + 2 * margin) * aspect);
    if (layout.height > layout.width / aspect * 1.25) fw = layout.width + 2 * margin;
    const fh = fw / aspect;
    const cy = fh >= layout.height + 2 * margin ? layout.height / 2
        : Math.max(fh / 2 - margin, Math.min(layout.height + margin - fh / 2, (R.t + R.b) / 2));
    const full = { x: layout.width / 2 - fw / 2, y: cy - fh / 2, w: fw, h: fh };
    const kMax = 1.3 / layout.content.s;
    let zw = Math.max((R.r - R.l) * 1.8, R.r - R.l + 320, (R.b - R.t + 160) * aspect, W / kMax);
    zw = Math.min(zw, fw);
    const zh = zw / aspect;
    const zx = Math.max(-margin, Math.min(layout.width + margin - zw, (R.l + R.r) / 2 - zw / 2));
    const zy = zh >= layout.height + 2 * margin ? (R.t + R.b) / 2 - zh / 2
        : Math.max(-margin, Math.min(layout.height + margin - zh, (R.t + R.b) / 2 - zh / 2));
    return { full, close: { x: zx, y: zy, w: zw, h: zh } };
}

function el(tag, attrs, parent = fx) {
    const node = document.createElementNS(SVG, tag);
    for (const [k, v] of Object.entries(attrs)) node.setAttribute(k, v);
    parent.appendChild(node);
    return node;
}

function roundedRect(x, y, w, h, r) {
    r = Math.max(0, Math.min(r, w / 2, h / 2));
    return `M${x + r} ${y}H${x + w - r}A${r} ${r} 0 0 1 ${x + w} ${y + r}V${y + h - r}A${r} ${r} 0 0 1 ${x + w - r} ${y + h}` +
        `H${x + r}A${r} ${r} 0 0 1 ${x} ${y + h - r}V${y + r}A${r} ${r} 0 0 1 ${x + r} ${y}Z`;
}

// Where the number goes (stage coordinates), judged in the last camera: beside the element on the reading-start side, then on the
// other side, then above or below its start: the first place whose circle covers no text of the picture.
function badgePlace(s) {
    const cam = s.has("zoom") ? s.cams.close : s.cams.full;
    const k = W / cam.w, pad = s.pad / k, off = 24 / k, radius = 19 / k;
    const c = layout.content;
    const texts = (layout.texts || []).map(b => ({ l: c.x + b[0] * c.s, t: c.y + b[1] * c.s, r: c.x + (b[0] + b[2]) * c.s, b: c.y + (b[1] + b[3]) * c.s }));
    const R = s.R, line = Math.min(R.t + 22 / k, (R.t + R.b) / 2);
    const start = layout.rtl ? R.r + pad : R.l - pad, end = layout.rtl ? R.l - pad : R.r + pad, dir = layout.rtl ? 1 : -1;
    const candidates = [
        { x: start + dir * off, y: line }, { x: end - dir * off, y: line },
        { x: start - dir * radius, y: R.t - pad - off }, { x: end + dir * radius, y: R.t - pad - off },
        { x: start - dir * radius, y: R.b + pad + off },
    ];
    const free = p => p.x - radius > cam.x && p.x + radius < cam.x + cam.w && p.y - radius > cam.y && p.y + radius < cam.y + cam.h
        && !texts.some(t => Math.hypot(Math.max(t.l - p.x, 0, p.x - t.r), Math.max(t.t - p.y, 0, p.y - t.b)) < radius);
    return candidates.find(free) ?? { x: layout.rtl ? R.r + pad : R.l - pad, y: R.t - pad };
}

// ------------------------------------------------------------------ the highlight

window.setupHighlight = s => {
    spec = { pad: 8, radius: 12, ...s };
    spec.R = regionBox(spec.region);
    spec.cams = cameras(spec.R);
    spec.has = name => spec.effects.includes(name);
    spec.badgeAt = badgePlace(spec);
    // The element's number in the page's list, when it is one of the marked elements.
    const n = layout.marks.indexOf(spec.region);
    spec.number = spec.number ?? (n >= 0 ? n + 1 : null);
    frame.querySelectorAll(".hl-badge, .cursor, .caption").forEach(n => n.remove());
    if (spec.has("badge") && spec.number) {
        spec.badge = document.createElement("span");
        spec.badge.className = "hl-badge";
        spec.badge.textContent = String(spec.number);
        frame.appendChild(spec.badge);
    }
    if (spec.has("cursor")) {
        spec.cursor = document.createElement("div");
        spec.cursor.className = "cursor";
        spec.cursor.innerHTML = `<svg viewBox="0 0 26 32" width="26" height="32"><path d="M3 2 L3 25 L9 19.5 L13.2 29 L17.4 27.2 L13.3 17.9 L21.5 17.6 Z" fill="#fff" stroke="#0F1420" stroke-width="1.6" stroke-linejoin="round"/></svg>`;
        frame.appendChild(spec.cursor);
    }
    if (spec.caption) {
        spec.captionEl = document.createElement("div");
        spec.captionEl.className = "caption";
        spec.captionEl.dir = layout.rtl ? "rtl" : "ltr";
        spec.captionEl.textContent = spec.caption;
        frame.appendChild(spec.captionEl);
    }
    return { duration: spec.duration };
};

window.renderAt = t => {
    const s = spec;
    const T = s.timing ?? {};
    // Camera.
    const zoomP = s.has("zoom") ? inOut(progress(t, T.zoomFrom ?? 0.5, T.zoomTo ?? 1.7)) : 0;
    const cam = lerpRect(s.cams.full, s.cams.close, zoomP);
    const k = W / cam.w;
    world.style.transform = `translate(${-(cam.x + BLEED) * k}px, ${-(cam.y + BLEED) * k}px) scale(${k})`;
    const sx = x => (x - cam.x) * k, sy = y => (y - cam.y) * k;
    const box = { l: sx(s.R.l) - s.pad, t: sy(s.R.t) - s.pad, r: sx(s.R.r) + s.pad, b: sy(s.R.b) + s.pad };
    const bw = box.r - box.l, bh = box.b - box.t;
    const start = T.start ?? (s.has("zoom") ? 1.5 : 0.4);

    // Clear the effect layer (keep the filter definitions).
    [...fx.children].forEach(c => { if (c.tagName !== "defs") c.remove(); });

    if (s.has("spotlight")) {
        const p = inOut(progress(t, start - 0.1, start + 0.6));
        const dim = theme === "dark" ? 0.62 : 0.5;
        el("path", { d: `M0 0H${W}V${H}H0Z` + roundedRect(box.l, box.t, bw, bh, s.radius), "fill-rule": "evenodd",
            fill: theme === "dark" ? "#000" : "#0B1220", "fill-opacity": (p * dim).toFixed(3) });
    }
    if (s.has("glow")) {
        const p = progress(t, start, start + 0.6);
        const breathe = 0.65 + 0.35 * Math.sin((t - start) * Math.PI * 2 / 1.6);
        el("path", { d: roundedRect(box.l - 2, box.t - 2, bw + 4, bh + 4, s.radius + 2), fill: "none", stroke: accent,
            "stroke-width": 14, "stroke-opacity": (p * 0.55 * breathe).toFixed(3), filter: "url(#blur)" });
    }
    if (s.has("pulse")) {
        for (let i = 0; i < 4; i++) {
            const p = progress(t, start + i * 0.75, start + i * 0.75 + 1.2);
            if (p <= 0 || p >= 1) continue;
            const grow = 24 * (1 - Math.pow(1 - p, 2));
            el("path", { d: roundedRect(box.l - grow, box.t - grow, bw + 2 * grow, bh + 2 * grow, s.radius + grow), fill: "none",
                stroke: accent, "stroke-width": 2.5 * (1 - p) + 0.5, "stroke-opacity": (0.7 * (1 - p)).toFixed(3) });
        }
    }
    if (s.has("ring") || s.has("spotlight") || s.has("pulse") || s.has("glow")) {
        const p = inOut(progress(t, start, start + 0.55));
        if (p > 0) {
            const perimeter = 2 * (bw + bh);
            el("path", { d: roundedRect(box.l, box.t, bw, bh, s.radius), fill: "none", stroke: accent, "stroke-opacity": 0.22,
                "stroke-width": 7, "stroke-dasharray": `${perimeter * p} ${perimeter}` });
            el("path", { d: roundedRect(box.l, box.t, bw, bh, s.radius), fill: "none", stroke: accent, "stroke-width": 2,
                "stroke-linecap": "round", "stroke-dasharray": `${perimeter * p} ${perimeter}` });
        }
    }
    if (s.cursor) {
        // From the side of the frame to the element's click point, on a gentle arc; a press and a ripple at the click.
        const target = { x: sx(s.click ? s.R.l + s.click[0] * (s.R.r - s.R.l) : (s.R.l + s.R.r) / 2),
            y: sy(s.click ? s.R.t + s.click[1] * (s.R.b - s.R.t) : (s.R.t + s.R.b) / 2) };
        const from = { x: layout.rtl ? W * 0.12 : W * 0.86, y: H * 0.92 };
        const moveFrom = T.cursorFrom ?? Math.max(0.2, start - 1.0), moveTo = T.cursorTo ?? start + 0.2;
        const p = inOut(progress(t, moveFrom, moveTo));
        const x = lerp(from.x, target.x, p) + Math.sin(p * Math.PI) * 40 * (layout.rtl ? 1 : -1);
        const y = lerp(from.y, target.y, p) - Math.sin(p * Math.PI) * 30;
        const click = moveTo + 0.15;
        const press = t >= click && t < click + 0.16 ? 0.86 : 1;
        Object.assign(s.cursor.style, { left: `${x}px`, top: `${y}px`, transform: `scale(${press})`,
            opacity: String(progress(t, moveFrom - 0.25, moveFrom)) });
        const rp = progress(t, click, click + 0.65);
        if (rp > 0 && rp < 1) {
            el("circle", { cx: target.x, cy: target.y, r: 6 + 34 * (1 - Math.pow(1 - rp, 3)), fill: accent, "fill-opacity": (0.28 * (1 - rp)).toFixed(3) });
            el("circle", { cx: target.x, cy: target.y, r: 6 + 34 * (1 - Math.pow(1 - rp, 3)), fill: "none", stroke: accent,
                "stroke-width": 2, "stroke-opacity": (0.8 * (1 - rp)).toFixed(3) });
        }
        const flash = progress(t, click, click + 0.5);
        if (flash > 0 && flash < 1) el("path", { d: roundedRect(box.l, box.t, bw, bh, s.radius), fill: accent, "fill-opacity": (0.14 * (1 - flash)).toFixed(3) });
    }
    if (s.badge) {
        const p = outBack(progress(t, start + 0.35, start + 0.75));
        Object.assign(s.badge.style, { left: `${sx(s.badgeAt.x)}px`, top: `${sy(s.badgeAt.y)}px`, transform: `scale(${p})`, opacity: String(Math.min(1, p * 2)) });
    }
    if (s.captionEl) {
        const p = inOut(progress(t, start + 0.4, start + 0.9));
        Object.assign(s.captionEl.style, { opacity: String(p), transform: `translateX(-50%) translateY(${(1 - p) * 10}px)` });
    }
};

document.body.dataset.ready = "true";
