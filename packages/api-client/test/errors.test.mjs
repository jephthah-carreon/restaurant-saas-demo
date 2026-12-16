import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { problemCode } from '../src/errors.ts';

const documents = ['storefront', 'backoffice', 'platform'].map((name) =>
  JSON.parse(
    readFileSync(
      new URL(`../../../apps/api/openapi/openapi_${name}.json`, import.meta.url),
      'utf8',
    ),
  ),
);

test('every API document exports the same error codes', () => {
  const [first, ...rest] = documents.map((document) => document.components.schemas.ErrorCode.enum);
  assert.ok(first.includes('csrf.token_invalid'));
  for (const codes of rest) {
    assert.deepEqual(codes, first);
  }
});

test('problemCode reads the code of a problem and nothing else', () => {
  assert.equal(problemCode({ status: 403, code: 'permission.denied' }), 'permission.denied');
  assert.equal(problemCode({ status: 500 }), undefined);
  assert.equal(problemCode({ code: 42 }), undefined);
  assert.equal(problemCode(null), undefined);
  assert.equal(problemCode('permission.denied'), undefined);
});
