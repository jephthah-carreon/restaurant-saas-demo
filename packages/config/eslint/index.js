import js from '@eslint/js';
import boundaries from 'eslint-plugin-boundaries';
import jsxA11y from 'eslint-plugin-jsx-a11y-x';
import reactHooks from 'eslint-plugin-react-hooks';
import globals from 'globals';
import tseslint from 'typescript-eslint';

const appWrapper = (folder) => `**/apps/*/src/lib/${folder}/**`;
const uiWrapper = (folder) => `**/packages/ui/src/lib/${folder}/**`;

const wrappedVendors = [
  {
    folder: 'payments',
    wrappers: [appWrapper('payments'), uiWrapper('payments')],
    source: String.raw`^@stripe\/`,
    message: 'Stripe is only imported inside src/lib/payments (D22.2).',
  },
  {
    folder: 'realtime',
    wrappers: [appWrapper('realtime'), uiWrapper('realtime')],
    source: String.raw`^@microsoft\/signalr(\/|$)`,
    message: 'SignalR is only imported inside src/lib/realtime (D22.2).',
  },
  {
    folder: 'human-check',
    wrappers: [appWrapper('human-check'), uiWrapper('human-check')],
    // Not a relative path, so the wrapper itself may be named for it.
    source: String.raw`^(?!\.).*turnstile`,
    message: 'Turnstile is only imported inside src/lib/human-check (D22.2).',
  },
  {
    folder: 'charts',
    wrappers: [uiWrapper('charts')],
    source: String.raw`^recharts(\/|$)`,
    message: 'Recharts is only imported inside packages/ui/src/lib/charts (D22.2).',
  },
  {
    folder: 'dnd',
    wrappers: [uiWrapper('dnd')],
    source: String.raw`^@dnd-kit\/`,
    message: 'dnd-kit is only imported inside packages/ui/src/lib/dnd (D22.2).',
  },
];

const otherVendors = (allowedFolder) =>
  wrappedVendors.filter((vendor) => vendor.folder !== allowedFolder);

const vendorRules = (allowedFolder) => ({
  'no-restricted-imports': [
    'error',
    {
      patterns: otherVendors(allowedFolder).map(({ source, message }) => ({
        regex: source,
        message,
      })),
    },
  ],
  'no-restricted-syntax': [
    'error',
    ...otherVendors(allowedFolder).map(({ source, message }) => ({
      selector: `ImportExpression:matches([source.value=/${source}/], [source.quasis.0.value.raw=/${source}/])`,
      message,
    })),
  ],
});

const sourceFiles = ['**/*.{ts,tsx}'];
const scriptFiles = ['**/*.{js,mjs,cjs}'];

export function createConfig({ tsconfigRootDir }) {
  return [
    {
      ignores: [
        '**/node_modules/**',
        '**/dist/**',
        '**/coverage/**',
        '**/bin/**',
        '**/obj/**',
        'packages/api-client/src/generated/**',
        '**/routeTree.gen.ts',
      ],
    },
    js.configs.recommended,
    ...tseslint.configs.recommendedTypeChecked,
    {
      languageOptions: {
        parserOptions: { projectService: true, tsconfigRootDir },
      },
    },
    {
      files: scriptFiles,
      ...tseslint.configs.disableTypeChecked,
      languageOptions: {
        ...tseslint.configs.disableTypeChecked.languageOptions,
        globals: globals.node,
      },
    },
    {
      files: sourceFiles,
      languageOptions: { globals: globals.browser },
      ...reactHooks.configs.flat.recommended,
    },
    { files: ['**/*.tsx'], ...jsxA11y.configs.recommended },
    {
      files: sourceFiles,
      plugins: { boundaries },
      settings: {
        'import/resolver': { node: { extensions: ['.js', '.ts', '.tsx'] } },
        'boundaries/elements': [
          { type: 'app', pattern: 'apps/*', capture: ['app'] },
          { type: 'ui', pattern: 'packages/ui' },
          { type: 'api-client', pattern: 'packages/api-client' },
        ],
      },
      rules: {
        'boundaries/dependencies': [
          'error',
          {
            default: 'allow',
            policies: [
              {
                from: { element: { type: 'ui' } },
                disallow: { to: { element: { types: ['app'] } } },
                message: 'packages/ui must not import app code (D22.1).',
              },
              {
                from: { element: { type: 'api-client' } },
                disallow: { to: { element: { types: ['app', 'ui'] } } },
                message: 'packages/api-client must not import app or UI code.',
              },
            ],
          },
        ],
      },
    },
    {
      files: sourceFiles,
      rules: {
        '@typescript-eslint/only-throw-error': [
          'error',
          {
            allow: [{ from: 'package', package: '@tanstack/router-core', name: 'Redirect' }],
          },
        ],
      },
    },
    { files: sourceFiles, rules: vendorRules() },
    ...wrappedVendors.map(({ folder, wrappers }) => ({
      files: wrappers.map((wrapper) => `${wrapper}/*.{ts,tsx}`),
      rules: vendorRules(folder),
    })),
  ];
}
