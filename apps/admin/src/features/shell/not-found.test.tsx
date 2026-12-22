import { screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { fullSession, open, serve } from '../../test/serve';

const wait = { timeout: 10_000 };

test('an address with no page says so inside the app and links home', async () => {
  serve({ 'GET /api/platform/auth/session': Response.json(fullSession) });
  open('/no-such-page');

  expect(await screen.findByRole('heading', { name: 'Page not found' }, wait)).toBeVisible();
  expect(screen.getByRole('navigation')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Go to the tenant list' })).toHaveAttribute('href', '/');
});
