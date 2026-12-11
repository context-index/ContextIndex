// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// Graph explorer canvas (ES module): renders explorer graphs with Cytoscape.js (MIT, self-hosted under lib/cytoscape,
// no network access). Blazor owns the data: it sends display elements, this module draws them, keeps node positions
// per view (layout cache) and reports selection, expansion and keyboard navigation back through a DotNetObjectReference.
import cytoscape from "../lib/cytoscape/cytoscape.esm.min.js";

const instances = new Map();
const layoutCache = new Map();
let nextHandle = 1;

function token(name, fallback) {
    const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    return value || fallback;
}

function palette() {
    return {
        text: token("--ci-text", "#E6E8EE"),
        text2: token("--ci-text-2", "#A9B1C2"),
        muted: token("--ci-text-muted", "#8A93A6"),
        surface: token("--ci-surface", "#0F1218"),
        surface2: token("--ci-surface-2", "#121722"),
        surface3: token("--ci-surface-3", "#18202D"),
        border: token("--ci-border-strong", "#2A3244"),
        control: token("--ci-control-border", "#5D6880"),
        accent: token("--ci-accent", "#5EEAD4"),
        accentSoft: token("--ci-accent-soft", "#142028"),
        accentSoftBorder: token("--ci-accent-soft-border", "#1E3A3A"),
        violet: token("--ci-accent-2", "#A78BFA"),
        info: token("--ci-info", "#7CB4FF"),
        warning: token("--ci-warning", "#F5C76B"),
        error: token("--ci-error", "#FF8A8A"),
        chart1: token("--ci-chart-1", "#5EEAD4"),
        chart2: token("--ci-chart-2", "#7CB4FF"),
        chart3: token("--ci-chart-3", "#A78BFA"),
        chart4: token("--ci-chart-4", "#F5C76B"),
        font: token("--ci-font-ui", "Inter, sans-serif"),
        mono: token("--ci-font-mono", "monospace"),
    };
}

function style() {
    const p = palette();
    return [
        {
            selector: "node",
            style: {
                "label": "data(label)", "font-family": p.font, "font-size": 11, "color": p.text, "text-valign": "center", "text-halign": "center",
                "text-wrap": "ellipsis", "text-max-width": "data(tw)", "background-color": p.surface2, "border-width": 1.5, "border-color": p.control,
                "shape": "round-rectangle", "width": "data(w)", "height": 30,
            },
        },
        { selector: "node.code", style: { "border-color": p.chart2 } },
        { selector: "node.db", style: { "border-color": p.chart4, "shape": "barrel" } },
        { selector: "node.docs", style: { "border-color": p.chart3, "shape": "round-tag" } },
        { selector: "node.api", style: { "border-color": p.chart1, "shape": "tag" } },
        { selector: "node.arch", style: { "border-color": p.chart1, "shape": "round-octagon", "border-width": 2 } },
        { selector: "node.file", style: { "shape": "round-rectangle", "font-family": p.mono, "font-size": 10.5 } },
        { selector: "node.leafgroup", style: { "height": 36 } },
        {
            selector: "node.group",
            style: {
                "shape": "round-rectangle", "background-color": p.surface, "background-opacity": 0.55, "border-style": "dashed", "border-color": p.border,
                "text-valign": "top", "text-halign": "center", "text-margin-y": -4, "font-weight": 600, "color": p.text2, "padding": 18,
            },
        },
        {
            selector: "node.collapsed",
            style: {
                "background-color": p.accentSoft, "background-opacity": 1, "border-style": "double", "border-width": 3, "border-color": p.accentSoftBorder,
                "text-valign": "center", "color": p.text, "shape": "round-rectangle", "padding": 12,
            },
        },
        { selector: "node.partial", style: { "border-style": "dotted", "border-color": p.accentSoftBorder } },
        { selector: "node.unresolved", style: { "border-style": "dashed", "color": p.muted } },
        { selector: "node.uncommitted", style: { "border-style": "dotted" } },
        { selector: "node.failed", style: { "border-color": p.error, "border-style": "dashed" } },
        { selector: "node.focus", style: { "border-width": 3.5, "border-color": p.accent, "font-weight": 700 } },
        { selector: "node.match", style: { "background-color": p.accentSoft, "border-color": p.accent, "border-width": 3 } },
        { selector: "node:selected", style: { "border-width": 4, "border-color": p.accent, "overlay-color": p.accent, "overlay-opacity": 0.12, "overlay-padding": 4 } },
        { selector: ".faded", style: { "opacity": 0.22 } },
        {
            selector: "edge",
            style: {
                "curve-style": "bezier", "width": "data(width)", "line-color": p.text2, "target-arrow-color": p.text2, "target-arrow-shape": "triangle",
                "arrow-scale": 0.9, "font-family": p.font, "font-size": 9, "color": p.text2, "text-background-color": p.surface,
                "text-background-opacity": 0.85, "text-background-padding": 2, "text-rotation": "autorotate", "label": "",
            },
        },
        { selector: "edge.documented", style: { "line-color": p.info, "target-arrow-color": p.info } },
        { selector: "edge.inferred", style: { "line-style": "dashed", "line-dash-pattern": [6, 4], "line-color": p.violet, "target-arrow-color": p.violet } },
        { selector: "edge.unknown", style: { "line-style": "dotted", "line-color": p.muted, "target-arrow-color": p.muted } },
        { selector: "edge.declared", style: { "line-style": "dashed", "line-dash-pattern": [2, 5], "line-color": p.chart4, "target-arrow-color": p.chart4, "target-arrow-shape": "triangle-tee" } },
        { selector: "edge.cycle", style: { "line-color": p.error, "target-arrow-color": p.error } },
        { selector: "edge.labels, edge:selected, edge.highlight", style: { "label": "data(label)" } },
        { selector: "edge.highlight", style: { "width": "mapData(width, 1, 6, 2.5, 7)", "z-index": 20 } },
        { selector: "edge:selected", style: { "line-color": p.accent, "target-arrow-color": p.accent, "width": 3.5, "z-index": 30 } },
    ];
}

