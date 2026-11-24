// Shared runtime of the showcase compositions. The composer opens a template as /templates/<name>.html?theme=light|dark.
//   <img data-shot="dashboard">                 the capture of the current theme (/captures/<theme>/<shot>.png)
//   <img data-shot="dashboard" data-theme="other">  the capture of the other theme
//   <img data-shot="dashboard-ar" data-theme="dark"> a fixed theme
//   <img data-brand="lockup-horizontal">        docs/brand/contextindex-<name>-<theme>.svg
//   <div data-zoom="dashboard:hero-search" data-zoom-scale="1.6" data-zoom-pad="10">  a magnified region of a capture
// A template may define window.compose(context) for its own layout work; body[data-ready] tells the composer to shoot.
const params = new URLSearchParams(location.search);
const theme = params.get("theme") === "dark" ? "dark" : "light";
const other = theme === "light" ? "dark" : "light";
document.documentElement.dataset.theme = theme;

const manifest = await fetch("/captures/manifest.json").then(r => r.json());

for (const img of document.querySelectorAll("img[data-shot]")) {
    const t = img.dataset.theme === "other" ? other : (img.dataset.theme || theme);
    img.src = `/captures/${t}/${img.dataset.shot}.png`;
}
for (const img of document.querySelectorAll("img[data-brand]")) {
    img.src = `/brand/contextindex-${img.dataset.brand}-${theme}.svg`;
    img.alt = "ContextIndex";
}

// Magnifiers: show the region `box` of capture `shot` (CSS pixels of the captured viewport) scaled by data-zoom-scale.
for (const el of document.querySelectorAll("[data-zoom]")) {
    const [shot, boxName] = el.dataset.zoom.split(":");
    const box = manifest[`${shot}:boxes`][boxName];
    const size = manifest[shot];
    const scale = parseFloat(el.dataset.zoomScale || "1.5");
    const pad = parseFloat(el.dataset.zoomPad || "8");
    const [x, y, w, h] = [box[0] - pad, box[1] - pad, box[2] + 2 * pad, box[3] + 2 * pad];
    el.style.width = `${w * scale}px`;
    el.style.height = `${h * scale}px`;
    el.style.backgroundImage = `url(/captures/${theme}/${shot}.png)`;
    el.style.backgroundSize = `${size.width * scale}px ${size.height * scale}px`;
    el.style.backgroundPosition = `${-x * scale}px ${-y * scale}px`;
}

const context = { theme, other, manifest };
if (typeof window.compose === "function") await window.compose(context);

await Promise.all([...document.images].map(i => i.complete ? i.decode().catch(() => {}) : new Promise(r => { i.onload = i.onerror = r; })));
await document.fonts.ready;
requestAnimationFrame(() => requestAnimationFrame(() => { document.body.dataset.ready = "true"; }));
