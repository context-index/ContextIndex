// Placement and checks of the numbered markers (badges) of the documentation screenshots. All geometry is in CSS pixels of the
// composed image (1x, whatever the capture scale); boxes are {l, t, r, b}. The rules (tools/showcase/README.md, "Annotated"):
//   1. Rows, cards and wide blocks (an element wider than 40 % of the capture, or one of several stacked elements that start in the
//      same column, such as the rows of a list): the marker goes into a gutter on the side where the row starts (left, right in
//      Arabic), level with the element's first line. All markers of one column share the gutter's x. A column that starts close to
//      the container's edge gets its gutter outside the container, right next to its edge.
//   2. Everything else (a button, a label, a chip): right before the element on its first line; where that is not free, above it,
//      then after it, then below it. A marker may cover an element's border or empty padding, never text, a control or another marker.
//   3. Never far away: within MAX_DISTANCE of its element's box (rule 2) or level with its row in the gutter (rule 1), and always
//      nearer to its own element than to any other marked one. No fallback to the image edge: when no place is free, the image fails.

export const MARKER_RADIUS = 11;
/** The badge's ring of surface colour around the green circle (box-shadow 0 0 0 2px in shot.html). */
export const OUTLINE = 2;
/** Most distance from a marker's centre to its element's box (rule 2). */
export const MAX_DISTANCE = 28;
const GAP = 6;                                  // between a badge and the element it sits before or after
const ABOVE = 4;                                // between a badge and the element it sits above or below
const CLEAR = MARKER_RADIUS + OUTLINE;          // the badge with its outline: from its centre to any text or control
const AIR = 1;                                  // placement keeps this much more between a badge's outline and any text or control
const SPACING = 2 * CLEAR + 2;                  // centre to centre of two badges
const COLUMN = 12;                              // starts within this distance form one column
const REACH = 48;                               // a column this close to the container's edge gets its gutter outside the container
const WIDE = 0.4;                               // share of the capture's width from which an element is a wide block
const GUTTER_SPAN = 96;                         // most distance from a gutter marker's centre to its element's start

/** Distance from a point to a box (zero inside). */
export function distanceToBox({ x, y }, box) {
    return Math.hypot(Math.max(box.l - x, 0, x - box.r), Math.max(box.t - y, 0, y - box.b));
}

/**
 * Places one marker per region. Input (stage coordinates):
 *   image      name of the image, for the messages
 *   rtl        Arabic: everything mirrored
 *   regions    the marked elements' boxes
 *   targets    what the badge sits beside (the highlight ring where there is one; default the region)
 *   lines      vertical centre of each target's first line (default: the middle of its top 40 px)
 *   contents   what each region visibly holds (its text and controls; default the region)
 *   pieces     the text runs and controls inside each region, one list per region (default [contents]): a marker must be nearer
 *              to its own element than to any of these of another marked element
 *   textPieces the text inside each region (default pieces): where a badge may cover a control's empty part, only text decides
 *              which element it is nearer to
 *   spans      horizontal extent {l, r} of each target's first line (default the target): "after" follows the line's end
 *   obstacles  every text run and control of the picture: no badge covers them where there is any other place
 *   texts      the text alone (default the obstacles): where every place touches a control, a badge may cover a control's empty
 *              part (a row of buttons under a row of cards), never its text
 *   rings      the highlight rings (empty without rings): a badge crosses no ring and never sits inside its own
 *   view       the container: the floated component or the window's page
 *   stage      the whole composed image
 *   cropWidth  width of the capture on the stage (for the 40 % rule; default the view's width)
 * Returns { points: [{x, y, gutter}] (null where nothing is free), problems: ["image: marker n: reason"] }.
 */
