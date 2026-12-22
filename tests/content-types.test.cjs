// Chạy: node tests/content-types.test.cjs
const assert = require("node:assert/strict");
const parse = require("../extension/content-types.js");
const vectors = require("./vectors.json");

for (const v of vectors) {
  const actual = parse(v.text, v.product);
  assert.equal(actual.kind, v.kind, v.text);
  if ("summary" in v) assert.equal(actual.summary, v.summary, v.text);
  if ("openUrl" in v) assert.equal(actual.openUrl, v.openUrl, v.text);
  if ("warning" in v) assert.equal(actual.warning !== null, v.warning, v.text);
  if ("fields" in v) assert.deepEqual(actual.fields.map((f) => [f.label, f.value]), Object.entries(v.fields), v.text);
}
console.log(`ĐẠT: ${vectors.length} mẫu`);
