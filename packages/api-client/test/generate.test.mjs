import assert from 'node:assert/strict';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { documents, generateTypes, isCurrent } from '../scripts/documents.mjs';

test('the committed client matches every OpenAPI document', async () => {
  for (const document of documents) {
    assert.ok(await isCurrent(document), `${document.name} is stale`);
  }
});

test('a new endpoint in a document makes the committed client stale', async (t) => {
  const storefront = documents.find(({ name }) => name === 'storefront');
  const changed = JSON.parse(await readFile(storefront.source, 'utf8'));
  changed.paths['/api/storefront/{storeSlug}/menu'] = {
    get: {
      parameters: [{ name: 'storeSlug', in: 'path', required: true, schema: { type: 'string' } }],
      responses: { 200: { description: 'OK' } },
    },
  };
  const dir = await mkdtemp(join(tmpdir(), 'api-client-'));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const source = join(dir, 'openapi_storefront.json');
  await writeFile(source, JSON.stringify(changed));

  assert.equal(await isCurrent({ ...storefront, source }), false);
  assert.match(await generateTypes(source), /"\/api\/storefront\/\{storeSlug\}\/menu"/);
});
