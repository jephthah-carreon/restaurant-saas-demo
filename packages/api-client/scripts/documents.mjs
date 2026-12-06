import { readFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import openapiTS, { astToString } from 'openapi-typescript';

const packageRoot = resolve(import.meta.dirname, '..');
const documentsDir = resolve(packageRoot, '../../apps/api/openapi');

export const documents = ['storefront', 'backoffice', 'platform'].map((name) => ({
  name,
  source: resolve(documentsDir, `openapi_${name}.json`),
  output: resolve(packageRoot, `src/generated/${name}.ts`),
}));

export async function generateTypes(source) {
  const ast = await openapiTS(pathToFileURL(source));
  const banner = `// Generated from apps/api/openapi by openapi-typescript. Run \`pnpm api-client:generate\`; don't edit.\n\n`;
  return banner + astToString(ast);
}

export async function isCurrent({ source, output }) {
  const [expected, actual] = await Promise.all([
    generateTypes(source),
    readFile(output, 'utf8').catch(() => null),
  ]);
  return expected === actual;
}