export function placeMarkers(input) {
    const { image, rtl, regions, view, stage } = input;
    const targets = input.targets ?? regions;
    const contents = input.contents ?? regions;
    const pieces = input.pieces ?? contents.map(c => [c]);
    const textPieces = input.textPieces ?? pieces;
    const spans = input.spans ?? targets;
    const obstacles = input.obstacles ?? [];
    const texts = input.texts ?? obstacles;
    const rings = input.rings ?? [];
    const lines = input.lines ?? targets.map(t => (t.t + Math.min(t.b, t.t + 40)) / 2);
    const cropWidth = input.cropWidth ?? (view.r - view.l);
    const toStart = rtl ? 1 : -1;
    const startOf = b => rtl ? b.r : b.l;
    const endOf = b => rtl ? b.l : b.r;
    const problems = [];

    // Columns: targets whose start edges lie within COLUMN of each other, from the start side inwards.
    const column = new Array(targets.length);
    const columnEdge = [];
    const order = targets.map((_, i) => i).sort((a, b) => toStart * (startOf(targets[b]) - startOf(targets[a])));
    for (const i of order) {
        const c = columnEdge.findIndex(edge => Math.abs(startOf(targets[i]) - edge) <= COLUMN);
        column[i] = c >= 0 ? c : columnEdge.push(startOf(targets[i])) - 1;
    }
    const stacked = columnEdge.map((_, c) => {
        const ys = lines.filter((_, i) => column[i] === c);
        return ys.length > 1 && Math.max(...ys) - Math.min(...ys) >= SPACING;
    });
    const gutterX = columnEdge.map(edge => {
        const inset = rtl ? view.r - edge : edge - view.l;
        return inset >= 0 && inset <= REACH ? (rtl ? view.r : view.l) + toStart * (CLEAR + 3) : edge + toStart * (GAP + MARKER_RADIUS);
    });

    // Why a place is not taken, apart from other badges (null: it is free and attached to its element).
    const blocked = (p, i, avoid) => {
        if (!inside(p, stage, CLEAR)) return "outside the image";
        if (avoid.some(o => distanceToBox(p, o) < CLEAR + AIR)) return avoid === texts ? "text" : "text or control";
        if (rings.some((g, j) => j === i
            ? strictlyInside(p, g) || borderDistance(p, g) < MARKER_RADIUS + 1
            : borderDistance(p, g) < CLEAR + 1)) return "ring";
        const own = avoid === texts ? textPieces : pieces;
        if (!(p.gutter ? gutterAligned(p, i, regions, own, rtl) : near(p, i, regions, own))) return "not beside its element";
        return null;
    };

    // Every marker's places in order of preference: the free ones first, then those that only cover a control's empty part.
    const reasons = targets.map(() => new Map());
    const options = targets.map((t, i) => {
        const r = regions[i];
        if (!(r.r - r.l >= 1 && r.b - r.t >= 1 && r.r > stage.l && r.l < stage.r && r.b > stage.t && r.t < stage.b)) {
            problems.push(`${image}: marker ${i + 1}: its element is not in the picture (box ${[r.l, r.t, r.r - r.l, r.b - r.t].map(v => v.toFixed(1)).join(", ")})`);
            return null;
        }
        const y = lines[i];
        const candidates = [];
        if (r.r - r.l >= WIDE * cropWidth || stacked[column[i]]) {
            // Level with the first line; moved down within the element only as far as a badge above it needs.
            for (let dy = 0; y + dy <= r.b - 4; dy += 4) candidates.push({ x: gutterX[column[i]], y: y + dy, gutter: true, side: "gutter" });
        }
        const narrow = t.r - t.l <= 4 * MARKER_RADIUS;
        const aboveX = narrow ? (t.l + t.r) / 2 : startOf(t) - toStart * MARKER_RADIUS;
        const aboveEndX = endOf(t) + toStart * MARKER_RADIUS;
        const above = t.t - ABOVE - MARKER_RADIUS, below = t.b + ABOVE + MARKER_RADIUS;
        // Before: GAP away, or closer where the next column's text leaves less room.
        candidates.push(...[GAP, GAP - 2, GAP - 3].map(gap => ({ x: startOf(t) + toStart * (gap + MARKER_RADIUS), y, side: "before" })));
        candidates.push(
            { x: aboveX, y: above, side: "above" },
            { x: endOf(rings[i] ?? spans[i]) - toStart * (GAP + MARKER_RADIUS), y, side: "after" },
            { x: aboveX, y: below, side: "below" },
            ...(narrow ? [] : [{ x: aboveEndX, y: above, side: "above" }, { x: aboveEndX, y: below, side: "below" }]));
        // A line full of text (percent, phase and time left of a load): a gutter on its start side, level with the line, the
        // nearest first; the container's outer gutter last.
        const outerX = (rtl ? view.r : view.l) + toStart * (CLEAR + 3);
        const gutters = [...new Set([...gutterX, outerX])].filter(x => toStart * (x - startOf(t)) > 0)
            .sort((a, b) => Math.abs(a - startOf(t)) - Math.abs(b - startOf(t)));
        candidates.push(...gutters.map(x => ({ x, y, gutter: true, side: "gutter" })));
        // A row of buttons with no room around them: on a corner of the element, over its border or empty padding (never over its
        // text or icon, which the obstacles hold); a ringed element's badge stays just outside its ring.
        const box = rings[i] ?? r, out = rings[i] ? 9 : 3;
        for (const [cx, cy] of [[startOf(box), box.t], [endOf(box), box.t], [startOf(box), box.b], [endOf(box), box.b]]) {
            candidates.push({ x: cx + (cx === box.l ? -out : out), y: cy + (cy === box.t ? -out : out), side: "corner" });
        }
        const strict = candidates.filter(p => !blocked(p, i, obstacles));
        const loose = candidates.filter(p => {
            const reason = blocked(p, i, texts);
            if (reason && !reasons[i].has(p.side)) reasons[i].set(p.side, reason);
            return !reason && !strict.includes(p);
        });
        return strict.concat(loose);
    });

    // Badges keep apart: the first choices that fit together, revisiting earlier badges when a later one has no place left.
    const points = targets.map(() => null);
    const apart = p => points.every(q => !q || Math.hypot(p.x - q.x, p.y - q.y) >= SPACING);
    let steps = 0;
    const assign = i => {
        if (i === targets.length) return true;
        if (!options[i]?.length) return assign(i + 1);
        for (const p of options[i]) {
            if (++steps > 20000) return false;
            if (!apart(p)) continue;
            points[i] = p;
            if (assign(i + 1)) return true;
            points[i] = null;
        }
        return false;
    };
    if (!assign(0)) {
        // No combination: place greedily to name the markers that are left without a place.
        points.fill(null);
        options.forEach((list, i) => {
            points[i] = list?.find(apart) ?? null;
            if (list?.length && !points[i]) reasons[i].set("all", "other markers");
        });
    }
    options.forEach((list, i) => {
        if (list && !points[i]) {
            problems.push(`${image}: marker ${i + 1}: no free place beside its element or in its gutter (`
                + [...reasons[i]].map(([side, reason]) => `${side}: ${reason}`).join(", ") + ")");
        }
    });
    return { points, problems };
}

