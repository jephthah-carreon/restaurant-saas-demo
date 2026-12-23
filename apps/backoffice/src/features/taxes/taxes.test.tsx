import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { shortDay } from '../../shared/dates';
import { chicago, open, owner, problem, serve } from '../../test/serve';

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const me = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['settings.read', 'settings.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  }),
};
const path = `/api/backoffice/stores/${chicago.id}/taxes`;
const sales = {
  code: 'IL_SALES',
  name: 'Illinois sales tax',
  current: {
    id: '0b0f7c1e-0000-4000-8000-0000000000c1',
    percent: 10.5,
    appliesTo: ['preparedFood', 'surcharge'],
    from: '2026-08-01',
    sourceUrl: 'https://example.com/rates',
    checkedOn: '2026-12-23' as string | null,
  },
  scheduled: [] as unknown[],
};
const change = {
  id: '0b0f7c1e-0000-4000-8000-0000000000c2',
  percent: 11,
  appliesTo: ['preparedFood'],
  from: '2027-01-01',
  sourceUrl: null,
  checkedOn: null,
};
const receipt = (extra: Record<string, unknown> = {}) => ({
  title: 'Tax invoice',
  taxIdLabel: 'ABN' as string | null,
  taxId: null as string | null,
  canChange: true,
  readOnlyReason: null as string | null,
  ...extra,
});
const taxes = (extra: Record<string, unknown> = {}) =>
  Response.json({
    storeId: chicago.id,
    storeName: 'Chicago',
    pricesIncludeTax: false,
    today: '2026-12-23',
    notice: 'Demo rates, not tax advice.',
    taxes: [sales],
    presets: [
      { key: 'chicago', name: 'Chicago, downtown' },
      { key: 'austin', name: 'Austin' },
    ],
    receipt: receipt(),
    canChange: true,
    readOnlyReason: null,
    etag: '"t-1"',
    ...extra,
  });

test('each tax shows its rate, what it applies to and when it was checked', async () => {
  serve({ ...me, [`GET ${path}`]: taxes({ taxes: [{ ...sales, scheduled: [change] }] }) });
  open('/manage/settings/taxes');

  const row = await screen.findByRole('listitem', { name: 'Illinois sales tax' }, wait);
  expect(row).toHaveTextContent('10.5% on food and drinks made here, surcharges');
  expect(row).toHaveTextContent(`Checked on ${shortDay('2026-12-23')}`);
  expect(within(row).getByRole('link', { name: 'Source of the 10.5% rate' })).toHaveAttribute(
    'href',
    'https://example.com/rates',
  );
  expect(row).toHaveTextContent(
    `11% on food and drinks made here from ${shortDay('2027-01-01')}. Entered by the restaurant`,
  );
  expect(screen.getByText('Demo rates, not tax advice.')).toBeVisible();
  expect(screen.getByText(/Tax is added to menu prices/)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Taxes' })).toHaveAttribute('aria-current', 'page');
});

test('a rate is scheduled for a date', async () => {
  const user = userEvent.setup();
  let ifMatch: string | null = null;
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      taxes(),
      taxes({ taxes: [{ ...sales, scheduled: [change] }], etag: '"t-2"' }),
    ],
    [`PUT ${path}/rates`]: (request) => {
      ifMatch = request.headers.get('If-Match');
      return taxes();
    },
  });
  open('/manage/settings/taxes');

  await user.click(await screen.findByRole('button', { name: 'Change Illinois sales tax' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Illinois sales tax at Chicago' });
  const rate = within(dialog).getByLabelText('Rate (%)');
  expect(rate).toHaveValue('10.5');
  expect(within(dialog).getByLabelText('Starts on')).toHaveValue('2026-12-23');
  await user.clear(rate);
  await user.type(rate, '11');
  fireEvent.change(within(dialog).getByLabelText('Starts on'), {
    target: { value: '2027-01-01' },
  });
  await user.click(within(dialog).getByRole('checkbox', { name: 'Surcharges' }));
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Illinois sales tax saved.')).toHaveFocus();
  expect(ifMatch).toBe('"t-1"');
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    code: 'IL_SALES',
    percent: 11,
    from: '2027-01-01',
    appliesTo: ['preparedFood'],
  });
  expect(
    screen.getByRole('button', {
      name: `Cancel Illinois sales tax change from ${shortDay('2027-01-01')}`,
    }),
  ).toBeVisible();
});

