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
  const options = [...html.matchAll(/<option value="([^"]+)"\s+data-support="([^"]+)"\s+data-cli-generation="([^"]+)"\s+data-requires-network="([^"]+)">/g)]
    .map(match => ({
      value: decode(match[1]),
      dataset: { support: match[2], cliGeneration: match[3], requiresNetwork: match[4] }
    }));
  const framework = control(options.find(option => option.dataset.cliGeneration === "true")?.value ?? options[0]?.value);
  framework.options = options;
  Object.defineProperty(framework, "selectedOptions", { get: () => framework.options.filter(option => option.value === framework.value) });
  const groups = [...html.matchAll(/<fieldset data-module-group="([^"]+)" data-baseline="([^"]+)"\s+data-network-modules="([^"]+)" hidden>([\s\S]*?)<\/fieldset>/g)]
    .map(match => {
      const inputs = [...match[4].matchAll(/<input type="checkbox" value="([^"]+)" data-composer-module\s+data-resolution="([^"]+)"\s+data-pairs="([^"]+)">/g)]
        .map(item => ({ ...control(item[1]), dataset: { resolution: decode(item[2]), pairs: decode(item[3]) } }));
      return { dataset: { moduleGroup: match[1], baseline: decode(match[2]), networkModules: decode(match[3]) }, inputs,
        querySelectorAll: () => inputs };
    });
  const prerequisitePanels = [...html.matchAll(/<section data-composer-prerequisites="([^"]+)" hidden>/g)]
    .map(match => ({ dataset: { composerPrerequisites: match[1] }, hidden: true }));
  const system = control("macos");
  const name = control("projet-site");
  const directory = control(".");
  const networkOption = control("");
  const network = control("");
  const output = {};
  const systemStatus = {};
  const copy = { disabled: true, addEventListener() {} };
  const message = {};
  const modulesMessage = {};
  const storageStatus = {};
  const elements = {
    "[data-composer-framework]": framework, "[data-composer-system]": system,
    "[data-composer-os-status]": systemStatus,
    "[data-composer-name]": name, "[data-composer-directory]": directory,
    "[data-network-option]": networkOption, "[data-composer-network]": network,
    "[data-composer-output]": output, "[data-composer-copy]": copy,
    "[data-composer-message]": message, "[data-composer-modules-message]": modulesMessage,
    "[data-composer-storage]": storageStatus
  };
  const listeners = {};
  const form = {
    querySelector: selector => elements[selector],
    querySelectorAll: selector => selector === "[data-module-group]" ? groups
      : selector === "[data-composer-prerequisites]" ? prerequisitePanels
        : groups.flatMap(group => group.inputs),
    addEventListener: (event, callback) => { listeners[event] = callback; }
  };
  let stored = saved ? JSON.stringify(saved) : null;
  const localStorage = { getItem: () => stored, setItem: (_, value) => { stored = value; } };
  vm.runInNewContext(script, {
    document: { querySelector: () => form }, localStorage,
    fetch: () => { throw new Error("Unexpected network request"); }
  });
  return { framework, system, name, directory, network, networkOption, groups, prerequisitePanels, output, copy,
    message, systemStatus, modulesMessage, change: () => listeners.change(), stored: () => JSON.parse(stored) };
}

