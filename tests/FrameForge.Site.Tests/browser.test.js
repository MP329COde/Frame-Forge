"use strict";

const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
const http = require("node:http");
const os = require("node:os");
const path = require("node:path");
const { after, before, test } = require("node:test");
const { chromium } = require("playwright");

const repositoryRoot = path.resolve(__dirname, "../..");
let temporaryRoot;
let siteRoot;
let server;
let browser;
let origin;

before(async () => {
  temporaryRoot = fs.mkdtempSync(path.join(os.tmpdir(), "frameforge-site-browser-"));
  siteRoot = path.join(temporaryRoot, "site");
  execFileSync(
    "dotnet",
    [
      "run",
      "--no-restore",
      "--project",
      path.join(repositoryRoot, "src", "FrameForge.Site", "FrameForge.Site.csproj"),
      "--",
      "--output",
      siteRoot
    ],
    { cwd: repositoryRoot, encoding: "utf8" }
  );

  server = http.createServer((request, response) => {
    const requestUrl = new URL(request.url, "http://127.0.0.1");
    const relativePath = decodeURIComponent(requestUrl.pathname).slice(1).replace(/\/$/, "");
    const requestedPath = path.resolve(siteRoot, relativePath || "index.html");
    if (requestedPath !== siteRoot && !requestedPath.startsWith(siteRoot + path.sep)) {
      response.writeHead(403).end();
      return;
    }

    const filePath = requestUrl.pathname.endsWith("/") && relativePath !== ""
      ? path.join(requestedPath, "index.html")
      : requestedPath;
    fs.readFile(filePath, (error, content) => {
      if (error) {
        response.writeHead(404).end();
        return;
      }

      const contentType = {
        ".css": "text/css",
        ".html": "text/html",
        ".js": "text/javascript",
        ".svg": "image/svg+xml"
      }[path.extname(filePath)] ?? "application/octet-stream";
      response.writeHead(200, { "Content-Type": contentType, "X-Content-Type-Options": "nosniff" });
      response.end(content);
    });
  });
  await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
  origin = `http://127.0.0.1:${server.address().port}`;
  browser = await chromium.launch({ headless: true });
}, { timeout: 60_000 });

after(async () => {
  await browser?.close();
  if (server?.listening) {
    await new Promise((resolve, reject) => server.close(error => error ? reject(error) : resolve()));
  }
  if (temporaryRoot) {
    fs.rmSync(temporaryRoot, { recursive: true, force: true });
  }
});

test("catalogue fonctionne au clavier, en mobile, sans requête externe", async () => {
  const externalRequests = [];
  const page = await browser.newPage();
  page.on("request", request => {
    if (new URL(request.url()).origin !== origin) {
      externalRequests.push(request.url());
    }
  });
  await page.emulateMedia({ colorScheme: "dark" });
  await page.goto(`${origin}/catalogue/`);

  assert.equal(await page.locator("html").getAttribute("lang"), "fr");
  assert.equal(await page.locator(".brand-logo-dark").isVisible(), true);
  assert.equal(await page.locator(".brand-logo-light").isVisible(), false);
  assert.equal(await page.locator('link[rel="icon"]').getAttribute("href"), "../assets/frameforge-mark.svg");
  assert.equal(
    await page.locator('a[href="https://github.com/MP329COde/Frame-Forge"]').count(),
    1
  );

  await page.locator("[data-catalog-search]").fill("aucun résultat possible");
  assert.equal(await page.locator("[data-catalog-count]").textContent(), "0 résultats");
  assert.equal(await page.locator("[data-catalog-empty]").isVisible(), true);

  await page.getByRole("button", { name: "Basculer entre le thème clair et sombre" }).focus();
  await page.keyboard.press("Enter");
  assert.equal(await page.locator("html").getAttribute("data-theme"), "light");
  assert.equal(await page.locator(".brand-logo-light").isVisible(), true);
  assert.equal(await page.locator(".brand-logo-dark").isVisible(), false);

  await page.setViewportSize({ width: 390, height: 844 });
  assert.equal(
    await page.locator(".site-header").evaluate(element => getComputedStyle(element).flexDirection),
    "column"
  );

  const localLinks = await page.locator("a[href]").evaluateAll(
    (links, base) => links.map(link => link.href).filter(href => new URL(href).origin === base),
    origin
  );
  for (const href of localLinks) {
    const response = await page.request.get(href);
    assert.ok(response.ok(), `Lien local non disponible : ${href}`);
  }

  const keyboardPage = await browser.newPage();
  await keyboardPage.goto(`${origin}/catalogue/`);
  await keyboardPage.keyboard.press("Tab");
  assert.equal(await keyboardPage.evaluate(() => document.activeElement?.classList.contains("brand")), true);
  await keyboardPage.keyboard.press("Enter");
  await keyboardPage.waitForURL(`${origin}/`);

  assert.deepEqual(externalRequests, []);
  await page.close();
  await keyboardPage.close();
});
