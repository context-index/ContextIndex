// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import assert from "node:assert/strict";
import { test } from "node:test";
import { LEADER_MIN, MARKER_RADIUS, MAX_DISTANCE, OUTLINE, distanceToBox, leaderOf, leaderProblem, placeMarkers, validateMarkers } from "../templates/docs/markers.js";

// Run with: node --test tools/showcase/tests/markers.test.mjs
const box = (l, t, r, b) => ({ l, t, r, b });
const stage = box(0, 0, 1000, 700);
const view = box(40, 40, 960, 660);
const rendered = points => points.map(p => ({ x: p.x, y: p.y, radius: MARKER_RADIUS }));
const mirror = b => box(1000 - b.r, b.t, 1000 - b.l, b.b);
const place = (image, input) => placeMarkers({ image, rtl: false, stage, view, ...input });
const check = (image, input, points) => validateMarkers({ image, rtl: false, stage, texts: [], ...input, markers: rendered(points) });
const clearOf = (p, texts) => texts.every(o => distanceToBox(p, o) >= MARKER_RADIUS + OUTLINE);

// A card: rows that start at its padding, one label and one value line each.
const rows = [0, 1, 2, 3].map(k => box(58, 60 + 50 * k, 900, 100 + 50 * k));
const rowTexts = rows.flatMap(r => [box(58, r.t, 160, r.t + 16), box(58, r.t + 20, 420, r.t + 38)]);

test("rows of a card share one gutter outside the card, level with their first lines", () => {
    const { points, problems } = place("card.en.light", { regions: rows, obstacles: rowTexts, cropWidth: 920 });
    assert.deepEqual(problems, []);
    assert.equal(new Set(points.map(p => p.x)).size, 1);
    assert.ok(points[0].x + MARKER_RADIUS + OUTLINE < view.l, "in the margin outside the card");
    points.forEach((p, i) => assert.ok(p.y >= rows[i].t && p.y <= rows[i].t + 20, `marker ${i + 1} level with its first line`));
    assert.deepEqual(check("card.en.light", { regions: rows, texts: rowTexts }, points), []);
});

test("Arabic mirrors the gutter to the right", () => {
    const regions = rows.map(mirror), texts = rowTexts.map(mirror);
    const { points, problems } = placeMarkers({ image: "card.ar.dark", rtl: true, stage, view, regions, obstacles: texts, cropWidth: 920 });
    assert.deepEqual(problems, []);
    points.forEach(p => assert.ok(p.x - MARKER_RADIUS - OUTLINE > view.r));
    assert.deepEqual(validateMarkers({ image: "card.ar.dark", rtl: true, stage, regions, texts, markers: rendered(points) }), []);
    // The English (left) gutter is not the gutter of an Arabic card.
    const left = points.map(p => ({ x: 1000 - p.x, y: p.y }));
    assert.ok(validateMarkers({ image: "card.ar.dark", rtl: true, stage, regions, texts, markers: rendered(left) }).length > 0);
});

test("a short control gets its marker right before it on its line, never over text", () => {
    const label = box(300, 300, 380, 316), field = box(300, 320, 500, 356);
    const regions = [box(300, 300, 500, 356)];
    const neighbour = box(180, 300, 250, 316);
    const { points, problems } = place("form.en.dark", { regions, obstacles: [label, field, neighbour], lines: [308] });
    assert.deepEqual(problems, []);
    const [p] = points;
    assert.equal(p.y, 308);
    assert.ok(p.x < 300 && 300 - p.x <= MAX_DISTANCE);
    assert.ok(clearOf(p, [label, field, neighbour]));
    assert.deepEqual(check("form.en.dark", { regions, texts: [label, neighbour] }, points), []);
});

test("no room before: above it, then after it", () => {
    const regions = [box(300, 300, 340, 340)];
    const before = box(250, 300, 296, 340);
    let { points } = place("bar.en.light", { regions, obstacles: [before] });
    assert.ok(points[0].y < 300 && Math.abs(points[0].x - 320) < 1, "centred above a narrow control");
    const over = box(250, 250, 400, 298);
    ({ points } = place("bar.en.light", { regions, obstacles: [before, over] }));
    assert.ok(points[0].x > 340 && points[0].y > 300 && points[0].y < 340, "after it on its line");
});