function remember(state) {
    const positions = layoutCache.get(state.layoutKey) || new Map();
    state.cy.nodes().forEach(n => { if (!n.isParent()) positions.set(n.id(), { ...n.position() }); });
    layoutCache.set(state.layoutKey, positions);
}

function leafSize(n) {
    return { w: Number(n.data("w")) || 80, h: n.hasClass("leafgroup") ? 36 : 30 };
}

/**
 * Deterministic grouped layout: inside every group the members are ranked along the direction of their dependencies
 * (columns, left to right; cycles are cut), nested groups become boxes, and boxes are packed in rows. Positions only
 * depend on the graph, so expanding a node keeps the rest of the picture where it was.
 */
function packLayout(cy) {
    const GAP_X = 56, GAP_Y = 14, PAD = 20, HEADER = 22, BOX_GAP = 36;
    const order = (a, b) => (a.data("kind") || "").localeCompare(b.data("kind") || "") || (a.data("label") || "").localeCompare(b.data("label") || "") || a.id().localeCompare(b.id());

    function layoutSet(children) {
        const leaves = children.filter(c => !c.isParent()).sort(order);
        const groups = children.filter(c => c.isParent()).sort(order);
        const items = [];
        if (leaves.length > 0) {
            // Rank leaves by their internal dependencies (longest path, bounded passes so cycles terminate).
            const ids = new Set(leaves.map(l => l.id()));
            const rank = new Map(leaves.map(l => [l.id(), 0]));
            const internal = leaves.connectedEdges().filter(e => ids.has(e.source().id()) && ids.has(e.target().id()) && e.source().id() !== e.target().id());
            for (let pass = 0; pass < Math.min(leaves.length, 12); pass++) {
                let changed = false;
                internal.forEach(e => {
                    const next = rank.get(e.source().id()) + 1;
                    if (next > rank.get(e.target().id()) && next < leaves.length) { rank.set(e.target().id(), next); changed = true; }
                });
                if (!changed) break;
            }
            const columns = [];
            leaves.forEach(l => { const r = rank.get(l.id()); (columns[r] = columns[r] || []).push(l); });
            const filled = columns.filter(Boolean);
            // Very tall columns wrap into several columns.
            const maxRows = Math.max(6, Math.ceil(Math.sqrt(leaves.length) * 1.4));
            const wrapped = [];
            filled.forEach(column => { for (let i = 0; i < column.length; i += maxRows) wrapped.push(column.slice(i, i + maxRows)); });
            const widths = wrapped.map(c => Math.max(...c.map(l => leafSize(l).w)));
            const heights = wrapped.map(c => c.reduce((h, l) => h + leafSize(l).h, 0) + GAP_Y * (c.length - 1));
            const w = widths.reduce((a, b) => a + b, 0) + GAP_X * (wrapped.length - 1);
            const h = Math.max(...heights);
            items.push({
                w, h, place(x, y) {
                    let cx = x;
                    wrapped.forEach((column, i) => {
                        let cy2 = y + (h - heights[i]) / 2;
                        column.forEach(l => { const size = leafSize(l); l.position({ x: cx + widths[i] / 2, y: cy2 + size.h / 2 }); cy2 += size.h + GAP_Y; });
                        cx += widths[i] + GAP_X;
                    });
                },
            });
        }
        groups.forEach(g => {
            const inner = layoutSet(g.children());
            items.push({ w: Math.max(inner.w, 120) + PAD * 2, h: inner.h + PAD * 2 + HEADER, place(x, y) { inner.place(x + PAD, y + PAD + HEADER); } });
        });
        if (items.length === 0) return { w: 0, h: 0, place() { } };
        // Shelf packing: rows up to a width that keeps the picture roughly 16:10.
        const area = items.reduce((a, i) => a + (i.w + BOX_GAP) * (i.h + BOX_GAP), 0);
        const target = Math.max(Math.max(...items.map(i => i.w)), Math.sqrt(area * 1.6));
        const rows = [];
        let row = null;
        items.forEach(item => {
            if (!row || (row.w + BOX_GAP + item.w > target && row.items.length > 0)) { row = { items: [], w: 0, h: 0 }; rows.push(row); }
            row.w += (row.items.length ? BOX_GAP : 0) + item.w;
            row.h = Math.max(row.h, item.h);
            row.items.push(item);
        });
        const w = Math.max(...rows.map(r => r.w));
        const h = rows.reduce((a, r) => a + r.h, 0) + BOX_GAP * (rows.length - 1);
        return {
            w, h, place(x, y) {
                let ry = y;
                rows.forEach(r => {
                    let rx = x;
                    r.items.forEach(item => { item.place(rx, ry + (r.h - item.h) / 2); rx += item.w + BOX_GAP; });
                    ry += r.h + BOX_GAP;
                });
            },
        };
    }

    cy.batch(() => layoutSet(cy.nodes().filter(n => n.parent().empty())).place(0, 0));
}

