"use strict";

// Run with: node catalogue.test.js <generated-site>/assets/site.js
const assert = require("node:assert/strict");
const fs = require("node:fs");
const test = require("node:test");
const vm = require("node:vm");

const script = fs.readFileSync(process.argv[2], "utf8");

function catalogue() {
  const control = value => ({
    value,
    textContent: "",
    attributes: {},
    listeners: {},
    addEventListener(event, callback) { this.listeners[event] = callback; },
    setAttribute(name, attributeValue) { this.attributes[name] = attributeValue; },
    dispatch(event) { this.listeners[event](); }
  });
  const themeToggle = control("");
  const search = control("");
  const category = control("");
  const language = control("");
  const sort = control("name-asc");
  const cards = [
    { dataset: { name: "Zulu", search: "Zulu JS Web", category: "Web", language: "JavaScript" } },
    { dataset: { name: "Éclair", search: "Éclair JS Web", category: "Web", language: "JavaScript" } },
    { dataset: { name: "Eclair", search: "Eclair Rust Desktop", category: "Desktop", language: "Rust" } },
    { dataset: { name: "Alpha", search: "Alpha JS Web", category: "Web", language: "JavaScript" } }
  ];
  const list = {
    children: [...cards],
    querySelectorAll() { return this.children; },
    appendChild(card) {
      this.children.splice(this.children.indexOf(card), 1);
      this.children.push(card);
    }
  };
  const count = {};
  const empty = {};
  const elements = {
    "[data-theme-toggle]": themeToggle,
    "[data-catalog-search]": search,
    "[data-catalog-category]": category,
    "[data-catalog-language]": language,
    "[data-catalog-sort]": sort,
    "[data-catalog-list]": list,
    "[data-catalog-count]": count,
    "[data-catalog-empty]": empty
  };
  const documentElement = { dataset: {} };
  vm.runInNewContext(script, {
    document: { documentElement, querySelector: selector => elements[selector] || null },
    window: { matchMedia: () => ({ matches: false }) },
    fetch: () => { throw new Error("Unexpected network request"); }
  });
  return { themeToggle, documentElement, search, category, language, sort, cards, list, count, empty };
}

test("supports a manual light and dark theme toggle", () => {
  const { themeToggle, documentElement } = catalogue();
  assert.equal(documentElement.dataset.theme, "dark");
  assert.equal(themeToggle.textContent, "Passer au thème clair");
  assert.equal(themeToggle.attributes["aria-pressed"], "false");
  themeToggle.dispatch("click");
  assert.equal(documentElement.dataset.theme, "light");
  assert.equal(themeToggle.textContent, "Passer au thème sombre");
  assert.equal(themeToggle.attributes["aria-pressed"], "true");
  themeToggle.dispatch("click");
  assert.equal(documentElement.dataset.theme, "dark");
});

test("sorts in both directions with stable ties without replacing cards", () => {
  const { sort, cards, list, count } = catalogue();
  assert.deepEqual(list.children, [cards[3], cards[1], cards[2], cards[0]]);
  assert.equal(count.textContent, "4 résultats");
  sort.value = "name-desc";
  sort.dispatch("change");
  assert.deepEqual(list.children, [cards[0], cards[1], cards[2], cards[3]]);
  sort.value = "name-asc";
  sort.dispatch("change");
  assert.deepEqual(list.children, [cards[3], cards[1], cards[2], cards[0]]);
});

test("keeps search and category filters, count and empty state while sorting", () => {
  const { search, category, language, sort, cards, list, count, empty } = catalogue();
  category.value = "Web";
  category.dispatch("change");
  search.value = " js ";
  search.dispatch("input");
  sort.value = "name-desc";
  sort.dispatch("change");
  assert.deepEqual(list.children.filter(card => !card.hidden), [cards[0], cards[1], cards[3]]);
  assert.equal(count.textContent, "3 résultats");
  assert.equal(empty.hidden, true);
  search.value = "zulu";
  search.dispatch("input");
  assert.equal(count.textContent, "1 résultat");
  assert.deepEqual(list.children.filter(card => !card.hidden), [cards[0]]);
  search.value = "missing";
  search.dispatch("input");
  assert.equal(count.textContent, "0 résultats");
  assert.equal(empty.hidden, false);
  search.value = "";
  category.value = "";
  category.dispatch("change");
  assert.deepEqual(list.children, [cards[0], cards[1], cards[2], cards[3]]);
  assert.equal(count.textContent, "4 résultats");
  assert.equal(empty.hidden, true);
  language.value = "Rust";
  language.dispatch("change");
  assert.deepEqual(list.children.filter(card => !card.hidden), [cards[2]]);
  assert.equal(count.textContent, "1 résultat");
  language.value = "";
  language.dispatch("change");
  assert.equal(count.textContent, "4 résultats");
});

test("does nothing on pages without catalogue controls", () => {
  assert.doesNotThrow(() => vm.runInNewContext(script, {
    document: { querySelector: () => null }
  }));
});