test('a rate out of range, a past date and no kinds are said at their fields', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: taxes() });
  open('/manage/settings/taxes');

  await user.click(await screen.findByRole('button', { name: 'Change Illinois sales tax' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.clear(within(dialog).getByLabelText('Rate (%)'));
  await user.type(within(dialog).getByLabelText('Rate (%)'), '50.5');
  fireEvent.change(within(dialog).getByLabelText('Starts on'), {
    target: { value: '2026-12-22' },
  });
  await user.click(within(dialog).getByRole('checkbox', { name: 'Surcharges' }));
  await user.click(within(dialog).getByRole('checkbox', { name: 'Food and drinks made here' }));
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));

  expect(await within(dialog).findByText(/Enter a rate from 0 to 50%/)).toBeVisible();
  expect(within(dialog).getByText('Choose today or a later date.')).toBeVisible();
  expect(within(dialog).getByText('Choose at least one thing this tax applies to.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);
});

test('taxes someone else changed offer a reload', async () => {
  const user = userEvent.setup();
  const ifMatches: (string | null)[] = [];
  serve({
    ...me,
    [`GET ${path}`]: [
      taxes(),
      taxes({
        taxes: [{ ...sales, current: { ...sales.current, percent: 9 } }],
        etag: '"t-9"',
      }),
    ],
    [`PUT ${path}/rates`]: (request) => {
      ifMatches.push(request.headers.get('If-Match'));
      return ifMatches.length === 1 ? problem(412, 'request.precondition_failed') : taxes();
    },
  });
  open('/manage/settings/taxes');

  await user.click(await screen.findByRole('button', { name: 'Change Illinois sales tax' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Save' }));
  await user.click(await screen.findByRole('button', { name: 'Reload' }));

  await waitFor(() => expect(screen.getByLabelText('Rate (%)')).toHaveValue('9'));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Illinois sales tax saved.')).toBeVisible();
  expect(ifMatches).toEqual(['"t-1"', '"t-9"']);
});

test('a scheduled change is cancelled', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [taxes({ taxes: [{ ...sales, scheduled: [change] }] }), taxes()],
    [`DELETE ${path}/rates/${change.id}`]: taxes(),
  });
  open('/manage/settings/taxes');

  const name = `Cancel Illinois sales tax change from ${shortDay('2027-01-01')}`;
  await user.click(await screen.findByRole('button', { name }, wait));

  expect(await screen.findByText('Illinois sales tax change cancelled.')).toHaveFocus();
  expect(screen.queryByRole('button', { name })).toBeNull();
  expect(sent.some(({ method }) => method === 'DELETE')).toBe(true);
});

test('a store without taxes starts from a preset, after a confirmation', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [taxes({ taxes: [], etag: '"AAAAAAAAAAA="' }), taxes()],
    [`PUT ${path}/preset`]: taxes(),
  });
  open('/manage/settings/taxes');

  expect(await screen.findByText(/This store charges no tax yet/, {}, wait)).toBeVisible();
  await user.selectOptions(screen.getByLabelText('Preset'), 'Austin');
  await user.click(screen.getByRole('button', { name: 'Use preset' }));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Use preset' }),
  );

  expect(await screen.findByText('Chicago now uses the Austin preset.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({ preset: 'austin' });
  expect(await screen.findByRole('listitem', { name: 'Illinois sales tax' })).toBeVisible();
});

test('a store no preset fits says so', async () => {
  serve({ ...me, [`GET ${path}`]: taxes({ taxes: [], presets: [] }) });
  open('/manage/settings/taxes');

  expect(await screen.findByText(/No preset fits this store/, {}, wait)).toBeVisible();
  expect(screen.queryByLabelText('Preset')).toBeNull();
});

