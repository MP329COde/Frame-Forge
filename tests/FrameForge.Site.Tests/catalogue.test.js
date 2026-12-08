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
    listeners: {},
    addEventListener(event, callback) { this.listeners[event] = callback; },
    dispatch(event) { this.listeners[event](); }
  });
  const search = control("");
  const category = control("");
  const sort = control("name-asc");
  const cards = [
    { dataset: { name: "Zulu", search: "Zulu JS Web", category: "Web" } },
    { dataset: { name: "Éclair", search: "Éclair JS Web", category: "Web" } },
    { dataset: { name: "Eclair", search: "Eclair Rust Desktop", category: "Desktop" } },
    { dataset: { name: "Alpha", search: "Alpha JS Web", category: "Web" } }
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
    "[data-catalog-search]": search,
    "[data-catalog-category]": category,
    "[data-catalog-sort]": sort,
    "[data-catalog-list]": list,
    "[data-catalog-count]": count,
    "[data-catalog-empty]": empty
  };
  vm.runInNewContext(script, {
    document: { querySelector: selector => elements[selector] || null },
    fetch: () => { throw new Error("Unexpected network request"); }
  });
  return { search, category, sort, cards, list, count, empty };
}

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
  const { search, category, sort, cards, list, count, empty } = catalogue();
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
});

test("does nothing on pages without catalogue controls", () => {
  assert.doesNotThrow(() => vm.runInNewContext(script, {
    document: { querySelector: () => null }
  }));
});
