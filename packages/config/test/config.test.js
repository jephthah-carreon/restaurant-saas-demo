import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { relative, resolve, sep } from 'node:path';
import { test } from 'node:test';
import { promisify } from 'node:util';
import { ESLint } from 'eslint';
import { createConfig } from '../eslint/index.js';

const repoRoot = resolve(import.meta.dirname, '../../..');
const fixtures = resolve(import.meta.dirname, 'fixtures');

const expectedRules = {
  'apps/storefront/src/Checkout.ts': ['no-restricted-imports'],
  'apps/storefront/src/ConditionalHook.tsx': ['react-hooks/rules-of-hooks'],
  'apps/storefront/src/DragDrop.ts': ['no-restricted-imports'],
  'apps/storefront/src/FloatingPromise.ts': ['@typescript-eslint/no-floating-promises'],
  'apps/storefront/src/HomePage.tsx': [],
  'apps/storefront/src/HumanCheck.ts': ['no-restricted-imports'],
  'apps/storefront/src/HumanCheckForm.ts': [],
  'apps/storefront/src/ImplicitAny.ts': [],
  'apps/storefront/src/LazyCheckout.ts': ['no-restricted-syntax'],
  'apps/storefront/src/LazyRealtime.ts': ['no-restricted-syntax'],
  'apps/storefront/src/MissingAlt.tsx': ['jsx-a11y-x/alt-text'],
  'apps/storefront/src/RealtimeProtocol.ts': ['no-restricted-imports'],
  'apps/storefront/src/RealtimeSubpath.ts': ['no-restricted-imports'],
  'apps/storefront/src/lib/charts/SalesChart.ts': ['no-restricted-imports'],
  'apps/storefront/src/lib/human-check/turnstile-check.ts': [],
  'apps/storefront/src/lib/payments/Realtime.ts': ['no-restricted-imports'],
  'apps/storefront/src/lib/payments/stripe.ts': [],
  'packages/ui/src/Button.tsx': [],
  'packages/ui/src/ImportsApp.tsx': ['boundaries/dependencies'],
  'packages/ui/src/lib/charts/LineChart.ts': [],
  'vendors.d.ts': [],
};

test('each fixture reports exactly its expected ESLint rules', async () => {
  const eslint = new ESLint({
    cwd: repoRoot,
    overrideConfigFile: true,
    overrideConfig: createConfig({ tsconfigRootDir: repoRoot }),
    ignore: false,
  });
  const results = await eslint.lintFiles([fixtures]);
  const actual = Object.fromEntries(
    results.map((result) => [
      relative(fixtures, result.filePath).split(sep).join('/'),
      result.messages.map((message) => message.ruleId ?? message.message),
    ]),
  );
  assert.deepEqual(actual, expectedRules);
});

test('the strict tsconfig rejects an implicit any and nothing else', async () => {
  const tsc = resolve(import.meta.dirname, '../node_modules/typescript/bin/tsc');
  const run = promisify(execFile)(process.execPath, [tsc, '-p', fixtures, '--pretty', 'false']);
  const error = await run.then(
    () => assert.fail('type check passed'),
    (failure) => failure,
  );
  const diagnostics = error.stdout.trim().split('\n');
  assert.equal(diagnostics.length, 1, error.stdout);
  assert.match(diagnostics[0], /ImplicitAny\.ts\(1,24\): error TS7006/);
});