test("a marker is never nearer to another marked element than to its own", () => {
    // Two fields 12 px apart: right before the second field's label is over the first field's select box.
    const first = box(100, 100, 300, 160), second = box(312, 100, 512, 160);
    const pieces = [[box(100, 100, 160, 116), box(100, 124, 300, 160)], [box(312, 100, 380, 116), box(312, 124, 512, 160)]];
    const { points, problems } = place("fields.en.dark", { regions: [first, second], pieces, obstacles: pieces.flat(), lines: [108, 108] });
    assert.deepEqual(problems, []);
    const p = points[1];
    assert.ok(distanceToBox(p, second) < Math.min(...pieces[0].map(o => distanceToBox(p, o))));
    // The old misplacement (marker 4 above "Grant" instead of beside "Access level") fails the check.
    const grant = box(530, 124, 620, 160);
    const old = validateMarkers({ image: "permissions.en.dark", rtl: false, stage, texts: [], regions: [second, grant],
        pieces: [pieces[1], [grant]], markers: rendered([{ x: 530, y: 108 }, { x: 640, y: 142 }]) });
    assert.match(old.join("\n"), /permissions.en.dark: marker 1: nearer to another marked element/);
});

test("fails with the image and marker number instead of falling back to the image edge", () => {
    const tiny = box(10, 10, 20, 20);
    const walls = [box(0, 0, 1000, 8), box(0, 22, 1000, 700), box(0, 0, 8, 700), box(22, 0, 1000, 700)];
    const { points, problems } = placeMarkers({ image: "full.en.light", rtl: false, stage, view: stage, regions: [tiny], obstacles: walls });
    assert.equal(points[0], null);
    assert.match(problems[0], /^full.en.light: marker 1: no free place/);
    assert.match(place("off.ar.dark", { regions: [box(1100, 20, 1120, 50)] }).problems[0], /^off.ar.dark: marker 1: its element is not in the picture/);
});

test("the check names markers far from their element, over text, overlapping or outside the image", () => {
    const regions = [box(400, 100, 500, 150)];
    assert.match(check("far.en.light", { regions }, [{ x: 20, y: 300 }]).join(), /far.en.light: marker 1: .*px from its element/);
    assert.deepEqual(check("near.en.light", { regions }, [{ x: 400 - MAX_DISTANCE, y: 120 }]), []);
    assert.match(check("text.en.light", { regions, texts: [box(360, 110, 380, 126)] }, [{ x: 390, y: 120 }]).join(), /marker 1: covers text/);
    const two = [box(100, 100, 200, 200), box(120, 100, 220, 200)];
    assert.match(check("overlap.ar.light", { regions: two }, [{ x: 100, y: 100 }, { x: 124, y: 100 }]).join(), /overlap.ar.light: marker 2: overlaps marker 1/);
    assert.match(check("clipped.en.dark", { regions: [box(0, 0, 100, 100)] }, [{ x: 5, y: 30 }]).join(), /marker 1: outside the image/);
    assert.match(check("missing", { regions }, []).join(), /missing: 0 markers rendered for 1/);
    assert.deepEqual(check("unmarked", { regions: [] }, []), []);
});

test("the dense top bar keeps every marker beside its own control, in English and Arabic", () => {
    const regions = [[22, 14, 40, 40], [76, 23.9, 154.3, 20.2], [244.3, 14, 391.3, 40], [649.6, 14, 40, 40], [697.6, 14, 40, 40],
        [745.6, 14, 78.4, 40], [832, 14, 40, 40], [880, 14, 40, 40]].map(([x, y, w, h]) => box(52 + x, 52 + y, 52 + x + w, 52 + y + h));
    const texts = [box(130, 76, 290, 96), box(330, 74, 680, 98)];
    const barStage = box(0, 0, 1056, 172), barView = box(40, 40, 1016, 132);
    for (const rtl of [false, true]) {
        const flip = b => rtl ? box(1056 - b.r, b.t, 1056 - b.l, b.b) : b;
        const input = { image: `topbar.${rtl ? "ar" : "en"}`, rtl, stage: barStage, view: barView, regions: regions.map(flip),
            obstacles: texts.map(flip), cropWidth: 952 };
        const { points, problems } = placeMarkers(input);
        assert.deepEqual(problems, []);
        points.forEach((p, i) => assert.ok(distanceToBox(p, input.regions[i]) <= MAX_DISTANCE, `marker ${i + 1} beside its control`));
        assert.deepEqual(validateMarkers({ ...input, texts: input.obstacles, markers: rendered(points) }), []);
    }
});