test('someone who cannot change taxes sees them with the reason', async () => {
  serve({
    ...me,
    [`GET ${path}`]: taxes({
      canChange: false,
      receipt: receipt({ canChange: false, readOnlyReason: "Your role can't change taxes." }),
      readOnlyReason: "Your role can't change taxes.",
    }),
  });
  open('/manage/settings/taxes');

  expect(await screen.findByText("Your role can't change taxes.", {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^Change / })).toBeNull();
  expect(screen.queryByLabelText('Preset')).toBeNull();
});

test('a store whose prices hold the tax says so', async () => {
  serve({ ...me, [`GET ${path}`]: taxes({ pricesIncludeTax: true }) });
  open('/manage/settings/taxes');

  expect(await screen.findByText(/Menu prices already include tax/, {}, wait)).toBeVisible();
});

test('the Owner enters the tax number receipts show', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      taxes(),
      taxes({ receipt: receipt({ taxId: '12 345 678 901' }), etag: '"t-2"' }),
    ],
    [`PUT ${path}/receipt`]: (request) =>
      request.headers.get('If-Match') === '"t-1"' ? taxes() : new Response(null, { status: 500 }),
  });
  open('/manage/settings/taxes');

  const section = within(await screen.findByRole('region', { name: 'Receipts' }, wait));
  expect(section.getByText('ABN').nextSibling).toHaveTextContent('Not entered');
  await user.click(section.getByRole('button', { name: 'Change receipts' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Receipts at Chicago' }));
  expect(dialog.getByLabelText('Title')).toHaveValue('Tax invoice');
  await user.type(dialog.getByLabelText('ABN'), '12345678901');
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Receipts saved.')).toHaveFocus();
  expect(section.getByText('ABN').nextSibling).toHaveTextContent('12 345 678 901');
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    title: 'Tax invoice',
    taxId: '12345678901',
  });
});

test('receipts someone else changed offer a reload', async () => {
  const user = userEvent.setup();
  const ifMatches: (string | null)[] = [];
  serve({
    ...me,
    [`GET ${path}`]: [
      taxes(),
      taxes({ receipt: receipt({ taxId: '12 345 678 901' }), etag: '"t-9"' }),
    ],
    [`PUT ${path}/receipt`]: (request) => {
      ifMatches.push(request.headers.get('If-Match'));
      return ifMatches.length === 1 ? problem(412, 'request.precondition_failed') : taxes();
    },
  });
  open('/manage/settings/taxes');

  await user.click(await screen.findByRole('button', { name: 'Change receipts' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Save' }));
  await user.click(await screen.findByRole('button', { name: 'Reload' }));

  await waitFor(() => expect(screen.getByLabelText('ABN')).toHaveValue('12 345 678 901'));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Receipts saved.')).toBeVisible();
  expect(ifMatches).toEqual(['"t-1"', '"t-9"']);
});

test('a number the server refuses is named on its field', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: taxes(),
    [`PUT ${path}/receipt`]: Response.json(
      { errors: { TaxId: ['Enter 11 digits, such as 12 345 678 901.'] } },
      { status: 400 },
    ),
  });
  open('/manage/settings/taxes');

  await user.click(await screen.findByRole('button', { name: 'Change receipts' }, wait));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByLabelText('ABN'), '1');
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(dialog.getByLabelText('ABN')).toBeInvalid());
  expect(dialog.getByText('Enter 11 digits, such as 12 345 678 901.')).toBeVisible();
});

test('a store whose receipts show no number has no field for it, and a shared one says why it is fixed', async () => {
  serve({
    ...me,
    [`GET ${path}`]: taxes({
      receipt: receipt({
        title: 'Receipt',
        taxIdLabel: null,
        canChange: false,
        readOnlyReason: 'Other visitors see this restaurant.',
      }),
    }),
  });
  open('/manage/settings/taxes');

  const section = within(await screen.findByRole('region', { name: 'Receipts' }, wait));
  expect(section.getByText('Title').nextSibling).toHaveTextContent('Receipt');
  expect(section.queryByText('ABN')).toBeNull();
  expect(section.getByText('Other visitors see this restaurant.')).toBeVisible();
  expect(section.queryByRole('button')).toBeNull();
  expect(screen.getByRole('button', { name: 'Change Illinois sales tax' })).toBeVisible();
});
