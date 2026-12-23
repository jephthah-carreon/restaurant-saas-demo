import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { chicago, open, owner, problem, serve } from '../test/serve';

test('a page that was refused is read again when the person comes back to it', async () => {
  localStorage.clear();
  vi.spyOn(console, 'error').mockImplementation(() => {});
  const taxes = Response.json({
    storeId: chicago.id,
    storeName: 'Chicago',
    pricesIncludeTax: false,
    today: '2026-12-23',
    notice: 'Demo rates, not tax advice.',
    taxes: [],
    presets: [],
    canChange: true,
    readOnlyReason: null,
    etag: '"1"',
  });
  serve({
    'GET /api/backoffice/me': Response.json({
      ...owner,
      stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
    }),
    [`GET /api/backoffice/stores/${chicago.id}/taxes`]: [
      taxes,
      problem(403, 'permission.denied', { permission: 'settings.read' }),
      taxes,
    ],
  });
  const { queryClient } = open('/manage/settings/taxes');
  await screen.findByText('Demo rates, not tax advice.');
  void queryClient.invalidateQueries({ queryKey: ['taxes'] });
  const refused = { name: "You don't have access to this page" };
  await screen.findByRole('heading', refused);

  const navigation = within(screen.getByRole('navigation', { name: 'Back office' }));
  await userEvent.click(navigation.getByRole('link', { name: 'Home' }));
  await waitFor(() => expect(screen.queryByRole('heading', refused)).not.toBeInTheDocument());
  await userEvent.click(navigation.getByRole('link', { name: 'Taxes' }));

  expect(await screen.findByText('Demo rates, not tax advice.')).toBeVisible();
});