test("a status dot inside a marked list item: the item does not compete, its marker sits beside the dot, the item's in the gutter", () => {
    const item = box(46, 80, 434, 192), dot = box(77, 93, 86, 102), other = box(46, 192, 434, 243);
    const texts = [box(66, 90, 76, 104), box(92, 88, 330, 106), box(92, 112, 140, 130), box(92, 136, 400, 180), box(66, 205, 330, 230)];
    const pieces = [texts.slice(0, 4), [], [texts[4]]];
    const { points, problems } = placeMarkers({ image: "picker.en.light", rtl: false, stage: box(0, 0, 480, 290), view: box(40, 40, 440, 250),
        regions: [item, dot, other], pieces, obstacles: texts, lines: [97, 97, 217] });
    assert.deepEqual(problems, []);
    assert.ok(points[0].x < item.l, "the item's marker in the gutter before the item");
    assert.ok(distanceToBox(points[1], dot) <= MAX_DISTANCE, "the dot's marker beside the dot");
    assert.ok(points[0].y >= item.t && points[0].y <= item.b && Math.hypot(points[0].x - points[1].x, points[0].y - points[1].y) >= 28);
});

test("where every place touches a control, a marker may cover a card's empty part, never its text", () => {
    // A row of buttons between a card (a large control) and a line of text.
    const card = box(82, 1300, 360, 1429), cardText = box(100, 1380, 170, 1418);
    const button = box(212, 1437, 332, 1469), buttonText = box(230, 1445, 315, 1461), sources = box(76, 1437, 207, 1469);
    const metrics = box(82, 1472, 557, 1488);
    const input = { image: "answer.en.light", rtl: false, stage: box(0, 0, 700, 1530), view: box(40, 40, 654, 1490),
        regions: [card, sources, button, metrics], obstacles: [card, cardText, sources, buttonText, metrics],
        texts: [cardText, buttonText, metrics], pieces: [[card], [sources], [buttonText], [metrics]],
        textPieces: [[cardText], [], [buttonText], [metrics]], lines: [1399, 1453, 1453, 1480] };
    const { points } = placeMarkers(input);
    const p = points[2];
    assert.ok(p, "the button gets a place");
    assert.ok(distanceToBox(p, button) <= MAX_DISTANCE);
    assert.ok(clearOf(p, [cardText, buttonText, metrics]));
});

test("with leader lines every marker keeps room for a short line to its element, across no text", () => {
    const stage = box(0, 0, 600, 300), view = box(40, 40, 560, 260);
    const buttons = [box(300, 120, 330, 146), box(334, 120, 364, 146)];
    const texts = [box(200, 126, 290, 140), box(370, 126, 480, 140), ...buttons];
    const { points, problems } = placeMarkers({ image: "row.en.light", rtl: false, stage, view, regions: buttons, obstacles: texts, leaders: true });
    assert.deepEqual(problems, []);
    points.forEach((p, i) => {
        const line = leaderOf(p, buttons[i]);
        assert.ok(line.length >= LEADER_MIN, `marker ${i + 1}: a line of ${line.length.toFixed(1)} px`);
        assert.equal(leaderProblem(line, i, { obstacles: texts, rings: [], regions: buttons, targets: buttons }), null);
    });
});

