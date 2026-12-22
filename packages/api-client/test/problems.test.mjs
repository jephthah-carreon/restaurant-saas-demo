import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fieldErrors, isProblem } from '../src/problems.ts';

test('fieldErrors keeps the first message for each field, named as the form names it', () => {
  assert.deepEqual(
    fieldErrors({
      status: 400,
      errors: { Email: ['Enter an email.', 'Too long.'], code: ['Required.'] },
    }),
    { email: 'Enter an email.', code: 'Required.' },
  );
});

test('fieldErrors finds nothing in a body that is not a validation problem', () => {
  assert.deepEqual(fieldErrors({ status: 401, code: 'auth.sign_in_failed' }), {});
  assert.deepEqual(fieldErrors({ errors: { email: [] } }), {});
  assert.deepEqual(fieldErrors({ errors: 'nope' }), {});
  assert.deepEqual(fieldErrors(null), {});
  assert.deepEqual(fieldErrors(undefined), {});
});

test('isProblem matches a problem by its code', () => {
  assert.equal(
    isProblem({ status: 403, code: 'auth.step_up_required' }, 'auth.step_up_required'),
    true,
  );
  assert.equal(
    isProblem({ status: 403, code: 'permission.denied' }, 'auth.step_up_required'),
    false,
  );
  assert.equal(isProblem(undefined, 'auth.step_up_required'), false);
});

test('nested field names start lower case at every level', () => {
  assert.deepEqual(
    fieldErrors({
      errors: { 'Options[1].PriceDelta': ['Enter a price.'], Name: ['Enter a name.'] },
    }),
    { 'options[1].priceDelta': 'Enter a price.', name: 'Enter a name.' },
  );
});
