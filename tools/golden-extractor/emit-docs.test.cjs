'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { replaceBlock, block, BEGIN, END } = require('./emit-docs.cjs');

test('the marked block is replaced and the text around it stays', () => {
  const old = `# title\n\nhand text before\n\n${BEGIN}\nold table (with parentheses) and a.dot\n${END}\n\nhand text after\n`;
  const next = block(['| BR-X01 | new |']);
  const out = replaceBlock(old, next, 'intro');
  assert.ok(out.includes('| BR-X01 | new |'));
  assert.ok(!out.includes('old table'));
  assert.ok(out.startsWith('# title\n\nhand text before\n\n'));
  assert.ok(out.endsWith('\nhand text after\n'));
  assert.equal(out.split(BEGIN).length, 2, 'exactly one block');
});

test('a second run changes nothing', () => {
  const next = block(['| BR-X01 | a |']);
  const once = replaceBlock(`x\n\n${BEGIN}\nold\n${END}\n`, next, '');
  assert.equal(replaceBlock(once, next, ''), once);
});

test('CRLF files keep working', () => {
  const old = `a\r\n${BEGIN}\r\nSTALE\r\n${END}\r\nb\r\n`;
  const out = replaceBlock(old, block(['| r |']), '');
  assert.ok(out.includes('| r |') && !out.includes("STALE") && out.endsWith('b\r\n'));
});

test('a document without the block gets the intro and the block appended', () => {
  const out = replaceBlock('# doc\n', block(['| r |']), '## intro');
  assert.match(out, /^# doc\n\n## intro\n\n<!-- golden-rules:begin/);
});

test('a begin marker without an end marker is an error, not a silent no-op', () => {
  assert.throws(() => replaceBlock(`x ${BEGIN} y`, block([]), ''));
});