test("uses real compatible modules, quotes arguments, persists and clears incompatible choices", () => {
  const ui = composer();
  const asp = ui.groups.find(group => group.dataset.moduleGroup === "asp-net-core");
  const networkFramework = ui.framework.options.find(option => option.dataset.requiresNetwork === "true");
  const networkGroup = ui.groups.find(group => group.dataset.moduleGroup === networkFramework.value);
  const db = asp.inputs.find(input => input.value === "db");
  assert.ok(db);
  assert.ok(networkGroup.inputs.some(input => input.value === "github-actions"));
  db.checked = true;
  ui.directory.value = "d'ossier & $notes";
  ui.change();
  assert.match(ui.output.textContent, /--with 'db'/);
  assert.ok(ui.output.textContent.includes("--dir 'd'\\''ossier & $notes'"));
  assert.deepEqual(ui.stored().modules, ["db"]);
  const restored = composer(ui.stored());
  assert.match(restored.output.textContent, /--with 'db'/);
  const stale = composer({ framework: networkFramework.value, modules: ["db", "github-actions"], allowNetwork: true });
  assert.match(stale.output.textContent, /--with 'github-actions'/);
  assert.doesNotMatch(stale.output.textContent, /--with 'db'/);
  assert.doesNotMatch(ui.output.textContent, /--yes/);
  for (const [system, expected] of [
    ["windows", "--dir 'd''ossier & $notes'"],
    ["macos", "--dir 'd'\\''ossier & $notes'"],
    ["linux", "--dir 'd'\\''ossier & $notes'"]
  ]) {
    ui.system.value = system;
    ui.change();
    assert.ok(ui.output.textContent.includes(expected));
    const systemName = { windows: "Windows", macos: "macOS", linux: "Linux" }[system];
    assert.match(ui.systemStatus.textContent, new RegExp(`${systemName} : Non vérifié`));
    assert.equal(ui.prerequisitePanels.find(panel => panel.dataset.composerPrerequisites === "asp-net-core").hidden, false);
  }
  ui.framework.value = networkFramework.value;
  ui.change();
  assert.equal(asp.hidden, true);
  assert.equal(db.checked, false);
  assert.equal(networkGroup.hidden, false);
  assert.equal(ui.output.textContent, "");
  ui.network.checked = true;
  networkGroup.inputs.find(input => input.value === "github-actions").checked = true;
  ui.change();
  assert.match(ui.output.textContent, /--with 'github-actions' --allow-network/);
  assert.doesNotMatch(ui.output.textContent, /--with 'db'/);
  const referenceFramework = ui.framework.options.find(option => option.dataset.cliGeneration === "false");
  ui.framework.value = referenceFramework.value;
  ui.name.value = "invalid name";
  ui.change();
  assert.equal(ui.output.textContent, "");
  assert.match(ui.message.textContent, /Non vérifié/);
  assert.equal(ui.copy.disabled, true);
  assert.equal(networkGroup.hidden, true);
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
  ui.name.value = "site-test";
  ui.directory.value = "bad\npath";
  ui.change();
  assert.equal(ui.copy.disabled, true);
});

test("generates only recipe-backed commands for supported shells and marks reference systems unverified", () => {
  for (const system of ["windows", "macos", "linux"]) {
    const seed = composer();
    const supportedFrameworks = seed.framework.options.filter(option => option.dataset.cliGeneration === "true");
    for (const option of supportedFrameworks) {
      const frameworkId = option.value;
      const ui = composer();
      ui.system.value = system;
      ui.framework.value = frameworkId;
      if (option.dataset.requiresNetwork === "true") ui.network.checked = true;
      ui.change();
      assert.match(ui.output.textContent, new RegExp(`--template '${frameworkId}'`));
      assert.equal(ui.copy.disabled, false);
      const systemName = { windows: "Windows", macos: "macOS", linux: "Linux" }[system];
      assert.match(ui.systemStatus.textContent, new RegExp(`${systemName} : Non vérifié`));
      assert.match(ui.message.textContent, option.dataset.requiresNetwork === "true"
        ? /La recette déclare un accès réseau/
        : /Vérifiez les prérequis/);
    }

    const reference = composer();
    reference.system.value = system;
    reference.framework.value = reference.framework.options
      .find(option => option.dataset.cliGeneration === "false").value;
    reference.change();
    assert.equal(reference.output.textContent, "");
    assert.equal(reference.copy.disabled, true);
    assert.match(reference.message.textContent, /Non vérifié/);
    const systemName = { windows: "Windows", macos: "macOS", linux: "Linux" }[system];
    assert.match(reference.systemStatus.textContent, new RegExp(`${systemName} : Non vérifié`));
  }
});