function runLayout(state, { force = false } = {}) {
    const cy = state.cy;
    const positions = layoutCache.get(state.layoutKey);
    const leaves = cy.nodes().filter(n => !n.isParent());
    if (!force && positions && leaves.length > 0 && leaves.every(n => positions.has(n.id()))) {
        // Every node has a cached position (possibly moved by the user): restore it.
        cy.batch(() => leaves.forEach(n => n.position(positions.get(n.id()))));
        fitView(cy);
        return;
    }
    const grouped = cy.nodes().some(n => n.isParent());
    if (state.layout === "breadthfirst" && !grouped) {
        const roots = cy.nodes(".focus").map(n => n.id());
        cy.layout({ name: "breadthfirst", directed: false, roots: roots.length ? roots : undefined, spacingFactor: 1.1, animate: false, fit: false, padding: 24, avoidOverlap: true }).run();
    } else {
        packLayout(cy);
    }
    remember(state);
    fitView(cy);
    // The container may get its final size after the first paint: fit once more then.
    requestAnimationFrame(() => fitView(cy));
}

function fitView(cy) {
    // The canvas may have been disposed in the meantime (navigation, switch to the table view).
    if (cy.destroyed()) return;
    cy.resize();
    cy.fit(undefined, 24);
    if (cy.zoom() > 1.4) cy.zoom({ level: 1.4, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } });
}

function toElements(data) {
    const nodes = (data.nodes || []).map(n => ({ group: "nodes", data: { ...n }, classes: n.classes || "" }));
    const edges = (data.edges || []).map(e => ({ group: "edges", data: { ...e }, classes: e.classes || "" }));
    return nodes.concat(edges);
}

