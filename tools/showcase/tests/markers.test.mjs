import assert from "node:assert/strict";
import { test } from "node:test";
import { MARKER_RADIUS, placeMarkers, validateMarkers } from "../templates/docs/markers.js";

const bounds = { l: 0, t: 0, r: 1000, b: 700 };
const box = (l, t, r, b) => ({ l, t, r, b });
const rendered = points => points.map(p => ({ ...p, radius: MARKER_RADIUS }));

test("prefers the element's top corner and mirrors it in RTL", () => {
    const region = box(200, 100, 400, 200);
    assert.deepEqual(placeMarkers("en.light", [region], bounds, false), [{ x: 194.5, y: 94.5 }]);
    assert.deepEqual(placeMarkers("ar.dark", [region], bounds, true), [{ x: 405.5, y: 94.5 }]);
});

test("uses another corner of the same element when markers collide", () => {
    const regions = [box(200, 100, 400, 200), box(210, 100, 500, 200)];
    const points = placeMarkers("collision", regions, bounds, false);
    assert.deepEqual(points, [{ x: 194.5, y: 94.5 }, { x: 505.5, y: 94.5 }]);
    assert.equal(validateMarkers("collision", regions, rendered(points), bounds), 2);
});

test("revisits an earlier corner to leave room for a tiny later target", () => {
    const regions = [box(200, 100, 400, 200), box(200, 100, 202, 102)];
    const points = placeMarkers("backtrack", regions, bounds, false);
    assert.deepEqual(points, [{ x: 405.5, y: 94.5 }, { x: 194.5, y: 94.5 }]);
});

test("uses the same element's edge when all four corners are occupied", () => {
    const regions = [box(200, 100, 202, 102), box(398, 100, 400, 102),
        box(200, 198, 202, 200), box(398, 198, 400, 200), box(200, 100, 400, 200)];
    const points = placeMarkers("edges", regions, bounds, false);
    assert.deepEqual(points[4], { x: 300, y: 94.5 });
    assert.equal(validateMarkers("edges", regions, rendered(points), bounds), 5);
});

test("keeps the whole badge inside the crop without detaching it from a clipped element", () => {
    const regions = [box(-10, -10, 120, 80), box(900, 650, 1100, 800)];
    const points = placeMarkers("clipped", regions, bounds, false);
    assert.deepEqual(points[0], { x: 13, y: 13 });
    assert.equal(validateMarkers("clipped", regions, rendered(points), bounds), 2);
});

test("dense top-bar controls stay attached in English and Arabic", () => {
    const regions = [[22, 14, 40, 40], [76, 23.9, 154.3, 20.2], [244.3, 14, 391.3, 40],
        [649.6, 14, 40, 40], [697.6, 14, 40, 40], [745.6, 14, 78.4, 40], [832, 14, 40, 40], [880, 14, 40, 40]]
        .map(([x, y, w, h]) => box(x, y, x + w, y + h));
    const crop = box(0, 0, 952, 68);
    for (const rtl of [false, true]) {
        const targets = rtl ? regions.map(r => box(952 - r.r, r.t, 952 - r.l, r.b)) : regions;
        const points = placeMarkers(`topbar.${rtl ? "ar" : "en"}`, targets, crop, rtl);
        assert.equal(validateMarkers("topbar", targets, rendered(points), crop), 8);
        assert.equal(points[1].x, rtl ? 952 - 76 + 5.5 : 76 - 5.5);
        assert.equal(points[2].x, rtl ? 952 - 244.3 + 5.5 : 244.3 - 5.5);
    }
});

test("fails with the image and marker number when no local placement exists", () => {
    assert.throws(() => placeMarkers("impossible.en.light", [box(100, 100, 102, 102), box(100, 100, 102, 102)], bounds, false),
        /impossible.en.light: marker 2: no non-overlapping position/);
    assert.throws(() => placeMarkers("off-crop.ar.dark", [box(1100, 20, 1120, 50)], bounds, true),
        /off-crop.ar.dark: marker 1: element is outside the crop/);
});

test("rejects the old image-margin fallback even when markers do not overlap", () => {
    assert.throws(() => validateMarkers("detached.en.light", [box(400, 100, 500, 150)],
        rendered([{ x: 20, y: 100 }]), bounds), /detached.en.light: marker 1: centre is 380.0 px/);
});

test("enforces the 24-pixel distance at 1x", () => {
    const regions = [box(100, 100, 200, 200)];
    assert.equal(validateMarkers("limit", regions, rendered([{ x: 76, y: 120 }]), bounds), 1);
    assert.throws(() => validateMarkers("too-far", regions, rendered([{ x: 75.9, y: 120 }]), bounds), /too-far: marker 1: centre is 24.1 px/);
});

test("rejects overlapping rendered badges including their outlines", () => {
    const regions = [box(100, 100, 200, 200), box(120, 100, 220, 200)];
    assert.throws(() => validateMarkers("overlap.ar.light", regions, rendered([{ x: 100, y: 100 }, { x: 124, y: 100 }]), bounds),
        /overlap.ar.light: marker 2: overlaps marker 1/);
});

test("rejects clipped badges, missing markers and invalid rendered geometry", () => {
    const regions = [box(0, 0, 100, 100)];
    assert.throws(() => validateMarkers("clipped.en.dark", regions, rendered([{ x: 5, y: 30 }]), bounds), /marker 1: marker is outside the crop/);
    assert.throws(() => validateMarkers("missing", regions, [], bounds), /missing: marker 1: rendered marker count/);
    assert.throws(() => validateMarkers("invalid", regions, [{ x: NaN, y: 20, radius: 11 }], bounds), /invalid: marker 1:/);
    assert.throws(() => validateMarkers("size", regions, [{ x: 15, y: 15, radius: 20 }], bounds), /size: marker 1:/);
    assert.equal(validateMarkers("unmarked", [], [], bounds), 0);
});
