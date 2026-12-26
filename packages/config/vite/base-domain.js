import { resolve } from 'node:path';
import { loadEnv } from 'vite';

const repoRoot = resolve(import.meta.dirname, '../../..');
const name = 'APP_BASE_DOMAIN';

/** The base domain of the app hosts, from the shell or the repository's `.env`, as Compose reads it. */
export function readBaseDomain(folder = repoRoot) {
  return loadEnv('development', folder, name)[name] || 'demo.localhost';
}