function nearest(cy, from, direction) {
    const origin = from.renderedPosition();
    let best = null, bestScore = Infinity;
    cy.nodes().filter(n => n.id() !== from.id() && n.visible()).forEach(n => {
        const p = n.renderedPosition();
        const dx = p.x - origin.x, dy = p.y - origin.y;
        const primary = direction === "ArrowRight" ? dx : direction === "ArrowLeft" ? -dx : direction === "ArrowDown" ? dy : -dy;
        if (primary <= 1) return;
        const secondary = direction === "ArrowRight" || direction === "ArrowLeft" ? Math.abs(dy) : Math.abs(dx);
        const score = primary + secondary * 2;
        if (score < bestScore) { bestScore = score; best = n; }
    });
    return best;
}

/**
 * Cytoscape inserts an inline <style> element (".__________cytoscape_container { position: relative; }") unless an element with this id
 * exists. The Content-Security-Policy blocks inline style elements without the response's nonce, so the rule is in css/utilities.css
 * and this marker tells Cytoscape that it is already there.
 */
function markCytoscapeStylesheet() {
    const id = "__________cytoscape_stylesheet";
    if (document.getElementById(id)) return;
    const marker = document.createElement("meta");
    marker.id = id;
    document.head.appendChild(marker);
}

/** Creates a canvas inside <paramref name="container"/>. Returns a handle for the other calls. */
export function create(container, dotnet, options) {
    markCytoscapeStylesheet();
    const cy = cytoscape({
        container, style: style(), minZoom: 0.08, maxZoom: 3, boxSelectionEnabled: false,
        selectionType: "single", autoungrabify: false,
    });
    const handle = nextHandle++;
    const state = { cy, dotnet, layout: (options && options.layout) || "cose", layoutKey: (options && options.layoutKey) || "default", container };
    instances.set(handle, state);

    const notify = (method, ...args) => { dotnet.invokeMethodAsync(method, ...args).catch(() => { /* circuit gone */ }); };
    cy.on("tap", "node", event => notify("OnNodeSelected", event.target.id()));
    cy.on("tap", "edge", event => notify("OnEdgeSelected", event.target.id()));
    cy.on("dbltap", "node", event => notify("OnNodeExpand", event.target.id()));
    cy.on("tap", event => { if (event.target === cy) notify("OnCleared"); });
    cy.on("dragfree", "node", () => remember(state));
    cy.on("zoom", () => notify("OnZoom", Math.round(cy.zoom() * 100)));

    // Keyboard: arrows move the selection to the nearest node in that direction, Enter expands, +/- zoom, 0 fits, Escape clears.
    state.keydown = event => {
        const selected = cy.$("node:selected")[0];
        if (event.key.startsWith("Arrow")) {
            event.preventDefault();
            const target = selected ? nearest(cy, selected, event.key) : cy.nodes(".focus")[0] || cy.nodes()[0];
            if (target) {
                cy.$(":selected").unselect();
                target.select();
                cy.animate({ center: { eles: target } }, { duration: 120 });
                notify("OnNodeSelected", target.id());
            }
        } else if (event.key === "Enter" && selected) {
            event.preventDefault();
            notify("OnNodeExpand", selected.id());
        } else if (event.key === "+" || event.key === "=") {
            event.preventDefault();
            zoom(handle, 1.2);
        } else if (event.key === "-") {
            event.preventDefault();
            zoom(handle, 1 / 1.2);
        } else if (event.key === "0") {
            event.preventDefault();
            fit(handle);
        } else if (event.key === "Escape" && selected) {
            cy.$(":selected").unselect();
            notify("OnCleared");
        }
    };
    container.addEventListener("keydown", state.keydown);

    // Theme changes restyle the canvas with the new tokens.
    state.observer = new MutationObserver(() => cy.style(style()));
    state.observer.observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
    return handle;
}

