import assert from 'node:assert/strict';
import { test } from 'node:test';
import { safeNextPath } from '../src/demo.ts';

test('a path on this host is kept', () => {
  assert.equal(
    safeNextPath('/manage/orders?store=chicago#top', '/manage/'),
    '/manage/orders?store=chicago#top',
  );
});

test('anything that could leave the host gets the fallback', () => {
  for (const next of [
    undefined,
    '',
    'manage',
    'https://evil.example/',
    '//evil.example/',
    '/\\evil.example/',
    '/\nhttps://evil.example',
    '/\t/evil.example',
    42,
  ]) {
    assert.equal(safeNextPath(next, '/manage/'), '/manage/', JSON.stringify(next));
  }
});
