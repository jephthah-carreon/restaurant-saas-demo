import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const path = '/api/backoffice/settings/customer-details';
const off = { keepDays: null, canChange: true, readOnlyReason: null, etag: '"one"' };
const preview = {
  orders: 1204,
  placedBefore: '2026-09-26T01:00:00Z',
  nextAt: '2026-12-26T02:00:00Z',
};
const days = () => screen.findByLabelText('Days to keep them');

function page(routes: Parameters<typeof serve>[0] = {}) {
  const sent = serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json(off),
    [`GET ${path}/preview`]: Response.json(preview),
    [`PUT ${path}`]: Response.json({ ...off, keepDays: 90, etag: '"two"' }),
    ...routes,
  });
  open('/manage/settings/customer-details');
  return { user: userEvent.setup(), puts: () => sent.filter(({ method }) => method === 'PUT') };
}

async function turnOn(user: ReturnType<typeof userEvent.setup>, value = '90') {
  await user.click(await screen.findByRole('radio', { name: /Empty them after a while/ }));
  await user.clear(await days());
  await user.type(await days(), value);
  await user.click(screen.getByRole('button', { name: 'Save' }));
}

test('it says what will go and from when, and saves only once that is confirmed', async () => {
  const { user, puts } = page();
  expect(await screen.findByRole('radio', { name: /Keep them/ })).toBeChecked();

  await turnOn(user);
  const dialog = await screen.findByRole('dialog');
  expect(dialog).toHaveTextContent('1,204 orders');
  expect(dialog).toHaveTextContent('Sep 26, 2026');
  expect(dialog).toHaveTextContent('Dec 26, 2026');
  expect(dialog).toHaveTextContent('show as “Erased customer” in your list');
  expect(dialog).toHaveTextContent('can’t be undone');
  expect(puts()).toEqual([]);
  await user.click(within(dialog).getByRole('button', { name: 'Empty them and save' }));

  expect(await screen.findByText('Saved.')).toHaveFocus();
  expect(puts().map(({ body }) => body)).toEqual([{ keepDays: 90 }]);
  expect(await days()).toHaveValue('90');
});

test('cancelling saves nothing and keeps what was entered', async () => {
  const { user, puts } = page();
  await turnOn(user);
  await user.click(await screen.findByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(puts()).toEqual([]);
  expect(await days()).toHaveValue('90');
});

test('keeping them again needs no confirmation', async () => {
  const { user, puts } = page({
    [`GET ${path}`]: Response.json({ ...off, keepDays: 90 }),
    [`PUT ${path}`]: Response.json({ ...off, etag: '"two"' }),
  });
  await user.click(await screen.findByRole('radio', { name: /Keep them/ }));
  await user.click(screen.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Saved.')).toBeVisible();
  expect(puts().map(({ body }) => body)).toEqual([{ keepDays: null }]);
});

test('a number of days it can’t be is refused at its field', async () => {
  const { user, puts } = page();
  await turnOn(user, '29');

  expect(await screen.findByText('Enter from 30 to 3650 days.')).toBeVisible();
  expect(await days()).toHaveFocus();
  expect(puts()).toEqual([]);
});

test('a change by someone else is shown before saving again', async () => {
  const { user, puts } = page({
    [`GET ${path}`]: [
      Response.json(off),
      Response.json({ ...off, keepDays: 365, etag: '"other"' }),
    ],
    [`PUT ${path}`]: problem(412, 'precondition_failed'),
  });
  await turnOn(user);
  await user.click(await screen.findByRole('button', { name: 'Empty them and save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(screen.getByRole('button', { name: 'Reload' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Reload' }));

  await waitFor(async () => expect(await days()).toHaveValue('365'));
  expect(puts()).toHaveLength(1);
});

test('when what would go can’t be counted, nothing is saved', async () => {
  const { user, puts } = page({
    [`GET ${path}/preview`]: problem(503, 'unavailable', { detail: 'Try again soon.' }),
  });
  await turnOn(user);

  expect(await screen.findByRole('alert')).toHaveTextContent('Try again soon.');
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(puts()).toEqual([]);
});

test('someone who can’t change it sees the value and why', async () => {
  page({
    [`GET ${path}`]: Response.json({
      ...off,
      keepDays: 90,
      canChange: false,
      readOnlyReason: "Your role can't change how long customer details are kept.",
    }),
  });

  expect(await days()).toBeDisabled();
  expect(screen.getByText(/Your role can't change/)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
});