/**
 * Checks the rendered markers ({x, y, radius} in stage coordinates, in numbering order) against the rules: inside the image, near
 * their element or level with its row in the gutter on the reading-start side (mirrored in Arabic), over no text box and no other
 * marker. Returns the problems ("image: marker n: reason"), empty when everything passes.
 */
export function validateMarkers({ image, rtl, regions, pieces, markers, texts, stage }) {
    const problems = [];
    pieces ??= regions.map(r => [r]);
    const fail = (i, reason) => problems.push(`${image}: marker ${i + 1}: ${reason}`);
    if (markers.length !== regions.length) problems.push(`${image}: ${markers.length} markers rendered for ${regions.length} marked elements`);
    markers.forEach((m, i) => {
        if (i >= regions.length) return;
        if (![m.x, m.y, m.radius].every(Number.isFinite) || m.radius <= 0) {
            fail(i, "invalid marker geometry");
            return;
        }
        const outer = m.radius + OUTLINE;
        if (!inside(m, stage, outer - 0.5)) fail(i, `outside the image at (${m.x.toFixed(1)}, ${m.y.toFixed(1)})`);
        if (!near(m, i, regions, pieces) && !gutterAligned(m, i, regions, pieces, rtl)) {
            const d = distanceToBox(m, regions[i]);
            fail(i, d > MAX_DISTANCE
                ? `${d.toFixed(1)} px from its element (most ${MAX_DISTANCE} px) and not level with it in the ${rtl ? "right" : "left"} gutter`
                : "nearer to another marked element than to its own");
        }
        const text = texts.find(o => distanceToBox(m, o) < outer - 0.25);
        if (text) fail(i, `covers text at (${text.l.toFixed(1)}, ${text.t.toFixed(1)}), ${(text.r - text.l).toFixed(1)} x ${(text.b - text.t).toFixed(1)}`);
        for (let j = 0; j < i; j++) {
            const o = markers[j];
            if (Math.hypot(m.x - o.x, m.y - o.y) < m.radius + o.radius + 2 * OUTLINE - 0.25) fail(i, `overlaps marker ${j + 1}`);
        }
    });
    return problems;
}

/** Rule 2: close to its own element and nearer to it than to the visible content of any other marked element. */
function near(p, i, regions, pieces) {
    const own = distanceToBox(p, regions[i]);
    // A text run inside the marked element itself also belongs to it, and an element that holds this one (a list item around its
    // status dot) does not compete with it.
    return own <= MAX_DISTANCE && pieces.every((list, j) => j === i || within(regions[i], regions[j])
        || list.every(c => within(c, regions[i]) || distanceToBox(p, c) > own));
}

/** Rule 1: on the reading-start side of its element, level with it, with no other marked element in between. */
function gutterAligned(p, i, regions, pieces, rtl) {
    const r = regions[i];
    if (p.y < r.t || p.y > r.b) return false;
    const gap = rtl ? p.x - r.r : r.l - p.x;
    if (gap < MARKER_RADIUS || gap > GUTTER_SPAN) return false;
    const from = Math.min(p.x, rtl ? r.r : r.l), to = Math.max(p.x, rtl ? r.r : r.l);
    return pieces.every((list, j) => j === i || within(r, regions[j])
        || list.every(c => within(c, r) || c.b <= p.y - MARKER_RADIUS || c.t >= p.y + MARKER_RADIUS || c.r <= from || c.l >= to));
}

function inside({ x, y }, box, inset) {
    return Number.isFinite(x) && Number.isFinite(y) && x - inset >= box.l && x + inset <= box.r && y - inset >= box.t && y + inset <= box.b;
}

function within(a, b) { return a.l >= b.l - 0.5 && a.r <= b.r + 0.5 && a.t >= b.t - 0.5 && a.b <= b.b + 0.5; }

function strictlyInside({ x, y }, g) { return x > g.l + 1 && x < g.r - 1 && y > g.t + 1 && y < g.b - 1; }

/** Distance from a point to the outline of a box. */
function borderDistance(p, g) {
    return strictlyInside(p, g) ? Math.min(p.x - g.l, g.r - p.x, p.y - g.t, g.b - p.y) : distanceToBox(p, g);
}
