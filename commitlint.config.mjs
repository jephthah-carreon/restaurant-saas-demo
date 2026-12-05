export default {
  extends: ['@commitlint/config-conventional'],
  rules: {
    'scope-empty': [2, 'never'],
    'scope-enum': [
      2,
      'always',
      [
        'admin',
        'api',
        'backoffice',
        'ci',
        'db',
        'deps',
        'docs',
        'infra',
        'landing',
        'storefront',
        'test',
        'ui',
        'worker',
      ],
    ],
  },
};
