import { createConfig } from '@demo/config/eslint';

export default [
  { ignores: ['packages/config/test/fixtures/**'] },
  ...createConfig({ tsconfigRootDir: import.meta.dirname }),
];
