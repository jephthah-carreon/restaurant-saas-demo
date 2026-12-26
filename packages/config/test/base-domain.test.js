import assert from 'node:assert/strict';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterEach, beforeEach, test } from 'node:test';
import { readBaseDomain } from '../vite/base-domain.js';

const saved = process.env.APP_BASE_DOMAIN;
let folder;

beforeEach(async () => {
  delete process.env.APP_BASE_DOMAIN;
  folder = await mkdtemp(join(tmpdir(), 'base-domain-'));
});

afterEach(async () => {
  delete process.env.APP_BASE_DOMAIN;
  if (saved !== undefined) {
    process.env.APP_BASE_DOMAIN = saved;
  }
  await rm(folder, { recursive: true });
});

test('the base domain comes from .env, as Compose reads it', async () => {
  await writeFile(join(folder, '.env'), 'APP_BASE_DOMAIN=demo.test\n');

  assert.equal(readBaseDomain(folder), 'demo.test');
});

test('a value in the shell comes first', async () => {
  await writeFile(join(folder, '.env'), 'APP_BASE_DOMAIN=demo.test\n');
  process.env.APP_BASE_DOMAIN = 'shell.test';

  assert.equal(readBaseDomain(folder), 'shell.test');
});

test('without a value it is demo.localhost', async () => {
  assert.equal(readBaseDomain(folder), 'demo.localhost');
  await writeFile(join(folder, '.env'), 'APP_BASE_DOMAIN=\n');
  assert.equal(readBaseDomain(folder), 'demo.localhost');
});
