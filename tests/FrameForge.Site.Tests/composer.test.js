"use strict";

// Run with: node composer.test.js <generated-site>
const assert = require("node:assert/strict");
const fs = require("node:fs");
const test = require("node:test");
const vm = require("node:vm");
const path = require("node:path");

const root = process.argv[2];
const script = fs.readFileSync(path.join(root, "assets/composer.js"), "utf8");
const html = fs.readFileSync(path.join(root, "composer/index.html"), "utf8");
const decode = value => value.replace(/&#(\d+);/g, (_, code) => String.fromCodePoint(Number(code)))
  .replace(/&quot;/g, '"').replace(/&amp;/g, "&").replace(/&lt;/g, "<").replace(/&gt;/g, ">");

function composer(saved) {
  const control = value => ({ value, checked: false, hidden: false, dataset: {} });
  const framework = control("asp-net-core");
  framework.options = [
    { value: "asp-net-core", dataset: { support: "Experimental" } },
    { value: "avalonia", dataset: { support: "Experimental" } },
    { value: "react", dataset: { support: "Experimental" } },
    { value: "vue", dataset: { support: "Reference", command: "npm create vue@latest" } }
  ];
  Object.defineProperty(framework, "selectedOptions", { get: () => framework.options.filter(option => option.value === framework.value) });
  const groups = [...html.matchAll(/<fieldset data-module-group="([^"]+)" data-baseline="([^"]+)" hidden>([\s\S]*?)<\/fieldset>/g)]
    .map(match => {
      const inputs = [...match[3].matchAll(/<input type="checkbox" value="([^"]+)" data-composer-module\s+data-resolution="([^"]+)"\s+data-pairs="([^"]+)">/g)]
        .map(item => ({ ...control(item[1]), dataset: { resolution: decode(item[2]), pairs: decode(item[3]) } }));
      return { dataset: { moduleGroup: match[1], baseline: decode(match[2]) }, inputs,
        querySelectorAll: () => inputs };
    });
  const system = control("macos");
  const name = control("demo");
  const directory = control(".");
  const networkOption = control("");
  const network = control("");
  const output = {};
  const copy = { disabled: true, addEventListener() {} };
  const message = {};
  const modulesMessage = {};
  const storageStatus = {};
  const elements = {
    "[data-composer-framework]": framework, "[data-composer-system]": system,
    "[data-composer-name]": name, "[data-composer-directory]": directory,
    "[data-network-option]": networkOption, "[data-composer-network]": network,
    "[data-composer-output]": output, "[data-composer-copy]": copy,
    "[data-composer-message]": message, "[data-composer-modules-message]": modulesMessage,
    "[data-composer-storage]": storageStatus
  };
  const listeners = {};
  const form = {
    querySelector: selector => elements[selector],
    querySelectorAll: selector => selector === "[data-module-group]" ? groups : groups.flatMap(group => group.inputs),
    addEventListener: (event, callback) => { listeners[event] = callback; }
  };
  let stored = saved ? JSON.stringify(saved) : null;
  const localStorage = { getItem: () => stored, setItem: (_, value) => { stored = value; } };
  vm.runInNewContext(script, {
    document: { querySelector: () => form }, localStorage,
    fetch: () => { throw new Error("Unexpected network request"); }
  });
  return { framework, system, name, directory, network, networkOption, groups, output, copy,
    message, modulesMessage, change: () => listeners.change(), stored: () => JSON.parse(stored) };
}

test("uses real compatible modules, quotes arguments, persists and clears incompatible choices", () => {
  const ui = composer();
  const asp = ui.groups.find(group => group.dataset.moduleGroup === "asp-net-core");
  const react = ui.groups.find(group => group.dataset.moduleGroup === "react");
  const db = asp.inputs.find(input => input.value === "db");
  assert.ok(db);
  db.checked = true;
  ui.directory.value = "d'ossier";
  ui.change();
  assert.match(ui.output.textContent, /--with 'db'/);
  assert.match(ui.output.textContent, /--dir 'd'\\''ossier'/);
  assert.deepEqual(ui.stored().modules, ["db"]);
  const restored = composer(ui.stored());
  assert.match(restored.output.textContent, /--with 'db'/);
  const stale = composer({ framework: "react", modules: ["db", "github-actions"], allowNetwork: true });
  assert.match(stale.output.textContent, /--with 'github-actions'/);
  assert.doesNotMatch(stale.output.textContent, /--with 'db'/);
  assert.doesNotMatch(ui.output.textContent, /--yes/);
  ui.system.value = "windows";
  ui.change();
  assert.match(ui.output.textContent, /--dir 'd''ossier'/);
  ui.framework.value = "react";
  ui.change();
  assert.equal(asp.hidden, true);
  assert.equal(db.checked, false);
  assert.equal(react.hidden, false);
  assert.equal(ui.output.textContent, "");
  ui.network.checked = true;
  react.inputs.find(input => input.value === "github-actions").checked = true;
  ui.change();
  assert.match(ui.output.textContent, /--with 'github-actions' --allow-network/);
  assert.doesNotMatch(ui.output.textContent, /--with 'db'/);
  ui.framework.value = "vue";
  ui.name.value = "invalid name";
  ui.change();
  assert.equal(ui.output.textContent, "npm create vue@latest");
  assert.equal(react.hidden, true);
  assert.deepEqual(ui.stored().modules, []);
});

test("blocks invalid input and reports Core resolution conflicts and automatic dependencies", () => {
  const ui = composer();
  const group = ui.groups.find(item => item.dataset.moduleGroup === "asp-net-core");
  const first = group.inputs[0];
  const second = group.inputs[1];
  const resolution = JSON.parse(first.dataset.resolution);
  resolution.Modules.push("dependency");
  resolution.ResolvedModules.push({ Id: "dependency", RequiredBy: [first.value] });
  first.dataset.resolution = JSON.stringify(resolution);
  first.dataset.pairs = JSON.stringify([{ id: second.value, issues: ["Conflit entre modules."] }]);
  first.checked = true;
  ui.change();
  assert.match(ui.modulesMessage.textContent, new RegExp(`dependency \\(requis par ${first.value}\\)`));
  second.checked = true;
  ui.change();
  assert.equal(ui.output.textContent, "");
  assert.equal(ui.copy.disabled, true);
  assert.match(ui.modulesMessage.textContent, /Conflit/);
  second.checked = false;
  ui.name.value = "invalid name";
  ui.change();
  assert.equal(ui.copy.disabled, true);
  ui.name.value = "demo";
  ui.directory.value = "bad\npath";
  ui.change();
  assert.equal(ui.copy.disabled, true);
});
