'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { reasonOf, decisionDoc } = require('./emit-duties.cjs');

test('a refusal keeps its reason: details.code first, else the message key, and an unknown message stops the emitter', () => {
  assert.equal(reasonOf({ line: 1, response: { error: 'x', details: { code: 'system_account' } } }).reason, 'system_account');
  assert.equal(reasonOf({ line: 1, response: { error: 'هذه الخطوة («المدير المالي») ليست من اختصاصك.' } }).reason, 'not_your_step');
  assert.equal(reasonOf({ line: 1, response: { error: 'لا يعتمد المستخدم مستندًا أنشأه بنفسه (فصل المهام). يعتمده شخص آخر.' } }).actor_bound, true);
  assert.throws(() => reasonOf({ line: 9, response: { error: 'رسالة لا يعرفها الجدول' } }), /line 9/);
});

test('decisions are approve/reject on a document, prepaid approval, custody close and a custody move decision', () => {
  assert.equal(decisionDoc({ do: 'ledger.journal_entry.approve', with: { document: '$j1' } }), 'j1');
  assert.equal(decisionDoc({ do: 'procurement.purchase_order.reject', with: { document: '$po' } }), 'po');
  assert.equal(decisionDoc({ do: 'ledger.prepaid_expense.approve', with: { prepaid: '$p' } }), 'p');
  assert.equal(decisionDoc({ do: 'custody.account.close', with: { custody: '$c' } }), 'c');
  assert.equal(decisionDoc({ do: 'custody.move.decide', with: { move: '$m', decision: 'approve' } }), 'm');
  assert.equal(decisionDoc({ do: 'ledger.journal_entry.submit', with: { document: '$j1' } }), null);
  assert.equal(decisionDoc({ do: 'approvals.delegation.create', with: {} }), null);
});
