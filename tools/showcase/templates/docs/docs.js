import { placeMarkers, validateMarkers } from "./markers.js";

// Composition of one documentation screenshot (shot.html?key=<name>.<lang>.<theme>). The capture and its description come from
// /captures/manifest.json (Docs/DocsShots.cs): kind (page or detail), CSS size, region boxes, numbered marks and the boxes of every
// text run and control ("obstacles"). The composer screenshots #stage at 2x once body[data-ready] is set.
const key = new URLSearchParams(location.search).get("key");
const manifest = await fetch("/captures/manifest.json").then(r => r.json());
const shot = manifest[key];
if (!shot) throw new Error(`No capture ${key}`);
document.documentElement.dataset.theme = shot.theme;
document.documentElement.lang = shot.language;

// Layout constants (CSS pixels of the stage).
const PAGE_WIDTH = 1100;       // every page view has this width: one size for all window screenshots
const MAX_WIDTH = 1100;        // detail views are shown at the app's own size up to this width
const PAGE_MARGIN = 40;        // backdrop around the browser window
const DETAIL_MARGIN = 40;      // backdrop around a floated component
const BAR = 40;                // browser title bar

// Up to this many marks get a highlight ring each (and the light veil over the rest); more marks get numbered badges only: a ring
// around every field of a form or every line of a card would turn the screenshot into a stack of boxes.
const MAX_RINGS = 5;

const stage = document.getElementById("stage");
const src = `/captures/${shot.file}`;

let surfaceBox;   // detail views: the floated panel (covered by the veil of the annotation)
let content;      // where the capture is drawn: {x, y, s} (origin in the stage, scale of the capture)
let width, height;
const extra = []; // more obstacles in stage coordinates (the title bar's address field)

if (shot.kind === "page") {
    const inner = PAGE_WIDTH - 2 * PAGE_MARGIN;
    const s = inner / shot.width;
    const shown = shot.height * s;
    width = PAGE_WIDTH;
    height = shot.fade ? PAGE_MARGIN + BAR + shown : PAGE_MARGIN + BAR + shown + PAGE_MARGIN;
    const win = el("div", "window" + (shot.fade ? " cut" : ""), stage);
    Object.assign(win.style, { left: `${PAGE_MARGIN}px`, top: `${PAGE_MARGIN}px`, width: `${inner}px`, height: `${BAR + shown + (shot.fade ? 2 : 0)}px` });
    const bar = el("div", "browser-bar", win);
    bar.innerHTML = `<div class="browser-dots"><i></i><i></i><i></i></div>
        <div class="browser-url"><svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6"><rect x="3.5" y="7" width="9" height="6.5" rx="1.5"/><path d="M5.5 7V5a2.5 2.5 0 0 1 5 0v2"/></svg>
        <span>localhost<b>${escape(shot.url || "")}</b></span></div>
        <div class="browser-spacer"></div>`;
    bar.dir = "ltr";
    const img = el("img", "", win);
    img.src = src;
    Object.assign(img.style, { width: `${inner}px`, height: `${shown}px` });
    content = { x: PAGE_MARGIN, y: PAGE_MARGIN + BAR, s, w: inner, h: shown };
    if (shot.fade) el("div", "fade", stage);
    extra.push([PAGE_MARGIN, PAGE_MARGIN, inner, BAR]);
} else {
    // A component that is its own frame (pad 0) is floated as it is; a part of a larger surface gets a panel of that surface.
    const pad = shot.pad || 0;
    const s = Math.min(1, (MAX_WIDTH - 2 * DETAIL_MARGIN - 2 * pad) / shot.width);
    const w = shot.width * s, h = shot.height * s;
    // A focused crop of a tall component runs off the stage at its cut edges, which fade into the backdrop.
    const top = shot.fadeTop ? 0 : DETAIL_MARGIN;
    const bottom = shot.fadeBottom ? 0 : DETAIL_MARGIN;
    const panelTop = shot.fadeTop ? -24 : top;
    width = w + 2 * pad + 2 * DETAIL_MARGIN;
    height = top + h + 2 * pad + bottom - (shot.fadeTop ? pad : 0) - (shot.fadeBottom ? pad : 0);
    const imgTop = top + (shot.fadeTop ? 0 : pad);
    const piece = el("div", "piece" + (pad > 0 ? " padded" : ""), stage);
    const radius = pad > 0 ? 16 : Math.max(4, shot.radius * s);
    Object.assign(piece.style, {
        left: `${DETAIL_MARGIN}px`, top: `${panelTop}px`, width: `${w + 2 * pad}px`,
        height: `${(imgTop - panelTop) + h + (shot.fadeBottom ? 24 : pad)}px`, borderRadius: `${radius}px`,
        background: pad > 0 ? shot.surface : "transparent",
    });
    const img = el("img", "", piece);
    img.src = src;
    Object.assign(img.style, { position: "absolute", left: `${pad}px`, top: `${imgTop - panelTop}px`, width: `${w}px`, height: `${h}px`,
        borderRadius: pad > 0 ? "0" : `${radius}px` });
    content = { x: DETAIL_MARGIN + pad, y: imgTop, s, w, h };
    // The part of the stage the veil of the annotation covers: the panel (clipped to the stage).
    surfaceBox = { l: DETAIL_MARGIN, t: Math.max(0, panelTop), r: DETAIL_MARGIN + w + 2 * pad, b: Math.min(height, imgTop + h + (shot.fadeBottom ? 0 : pad)), radius };
    if (shot.fadeTop) el("div", "fade top", stage);
    if (shot.fadeBottom) el("div", "fade", stage);
}
width = Math.round(width);
height = Math.round(height);
Object.assign(stage.style, { width: `${width}px`, height: `${height}px` });

