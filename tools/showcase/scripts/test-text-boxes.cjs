// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// Runs the capture's text-box script (DocsShots.TextBoxesScript) on a small page in Chromium and prints the boxes it finds.
// Usage: node test-text-boxes.cjs tools/showcase/Docs/DocsShots.cs tools/showcase/bin/Release/net11.0/.playwright/package
const fs = require("fs");
const path = require("path");

const script = fs.readFileSync(process.argv[2], "utf8").split('TextBoxesScript = """')[1].split('""";')[0];
const { chromium } = require(path.resolve(process.argv[3]));
(async () => {
    const browser = await chromium.launch();
    const page = await browser.newPage();
    await page.setContent(`<body style="margin:0;font:16px sans-serif">
        <p style="margin:10px">Hello world</p>
        <input style="position:absolute;left:10px;top:60px;width:200px;padding:4px 8px" value="abc">
        <input style="position:absolute;left:10px;top:100px;width:200px;padding:4px 8px;direction:rtl" placeholder="مرحبا">
        <input type="password" style="position:absolute;left:10px;top:140px;width:200px" value="secret">
        <div style="position:absolute;left:10px;top:180px;height:20px;overflow:hidden;width:100px"><div style="height:40px"></div>hidden</div>
        <select style="position:absolute;left:300px;top:60px"><option>Choice one</option></select>
        <span style="position:absolute;left:300px;top:120px;width:80px;overflow:hidden;white-space:nowrap;text-overflow:ellipsis">A very long model name that is cut off</span>
    </body>`);
    console.log(JSON.stringify(await page.evaluate(([f, crop]) => (0, eval)(f)(document.body, crop), [script, [0, 0, 800, 600]])));
    console.log("expected: Hello world, abc, the right-aligned placeholder, the password dots, the select text, the cut-off name ending at x 380 (not beyond); nothing for 'hidden'");
    await browser.close();
})().catch(e => {
    console.error(e.message);
    process.exit(1);
});
