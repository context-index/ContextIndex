// All geometry is in the composed image's CSS pixels (1x), independent of capture resolution.
export const MARKER_RADIUS = 11;
export const MAX_MARKER_DISTANCE = 24;
const OUTLINE = 2;
const SEPARATION = 2 * MARKER_RADIUS + 6;

/** Distance from a marker centre to its element's box (zero inside). */
export function distanceToBox({ x, y }, box) {
    return Math.hypot(Math.max(box.l - x, 0, x - box.r), Math.max(box.t - y, 0, y - box.b));
}

/** Try only corners and edges of the marker's own visible element. Never use a shared/image margin. */
export function placeMarkers(image, regions, bounds, rtl) {
    const inset = MARKER_RADIUS + OUTLINE;
    const candidates = regions.map((region, i) => {
        if (!validBox(region) || !validBox(bounds)) fail(image, i, "invalid element or crop box");
        const visible = {
            l: Math.max(region.l, bounds.l), t: Math.max(region.t, bounds.t),
            r: Math.min(region.r, bounds.r), b: Math.min(region.b, bounds.b),
        };
        if (!validBox(visible)) fail(image, i, "element is outside the crop");
        const start = rtl ? visible.r : visible.l, end = rtl ? visible.l : visible.r;
        const points = [];
        const add = (x, y) => {
            // Move inward only far enough to keep the badge and outline inside the capture.
            const point = {
                x: Math.max(bounds.l + inset, Math.min(x, bounds.r - inset)),
                y: Math.max(bounds.t + inset, Math.min(y, bounds.b - inset)),
            };
            if (!inside(point, bounds, inset) || distanceToBox(point, region) > MAX_MARKER_DISTANCE) return;
            if (!points.some(p => p.x === point.x && p.y === point.y)) points.push(point);
        };
        // Reading-start top corner first; mirror the preference in Arabic.
        // Half a radius outward keeps the circle overlapping the edge with little of it covering the label.
        const offset = MARKER_RADIUS / 2;
        const startX = start + (rtl ? offset : -offset), endX = end + (rtl ? -offset : offset);
        const top = visible.t - offset, bottom = visible.b + offset;
        add(startX, top);
        add(endX, top);
        add(startX, bottom);
        add(endX, bottom);
        add((start + end) / 2, top);
        add((start + end) / 2, bottom);
        add(startX, (visible.t + visible.b) / 2);
        add(endX, (visible.t + visible.b) / 2);
        // Long edges offer more local positions when neighbouring elements have close corners.
        for (let d = SEPARATION; d < visible.r - visible.l; d += SEPARATION) {
            const x = start + (rtl ? -d : d);
            add(x, top);
            add(x, bottom);
        }
        for (let d = SEPARATION; d < visible.b - visible.t; d += SEPARATION) {
            add(startX, visible.t + d);
            add(endX, visible.t + d);
        }
        if (points.length === 0) fail(image, i, "no position beside the element inside the crop");
        return points;
    });

    const placed = [];
    let blocked = 0;
    const fits = point => placed.every(p => Math.hypot(point.x - p.x, point.y - p.y) >= SEPARATION);
    const assign = i => {
        if (i === candidates.length) return true;
        for (const point of candidates[i]) {
            if (!fits(point)) continue;
            placed.push(point);
            // Revisit earlier corners if they block a later marker, rather than detaching that marker.
            const next = candidates.findIndex((choices, j) => j > i && !choices.some(fits));
            if (next < 0 && assign(i + 1)) return true;
            if (next >= 0) blocked = next;
            placed.pop();
        }
        return false;
    };
    if (!assign(0)) fail(image, blocked, "no non-overlapping position on the element's corners or edges");
    return placed;
}

/** Validate actual rendered centres/radii after composition, before any image is written. */
export function validateMarkers(image, regions, markers, bounds) {
    if (markers.length !== regions.length) fail(image, Math.min(markers.length, regions.length), "rendered marker count differs from element count");
    markers.forEach((marker, i) => {
        const radius = marker.radius;
        if (!validBox(regions[i]) || !validBox(bounds) || !Number.isFinite(radius) || radius <= 0
            || !inside(marker, bounds, radius + OUTLINE)) fail(image, i, "marker is outside the crop or has invalid geometry");
        const distance = distanceToBox(marker, regions[i]);
        if (distance > MAX_MARKER_DISTANCE) fail(image, i, `centre is ${distance.toFixed(1)} px from its element (maximum ${MAX_MARKER_DISTANCE} px)`);
        for (let j = 0; j < i; j++) {
            if (Math.hypot(marker.x - markers[j].x, marker.y - markers[j].y) < radius + markers[j].radius + 2 * OUTLINE) {
                fail(image, i, `overlaps marker ${j + 1}`);
            }
        }
    });
    return markers.length;
}

function validBox(box) {
    return box && [box.l, box.t, box.r, box.b].every(Number.isFinite) && box.r > box.l && box.b > box.t;
}

function inside({ x, y }, bounds, inset) {
    return Number.isFinite(x) && Number.isFinite(y)
        && x - inset >= bounds.l && x + inset <= bounds.r && y - inset >= bounds.t && y + inset <= bounds.b;
}

function fail(image, index, reason) {
    throw new Error(`${image}: marker ${index + 1}: ${reason}`);
}
