import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fieldState, commandValues } from '../src/screen-engine/field-rules.ts';

const contract = JSON.parse(readFileSync(new URL('../../contracts/screens/workflow.decision.screen.json', import.meta.url)));
const field = name => contract.header[0].fields.find(field => field.name === name);

test('comment and amount change with the decision in the shared contract', () => {
  for (const [decision, comment, amount] of [
    ['approve', 'input', 'hidden'], ['approve_partial', 'required', 'required'],
    ['reject', 'required', 'hidden'], ['return', 'required', 'hidden']
  ]) {
    assert.equal(fieldState(contract, field('comment'), { decision }), comment);
    assert.equal(fieldState(contract, field('approvedAmount'), { decision }), amount);
  }
});

test('money text survives without floating-point conversion; hidden amounts do not leave the form', () => {
  const values = { decision: 'approve_partial', comment: 'مراجعة', approvedAmount: '9007199254740993.50' };
  assert.equal(commandValues(contract, values).approvedAmount, values.approvedAmount);
  assert.deepEqual(commandValues(contract, { ...values, decision: 'return' }), { decision: 'return', comment: values.comment });
});

test('the last matching rule wins and display-only values do not enter the command', () => {
  const rule = contract.fieldRules[0];
  const definition = { ...contract, fieldRules: [
    rule, { ...rule, state: 'highlight' }, { ...rule, state: 'display' }
  ] };
  const values = { decision: 'return', comment: 'مراجعة' };
  assert.equal(fieldState(definition, field('comment'), values), 'display');
  assert.deepEqual(commandValues(definition, values), { decision: 'return' });
});