try {
    annotate();
} catch (error) {
    document.body.dataset.error = error.message;
    throw error;
}

await Promise.all([...document.images].map(i => i.complete ? i.decode().catch(() => {}) : new Promise(r => { i.onload = i.onerror = r; })));
await document.fonts.ready;
document.body.dataset.width = width;
document.body.dataset.height = height;
requestAnimationFrame(() => requestAnimationFrame(() => { document.body.dataset.ready = "true"; }));

// ------------------------------------------------------------------ annotation

function annotate() {
    const marks = shot.marks || [];
    const stageBox = { l: 0, t: 0, r: width, b: height };
    const problems = [];
    let check = () => [];
    // Called by the composer before the image is written: the planned placement's problems and those of the rendered badges.
    // Every message names the image, the marker and its region.
    window.validateDocumentationMarkers = () => ({
        count: stage.querySelectorAll(".badge").length,
        problems: problems.concat(check()).map(p => p.replace(/: marker (\d+):/, (_, n) => `: marker ${n} (region ${marks[n - 1]}):`)),
    });
    if (marks.length === 0) return;
    const toStage = b => ({ l: content.x + b[0] * content.s, t: content.y + b[1] * content.s, r: content.x + (b[0] + b[2]) * content.s, b: content.y + (b[1] + b[3]) * content.s });
    const regions = marks.map((m, i) => {
        const box = shot.boxes?.[m];
        if (!Array.isArray(box) || box.length !== 4) throw new Error(`${key}: marker ${i + 1}: missing element box (${m})`);
        return toStage(box);
    });
    const obstacles = shot.obstacles.map(toStage).concat(extra.map(b => ({ l: b[0], t: b[1], r: b[0] + b[2], b: b[1] + b[3] })));
    const view = surfaceBox ?? { l: content.x, t: content.y, r: content.x + content.w, b: content.y + content.h };

    // What a region visibly holds: its text and controls (its own padding and row lines are not content). Rings keep their distance
    // from this, not from the element's box.
    const framed = new Set(shot.framed || []);
    const contents = regions.map((r, i) => {
        // A tile, a callout, a field or a button: its own frame is what the reader sees.
        if (framed.has(marks[i])) return r;
        const inside = obstacles.filter(o => intersects(o, r, 0.5)).map(o => clip(o, r));
        if (inside.length === 0) return r;
        return { l: Math.min(...inside.map(o => o.l)), t: Math.min(...inside.map(o => o.t)), r: Math.max(...inside.map(o => o.r)), b: Math.max(...inside.map(o => o.b)) };
    });

    const ringed = marks.length <= MAX_RINGS;
    let rings = [];
    if (ringed) {
        // Rings: 10 px off the content; where other content is closer, half the gap (at least 4 px, so neighbouring rings never meet).
        rings = contents.map((c, i) => {
            // On a frame of its own the ring traces that frame (its padding keeps the ring off the text).
            if (framed.has(marks[i])) {
                const ring = { l: c.l - 1.5, t: c.t - 1.5, r: c.r + 1.5, b: c.b + 1.5, framed: true };
                if (shot.fade) ring.b = Math.min(ring.b, height + 40);
                return ring;
            }
            const others = obstacles.filter(o => !intersects(o, regions[i], 0.5)).concat(contents.filter((_, j) => j !== i));
            const gap = side => {
                let d = Infinity;
                for (const o of others) {
                    if (side === "l" && o.r <= c.l + 0.5 && o.b > c.t - 10 && o.t < c.b + 10) d = Math.min(d, c.l - o.r);
                    if (side === "r" && o.l >= c.r - 0.5 && o.b > c.t - 10 && o.t < c.b + 10) d = Math.min(d, o.l - c.r);
                    if (side === "t" && o.b <= c.t + 0.5 && o.r > c.l - 10 && o.l < c.r + 10) d = Math.min(d, c.t - o.b);
                    if (side === "b" && o.t >= c.b - 0.5 && o.r > c.l - 10 && o.l < c.r + 10) d = Math.min(d, o.t - c.b);
                }
                return d >= 26 ? 10 : Math.max(4, Math.min(10, Math.floor((d - 6) / 2)));
            };
            const ring = { l: c.l - gap("l"), t: c.t - gap("t"), r: c.r + gap("r"), b: c.b + gap("b") };
            // Rings stay inside the picture: not on a card's own border or the window's edge (but always outside the content).
            const inset = 6;
            ring.l = Math.min(c.l - 3, Math.max(ring.l, view.l + inset));
            ring.r = Math.max(c.r + 3, Math.min(ring.r, view.r - inset));
            if (!shot.fadeTop) ring.t = Math.min(c.t - 3, Math.max(ring.t, view.t + inset));
            if (!shot.fade && !shot.fadeBottom) ring.b = Math.max(c.b + 3, Math.min(ring.b, view.b - inset));
            // A region running out of a faded view ends below the stage.
            if (shot.fade) ring.b = Math.min(ring.b, height + 40);
            return ring;
        });

        // A light veil over the rest of the screenshot keeps the eye on the marked parts; the marked parts stay untouched.
        const veil = document.createElementNS("http://www.w3.org/2000/svg", "svg");
        veil.setAttribute("class", "veil");
        Object.assign(veil.style, { left: `${view.l}px`, top: `${view.t}px`, width: `${view.r - view.l}px`, height: `${view.b - view.t}px` });
        veil.setAttribute("viewBox", `0 0 ${view.r - view.l} ${view.b - view.t}`);
        let d = `M0 0H${view.r - view.l}V${view.b - view.t}H0Z`;
        for (const g of rings) d += roundedRect(g.l - view.l, g.t - view.t, g.r - g.l, g.b - g.t, radiusOf(g));
        veil.innerHTML = `<path fill-rule="evenodd" fill="var(--veil)" d="${d}"/>`;
        if (surfaceBox) veil.style.borderRadius = `${surfaceBox.radius}px`;
        stage.appendChild(veil);

        for (const g of rings) {
            const ring = el("div", "ring", stage);
            Object.assign(ring.style, { left: `${g.l}px`, top: `${g.t}px`, width: `${g.r - g.l}px`, height: `${g.b - g.t}px`, borderRadius: `${radiusOf(g)}px` });
        }
    }

    // The text runs and controls of every marked element, and its first line: a button, a field or a chip by its own middle,
    // anything else by its first line of text (its horizontal extent is where a badge after it starts).
    const pieces = regions.map((r, i) => {
        const inside = obstacles.filter(o => intersects(o, r, 0.5)).map(o => clip(o, r));
        return inside.length ? inside : [contents[i]];
    });
    // The text inside every marked element: once a badge may cover a control's empty part, only text says what it belongs to.
    const texts = (shot.texts ?? shot.obstacles.filter(o => o[3] <= 44)).map(toStage);
    const textPieces = regions.map(r => texts.filter(o => intersects(o, r, 0.5)).map(o => clip(o, r)));
    const firstLines = regions.map((r, i) => {
        if (framed.has(marks[i]) && r.b - r.t <= 56) return { y: (r.t + r.b) / 2, l: r.l, r: r.r };
        const inside = obstacles.filter(o => intersects(o, r, 0.5) && o.b - o.t < 56);
        if (inside.length === 0) return { y: (r.t + Math.min(r.b, r.t + 40)) / 2, l: contents[i].l, r: contents[i].r };
        const top = Math.min(...inside.map(o => o.t));
        const line = inside.filter(o => o.t < top + 8);
        return { y: (Math.min(...line.map(o => o.t)) + Math.max(...line.map(o => o.b))) / 2,
            l: Math.min(...line.map(o => o.l)), r: Math.max(...line.map(o => o.r)) };
    });
    const placement = placeMarkers({
        image: key, rtl: shot.rtl, regions, targets: contents.map((c, i) => ringed ? rings[i] : c), lines: firstLines.map(f => f.y),
        spans: firstLines, contents, pieces, textPieces, obstacles, texts, rings,
        view, stage: stageBox, cropWidth: content.w,
    });
    problems.push(...placement.problems);
    placement.points.forEach((point, i) => {
        if (!point) return;
        const badge = el("span", "badge", stage);
        badge.textContent = String(i + 1);
        badge.dataset.mark = String(i);
        Object.assign(badge.style, { left: `${point.x}px`, top: `${point.y}px` });
    });

    check = () => {
        const origin = stage.getBoundingClientRect();
        const local = r => ({ l: r.left - origin.left, t: r.top - origin.top, r: r.right - origin.left, b: r.bottom - origin.top });
        const own = [];
        const walker = document.createTreeWalker(stage, NodeFilter.SHOW_TEXT);
        const range = document.createRange();
        while (walker.nextNode()) {
            const node = walker.currentNode;
            if (!node.textContent.trim() || node.parentElement?.closest(".badge")) continue;
            range.selectNodeContents(node);
            for (const r of range.getClientRects()) if (r.width > 0 && r.height > 0) own.push(local(r));
        }
        const badges = [...stage.querySelectorAll(".badge")];
        const markers = badges.map(badge => {
            const box = local(badge.getBoundingClientRect());
            return { x: (box.l + box.r) / 2, y: (box.t + box.b) / 2, radius: Math.max(box.r - box.l, box.b - box.t) / 2 };
        });
        // A badge that could not be placed is already a problem; check the others against their own elements.
        const placedRegions = badges.map(b => regions[Number(b.dataset.mark)]);
        const placedPieces = badges.map(b => textPieces[Number(b.dataset.mark)]);
        return validateMarkers({ image: key, rtl: shot.rtl, regions: placedRegions, pieces: placedPieces, markers, texts: texts.concat(own), stage: stageBox })
            .map(p => p.replace(/marker (\d+):/, (_, n) => `marker ${Number(badges[Number(n) - 1].dataset.mark) + 1}:`));
    };
}

function clip(a, b) { return { l: Math.max(a.l, b.l), t: Math.max(a.t, b.t), r: Math.min(a.r, b.r), b: Math.min(a.b, b.b) }; }

function radiusOf(g) { return Math.min(g.framed ? 10 : 12, (g.b - g.t) / 2, (g.r - g.l) / 2); }

function roundedRect(x, y, w, h, r) {
    return `M${x + r} ${y}H${x + w - r}A${r} ${r} 0 0 1 ${x + w} ${y + r}V${y + h - r}A${r} ${r} 0 0 1 ${x + w - r} ${y + h}` +
        `H${x + r}A${r} ${r} 0 0 1 ${x} ${y + h - r}V${y + r}A${r} ${r} 0 0 1 ${x + r} ${y}Z`;
}

function intersects(a, b, inset) { return a.l < b.r - inset && a.r > b.l + inset && a.t < b.b - inset && a.b > b.t + inset; }

function el(tag, className, parent) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    parent.appendChild(node);
    return node;
}

function escape(text) { return text.replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]); }