test("the check fails a marker without a line, with a line across text, or with a line that does not reach its element", () => {
    const stage = box(0, 0, 400, 200), region = box(200, 80, 260, 100);
    const markers = [{ x: 170, y: 90, radius: MARKER_RADIUS }];
    const base = { image: "line.en.light", rtl: false, stage, regions: [region], texts: [], targets: [region], rings: [] };
    assert.ok(validateMarkers({ ...base, markers, leaders: [null] }).some(p => p.includes("has no line")));
    const good = { x1: 184, y1: 90, x2: 200, y2: 90 };
    assert.deepEqual(validateMarkers({ ...base, markers, leaders: [good] }), []);
    assert.ok(validateMarkers({ ...base, markers, leaders: [good], texts: [box(188, 86, 195, 94)] }).some(p => p.includes("across text")));
    assert.ok(validateMarkers({ ...base, markers, leaders: [{ ...good, x2: 192 }] }).some(p => p.includes("does not end at its element")));
});

// The relaxed second pass (longer labels of a translation): only when the first pass leaves a marker without a place.
const tile = (l, label, value) => ({ region: box(l, 410, l + 192, 445), label: box(l, 410, label, 427), value: box(l, 428, value, 445) });
const tiles = [tile(58, 150, 235), tile(265, 367, 423), tile(471, 560, 650), tile(678, 800, 870)];

test("relaxed: a value that fills its column lets the marker after the label draw its line to the label's end", () => {
    // A row of four value tiles (the model card in French) between a field above and a row below.
    const texts = tiles.flatMap(t => [t.label, t.value]).concat([box(58, 336, 871, 400), box(58, 452, 700, 470)]);
    const region = tiles[1].region, target = box(265, 410, 423, 445);
    const input = { regions: [region], targets: [target], contents: [target], spans: [{ l: 265, r: 367 }], lines: [418.5], obstacles: texts,
        leaders: true, cropWidth: 900 };
    const { points, problems, relaxed } = place("tiles.fr.light", input);
    assert.deepEqual(problems, []);
    assert.equal(relaxed, true, "the first pass found no place");
    const [p] = points;
    assert.ok(p.x > 423 && p.x < 471 && Math.abs(p.y - 418.5) < 0.01, "after the label, past the value, before the next column");
    const line = leaderOf(p, p.to);
    assert.ok(line.length >= LEADER_MIN && Math.abs(line.x2 - 372) < 1, "the line ends just after the label");
    assert.deepEqual(validateMarkers({ image: "tiles.fr.light", rtl: false, stage, regions: [region], texts, targets: [target],
        markers: rendered(points), leaders: [line], relaxed: true }), []);
    // An image that the first pass places is not relaxed.
    assert.equal(place("tiles.en.light", { ...input, obstacles: tiles.flatMap(t => [t.label, t.value]) }).relaxed, false);
});

test("relaxed: a line may cross the empty part of another marked box and an enclosing ring, never text", () => {
    const own = box(100, 300, 300, 330);
    // Another marked element: a full-width line whose text ends at 200.
    const wide = box(60, 250, 900, 270), wideText = box(60, 250, 200, 266);
    const down = { x1: 600, y1: 230, x2: 600, y2: 296, length: 50 };
    const plain = { obstacles: [wideText], rings: [], regions: [wide, own], targets: [wide, own] };
    assert.equal(leaderProblem(down, 1, plain), "line across another element");
    assert.equal(leaderProblem(down, 1, { ...plain, relaxed: true }), null);
    const throughText = { x1: 150, y1: 230, x2: 150, y2: 296, length: 50 };
    assert.equal(leaderProblem(throughText, 1, { ...plain, relaxed: true }), "line across text");
    // The section around it, its ring drawn apart from the element's own ring: crossing it is refused, then allowed when relaxed.
    const section = box(60, 240, 900, 330), sectionRing = box(60, 240, 900, 296);
    const fromGutter = { x1: 20, y1: 315, x2: 95, y2: 315, length: 50 };
    const ringed = { obstacles: [], rings: [sectionRing, box(95, 298, 305, 335)], regions: [section, own], targets: [sectionRing, own] };
    const crossing = { ...fromGutter, y1: 290, y2: 300, x2: 95 };
    assert.equal(leaderProblem(crossing, 1, ringed), "line across a ring");
    assert.equal(leaderProblem(crossing, 1, { ...ringed, relaxed: true }), null);
});
