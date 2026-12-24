import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const path = '/api/backoffice/promo-codes';
const me = {
  'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['discounts.manage'] }),
};
const promoCode = (code: string, extra: Record<string, unknown> = {}) => ({
  id: `id-${code}`,
  code,
  percent: 10,
  amountOff: null,
  minimumOrder: null,
  startsOn: null,
  endsOn: null,
  maxUses: null,
  used: 0,
  canChange: true,
  etag: `"${code}-1"`,
  ...extra,
});
const codes = (rows: unknown[], extra: Record<string, unknown> = {}) =>
  Response.json({
    promoCodes: rows,
    currency: 'USD',
    canChange: true,
    readOnlyReason: null,
    ...extra,
  });
const row = (code: string) => screen.findByRole('listitem', { name: code }, wait);

test('each code says what it does and how often it was used', async () => {
  serve({
    ...me,
    [`GET ${path}`]: codes([
      promoCode('SPRING', { used: 1 }),
      promoCode('TAKE5', {
        percent: null,
        amountOff: usd(500),
        minimumOrder: usd(3000),
        startsOn: '2026-12-24',
        endsOn: '2027-01-31',
        maxUses: 100,
        used: 12,
      }),
    ]),
  });
  open('/manage/promo-codes');

  const spring = within(await row('SPRING'));
  expect(spring.getByText('10% off')).toBeVisible();
  expect(spring.getByText('Used once')).toBeVisible();
  const take5 = within(await row('TAKE5'));
  expect(take5.getByText('$5.00 off orders of $30.00 or more')).toBeVisible();
  expect(take5.getByText('Dec 24, 2026 to Jan 31, 2027')).toBeVisible();
  expect(take5.getByText('Used 12 of 100 times')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Promo codes' })).toHaveAttribute('aria-current', 'page');
});

test('a code is added', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [codes([]), codes([promoCode('TAKE5')])],
    [`POST ${path}`]: [
      problem(400, 'validation.failed', {
        errors: { Code: ["There's already a code like this."] },
      }),
      Response.json(promoCode('TAKE5'), { status: 201 }),
    ],
  });
  open('/manage/promo-codes');

  expect(await screen.findByText('There are no promo codes yet.', {}, wait)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Add a promo code' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a promo code' }));
  const add = () => user.click(dialog.getByRole('button', { name: 'Add code' }));
  await add();
  expect(await dialog.findByText('Use 3 to 40 letters, digits and hyphens.')).toBeVisible();
  expect(dialog.getByText('Enter a whole number from 1 to 99.')).toBeVisible();

  await user.type(dialog.getByLabelText('Code'), ' take5 ');
  await user.click(dialog.getByRole('radio', { name: 'An amount' }));
  await user.type(dialog.getByLabelText('Amount off (USD)'), '5');
  await user.type(dialog.getByLabelText('Minimum order (USD, optional)'), '30');
  await user.type(dialog.getByLabelText('First day (optional)'), '2027-01-02');
  await user.type(dialog.getByLabelText('Last day (optional)'), '2027-01-01');
  await user.type(dialog.getByLabelText('How many orders can use it (optional)'), '100');
  await add();
  expect(await dialog.findByText("The last day can't be before the first.")).toBeVisible();
  await user.clear(dialog.getByLabelText('First day (optional)'));
  expect(dialog.queryByText("The last day can't be before the first.")).toBeNull();

  await add();
  expect(await dialog.findByText("There's already a code like this.")).toBeVisible();
  await add();
  expect(await screen.findByText('TAKE5 added.')).toHaveFocus();
  expect(await row('TAKE5')).toBeVisible();
  expect(sent.filter(({ method }) => method === 'POST').at(-1)?.body).toEqual({
    code: 'take5',
    percent: null,
    amountOff: usd(500),
    minimumOrder: usd(3000),
    startsOn: null,
    endsOn: '2027-01-01',
    maxUses: 100,
  });
});

test('a code changed by someone else is loaded again before it is saved', async () => {
  const user = userEvent.setup();
  const ifMatches: (string | null)[] = [];
  const fresh = promoCode('SPRING', { percent: 20, etag: '"SPRING-2"' });
  const sent = serve({
    ...me,
    [`GET ${path}`]: [codes([promoCode('SPRING')]), codes([fresh])],
    [`PUT ${path}/id-SPRING`]: (request) => {
      ifMatches.push(request.headers.get('If-Match'));
      return ifMatches.length === 1
        ? problem(412, 'request.precondition_failed')
        : Response.json(fresh);
    },
  });
  open('/manage/promo-codes');

  await user.click(within(await row('SPRING')).getByRole('button', { name: 'Edit SPRING' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit SPRING' }));
  expect(dialog.getByLabelText('Percent off')).toHaveValue('10');
  await user.click(dialog.getByRole('button', { name: 'Save code' }));
  await user.click(await dialog.findByRole('button', { name: 'Reload' }));
  await waitFor(() => expect(dialog.getByLabelText('Percent off')).toHaveValue('20'));
  await user.click(dialog.getByRole('button', { name: 'Save code' }));

  expect(await screen.findByText('SPRING saved.')).toHaveFocus();
  expect(ifMatches).toEqual(['"SPRING-1"', '"SPRING-2"']);
  expect(sent.findLast(({ method }) => method === 'PUT')?.body).toMatchObject({
    code: 'SPRING',
    percent: 20,
    amountOff: null,
  });
});

test('a code is archived once the person agrees', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [codes([promoCode('SPRING')]), codes([])],
    [`DELETE ${path}/id-SPRING`]: () => new Response(null, { status: 204 }),
  });
  open('/manage/promo-codes');

  await user.click(within(await row('SPRING')).getByRole('button', { name: 'Archive SPRING' }));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Archive code' }),
  );

  expect(await screen.findByText('SPRING archived.')).toHaveFocus();
  expect(screen.queryByRole('listitem', { name: 'SPRING' })).toBeNull();
});

test('codes that came with the demo stay as they are', async () => {
  serve({
    ...me,
    [`GET ${path}`]: codes([promoCode('WELCOME10', { canChange: false }), promoCode('SPRING')]),
  });
  open('/manage/promo-codes');

  const own = within(await row('WELCOME10'));
  expect(own.queryByRole('button')).toBeNull();
  expect(own.getByText('Came with the demo, so it stays as it is.')).toBeVisible();
  expect(within(await row('SPRING')).getByRole('button', { name: 'Edit SPRING' })).toBeVisible();
});

test('someone who can only look sees why', async () => {
  serve({
    ...me,
    [`GET ${path}`]: codes([promoCode('SPRING')], {
      canChange: false,
      readOnlyReason: 'Only looking.',
    }),
  });
  open('/manage/promo-codes');

  expect(await screen.findByText('Only looking.', {}, wait)).toBeVisible();
  expect(within(await row('SPRING')).queryByRole('button')).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add a promo code' })).toBeNull();
});

test('without the permission there is no page', async () => {
  serve({ 'GET /api/backoffice/me': Response.json(owner) });
  open('/manage');

  expect(await screen.findByRole('link', { name: 'Home' }, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Promo codes' })).toBeNull();
});