/** Replaces the elements (keeping positions of nodes that stay) and lays out what is new. */
export function render(handle, data, options) {
    const state = instances.get(handle);
    if (!state) return;
    const cy = state.cy;
    if (state.cy.nodes().length > 0) remember(state);
    state.layout = (options && options.layout) || state.layout;
    state.layoutKey = (options && options.layoutKey) || state.layoutKey;
    const showLabels = !!(options && options.edgeLabels);
    cy.batch(() => {
        cy.elements().remove();
        cy.add(toElements(data));
        cy.edges().toggleClass("labels", showLabels);
    });
    runLayout(state, { force: !!(options && options.relayout) });
    if (options && options.selected) select(handle, options.selected);
}

export function select(handle, id) {
    const state = instances.get(handle);
    if (!state) return;
    const cy = state.cy;
    cy.$(":selected").unselect();
    cy.elements().removeClass("highlight");
    if (!id) return;
    const element = cy.getElementById(id);
    if (!element || element.empty()) return;
    element.select();
    if (element.isNode()) element.connectedEdges().addClass("highlight");
}

/** Highlights matching nodes, fades the rest and centres the first match. Returns the number of matches. */
export function highlight(handle, ids) {
    const state = instances.get(handle);
    if (!state) return 0;
    const cy = state.cy;
    const set = new Set(ids || []);
    cy.batch(() => {
        cy.elements().removeClass("match faded");
        if (set.size === 0) return;
        cy.nodes().forEach(n => { if (set.has(n.id())) n.addClass("match"); else if (!n.isParent()) n.addClass("faded"); });
        cy.edges().forEach(e => { if (!set.has(e.source().id()) && !set.has(e.target().id())) e.addClass("faded"); });
    });
    const first = cy.nodes(".match")[0];
    if (first) cy.animate({ center: { eles: first }, zoom: Math.max(cy.zoom(), 0.9) }, { duration: 160 });
    return cy.nodes(".match").length;
}

export function zoom(handle, factor) {
    const state = instances.get(handle);
    if (!state) return 100;
    const cy = state.cy;
    const level = Math.min(cy.maxZoom(), Math.max(cy.minZoom(), cy.zoom() * factor));
    cy.zoom({ level, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } });
    // With a selected node the zoom buttons also bring it to the middle: clicking a node and then a zoom button moves the view there
    // without dragging (WCAG 2.5.7 Dragging Movements; dragging the background still pans).
    const selected = cy.$("node:selected")[0];
    if (selected) cy.center(selected);
    return Math.round(cy.zoom() * 100);
}

export function fit(handle) {
    const state = instances.get(handle);
    if (!state) return 100;
    state.cy.fit(undefined, 24);
    return Math.round(state.cy.zoom() * 100);
}

export function relayout(handle) {
    const state = instances.get(handle);
    if (!state) return;
    layoutCache.delete(state.layoutKey);
    runLayout(state, { force: true });
}

/** True when the viewport is too narrow for a useful canvas (the table is shown instead). */
export function isNarrow() {
    return window.matchMedia && window.matchMedia("(max-width: 719px)").matches;
}

const finite = value => (Number.isFinite(value) ? value : null);

/** Test and diagnostics hook: ids and classes of the rendered elements. */
export function snapshot(handle) {
    const state = instances.get(handle);
    if (!state) return null;
    return {
        nodes: state.cy.nodes().map(n => ({
            id: n.id(), label: n.data("label"), classes: n.classes().join(" "), parent: n.data("parent") || null,
            x: finite(n.renderedPosition().x), y: finite(n.renderedPosition().y), visible: n.visible(),
            left: finite(n.renderedBoundingBox({ includeLabels: false }).x1), top: finite(n.renderedBoundingBox({ includeLabels: false }).y1),
        })),
        edges: state.cy.edges().map(e => ({ id: e.id(), source: e.source().id(), target: e.target().id(), classes: e.classes().join(" ") })),
        zoom: state.cy.zoom(),
        selected: state.cy.$(":selected").map(e => e.id()),
    };
}

export function dispose(handle) {
    const state = instances.get(handle);
    if (!state) return;
    try { remember(state); } catch { /* destroyed */ }
    state.container.removeEventListener("keydown", state.keydown);
    state.observer.disconnect();
    state.cy.destroy();
    instances.delete(handle);
}

// Expose the snapshot for end-to-end tests (window.ciGraph.snapshot(handle)).
window.ciGraph = { snapshot, instances: () => Array.from(instances.keys()) };
