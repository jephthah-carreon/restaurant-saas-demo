import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { details, mealLines, page, summary, usd } from '../../test/orders';
import { austin, open, owner, problem, serve } from '../../test/serve';

const orderPath = `/api/backoffice/stores/${austin.id}/orders/order-12`;
const me = {
  ...owner,
  permissions: ['orders.read', 'orders.refund'],
  stores: { allStores: true, storeIds: [], open: [austin] },
};
const paid = { ...details, canRefund: true, canCancel: true };
const refund = {
  id: 'r1',
  status: 'succeeded' as const,
  amount: usd(500),
  tax: usd(38),
  tip: usd(0),
  reason: 'late' as const,
  note: null,
  at: '2026-12-24T18:00:00Z',
  byName: 'Olive Owner',
  lines: [{ lineId: 'l1', quantity: 0, amount: usd(500) }],
};
const partly = {
  ...paid,
  paymentStatus: 'partiallyRefunded' as const,
  refunded: usd(500),
  refunds: [refund],
  etag: '"13"',
};
const preview = { amount: usd(500), tax: usd(38), tip: usd(0), lines: refund.lines };

type Line = (typeof mealLines)[number];
type Routes = Parameters<typeof serve>[0];

/** Opens the order's details, and collects the bodies and headers of what is sent. */
async function openOrder(order: typeof details, routes: Routes = {}) {
  const headers: { etag: string | null; key: string | null }[] = [];
  const refunds = routes[`POST ${orderPath}/refunds`];
  const replies = Array.isArray(refunds) ? [...refunds] : [refunds];
  const sent = serve({
    'GET /api/backoffice/me': Response.json(me),
    [`GET /api/backoffice/stores/${austin.id}/orders`]: Response.json(page([summary(12, '"12"')])),
    [`GET ${orderPath}`]: Response.json(order),
    [`POST ${orderPath}/refunds/preview`]: Response.json(preview),
    ...routes,
    [`POST ${orderPath}/refunds`]: (request) => {
      headers.push({
        etag: request.headers.get('If-Match'),
        key: request.headers.get('Idempotency-Key'),
      });
      const reply = replies.length > 1 ? replies.shift() : replies[0];
      return typeof reply === 'function' ? reply(request) : (reply as Response).clone();
    },
  });
  open('/manage/orders/all');
  await userEvent.click(await screen.findByRole('button', { name: 'Order 12' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Order 12' }));
  await dialog.findByText('Total');
  const bodies = (end: string) =>
    sent.filter(({ path }) => path.endsWith(end)).map(({ body }) => body);
  return { dialog, headers, bodies };
}

const start = (dialog: Awaited<ReturnType<typeof openOrder>>['dialog']) =>
  userEvent.click(dialog.getByRole('button', { name: 'Give money back' }));

beforeEach(() => localStorage.clear());

test('an amount shows what goes back, and goes back only once that is confirmed', async () => {
  const { dialog, headers, bodies } = await openOrder(paid, {
    [`GET ${orderPath}`]: [Response.json(paid), Response.json(partly)],
    [`POST ${orderPath}/refunds`]: Response.json(partly),
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Amount (USD)'), '5');
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  expect(await dialog.findByRole('heading', { name: 'This goes back' })).toHaveFocus();
  expect(dialog.getByText('$0.38')).toBeVisible();
  expect(dialog.getByText('To the Visa card ending in 4242.')).toBeVisible();
  expect(headers).toEqual([]);
  await userEvent.click(dialog.getByRole('button', { name: 'Give back $5.00' }));

  expect(await dialog.findByText('$5.00 went back to the customer.')).toHaveFocus();
  expect(bodies('/preview')).toEqual(bodies('/refunds'));
  expect(bodies('/refunds')).toEqual([
    {
      kind: 'amount',
      lines: null,
      amount: usd(500),
      tip: null,
      reason: 'late',
      note: null,
      cancelOrder: false,
    },
  ]);
  expect(headers).toEqual([
    { etag: '"12"', key: expect.stringMatching(/^[\da-f-]{36}$/) as string },
  ]);
  expect(
    within(dialog.getByRole('list', { name: 'Money given back' })).getAllByRole('listitem'),
  ).toHaveLength(1);
});

test('items go back by how many, with some of the tip and a note', async () => {
  const { dialog, bodies } = await openOrder(paid, {
    [`POST ${orderPath}/refunds/preview`]: Response.json({
      amount: usd(1082),
      tax: usd(82),
      tip: usd(100),
      lines: [{ lineId: 'l1', quantity: 1, amount: usd(982) }],
    }),
    [`POST ${orderPath}/refunds`]: Response.json(partly),
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'Some items' }));
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  expect(await dialog.findByText('Choose at least one item, or some of the tip.')).toBeVisible();
  expect(dialog.getByText('Choose why.')).toBeVisible();

  await userEvent.selectOptions(dialog.getByLabelText('Classic burger'), '1');
  await userEvent.type(dialog.getByLabelText('Of the tip (USD)'), '1');
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Quality');
  await userEvent.type(dialog.getByLabelText('Note'), ' Cold ');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  expect(await dialog.findByText('$9.82')).toBeVisible();
  expect(bodies('/preview')).toEqual([
    {
      kind: 'lines',
      lines: [{ lineId: 'l1', quantity: 1 }],
      amount: null,
      tip: usd(100),
      reason: 'quality',
      note: 'Cold',
      cancelOrder: false,
    },
  ]);
});

test('a combo goes back whole or by part, and its parts are not counted twice', async () => {
  const meal = { ...paid, lines: mealLines };
  const lines = [
    { lineId: 'm', quantity: 1, amount: usd(1624) },
    { lineId: 'b', quantity: 1, amount: usd(1361) },
    { lineId: 'c', quantity: 1, amount: usd(263) },
  ];
  const { dialog, bodies } = await openOrder(meal, {
    [`POST ${orderPath}/refunds/preview`]: [
      Response.json({ amount: usd(1624), tax: usd(124), tip: usd(0), lines }),
      Response.json({
        amount: usd(500),
        tax: usd(38),
        tip: usd(0),
        lines: lines.slice(1).map((line) => ({ ...line, quantity: 0, amount: usd(250) })),
      }),
      // With a choice of the combo's own that costs something, the combo has a line too.
      Response.json({
        amount: usd(500),
        tax: usd(38),
        tip: usd(0),
        lines: lines.map((line) => ({
          ...line,
          quantity: 0,
          amount: usd(line.lineId === 'm' ? 500 : 200),
        })),
      }),
    ],
    [`POST ${orderPath}/refunds`]: Response.json(partly),
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'Some items' }));
  expect(dialog.getByLabelText('Cola (from Burger meal)')).toBeVisible();
  expect(dialog.getByLabelText('Burger (from Burger meal)')).toHaveAccessibleDescription(
    'No pickles',
  );
  expect(dialog.getByLabelText('Burger meal')).toHaveAccessibleDescription(
    'Goes back with what is left of its parts: Burger (No pickles), Cola',
  );
  await userEvent.selectOptions(dialog.getByLabelText('Burger meal'), '1');
  expect(dialog.queryByLabelText('Cola (from Burger meal)')).toBeNull();
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  const review = within(await dialog.findByRole('region', { name: 'This goes back' }));
  expect(review.getByText('1 × Burger meal')).toBeVisible();
  expect(review.getByText('1 × Burger (No pickles)')).toBeVisible();
  expect(review.getByText('1 × Cola')).toBeVisible();
  expect(review.queryByText('$13.61')).toBeNull();
  expect(bodies('/preview')).toMatchObject([{ lines: [{ lineId: 'm', quantity: 1 }] }]);

  await userEvent.click(dialog.getByRole('button', { name: 'Change' }));
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Amount (USD)'), '5');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  const off = await dialog.findByText('Off the order');
  expect(off.nextElementSibling).toHaveTextContent('$5.00');

  await userEvent.click(dialog.getByRole('button', { name: 'Change' }));
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  expect((await dialog.findByText('Off the order')).nextElementSibling).toHaveTextContent('$5.00');
});

test('two of the same combo are told apart by a number', async () => {
  const again = mealLines.map((line) => ({
    ...line,
    id: `${line.id}2`,
    parentLineId: line.parentLineId && `${line.parentLineId}2`,
  }));
  const { dialog } = await openOrder(
    { ...paid, lines: [...mealLines, ...again] },
    {
      [`POST ${orderPath}/refunds/preview`]: [
        Response.json({
          amount: usd(263),
          tax: usd(20),
          tip: usd(0),
          lines: [{ lineId: 'c2', quantity: 1, amount: usd(263) }],
        }),
        Response.json({
          amount: usd(1624),
          tax: usd(124),
          tip: usd(0),
          lines: [
            { lineId: 'm2', quantity: 1, amount: usd(1624) },
            { lineId: 'b2', quantity: 1, amount: usd(1361) },
            { lineId: 'c2', quantity: 1, amount: usd(263) },
          ],
        }),
      ],
    },
  );
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'Some items' }));

  expect(dialog.getByLabelText('Cola (from Burger meal, 1 of 2)')).toBeVisible();
  expect(dialog.getByLabelText('Cola (from Burger meal, 2 of 2)')).toBeVisible();
  await userEvent.selectOptions(dialog.getByLabelText('Cola (from Burger meal, 2 of 2)'), '1');
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  expect(await dialog.findByText('1 × Cola, from Burger meal, 2 of 2')).toBeVisible();

  await userEvent.click(dialog.getByRole('button', { name: 'Change' }));
  await userEvent.selectOptions(dialog.getByLabelText('Burger meal, 2 of 2'), '1');
  expect(dialog.queryByLabelText('Cola (from Burger meal, 2 of 2)')).toBeNull();
  expect(dialog.getByLabelText('Cola (from Burger meal, 1 of 2)')).toBeVisible();
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  expect(await dialog.findByText('1 × Burger meal, 2 of 2')).toBeVisible();
  expect(dialog.getByText('1 × Cola')).toBeVisible();
});

test('a free part left of a combo that went back before says which combo it is of', async () => {
  const again = mealLines.map((line) => ({
    ...line,
    id: `${line.id}2`,
    parentLineId: line.parentLineId && `${line.parentLineId}2`,
  }));
  const { dialog } = await openOrder(
    { ...paid, lines: [...mealLines, ...again] },
    {
      [`POST ${orderPath}/refunds/preview`]: Response.json({
        amount: usd(1624),
        tax: usd(124),
        tip: usd(0),
        lines: [
          { lineId: 'm', quantity: 1, amount: usd(1624) },
          { lineId: 'b', quantity: 1, amount: usd(1361) },
          { lineId: 'c', quantity: 1, amount: usd(263) },
          { lineId: 'm2', quantity: 1, amount: usd(0) },
          { lineId: 'c2', quantity: 1, amount: usd(0) },
        ],
      }),
    },
  );
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  expect(await dialog.findByText('1 × Cola, from Burger meal, 2 of 2')).toBeVisible();
  expect(dialog.getAllByText('1 × Cola')).toHaveLength(1);
});

test('a combo whose parts went back before is not listed again', async () => {
  const { dialog } = await openOrder(
    { ...paid, lines: [...mealLines, details.lines[0]!] },
    {
      [`POST ${orderPath}/refunds/preview`]: Response.json({
        amount: usd(2165),
        tax: usd(165),
        tip: usd(0),
        lines: [
          { lineId: 'm', quantity: 2, amount: usd(0) },
          { lineId: 'l1', quantity: 2, amount: usd(2165) },
        ],
      }),
    },
  );
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  const review = within(await dialog.findByRole('region', { name: 'This goes back' }));
  expect(review.getByText('2 × Classic burger (No onion)')).toBeVisible();
  expect(review.queryByText(/Burger meal/)).toBeNull();
});

test('a combo that cost nothing is named when it goes back', async () => {
  const free = mealLines.map((line) => ({ ...line, unitPrice: usd(0), total: usd(0) }));
  const { dialog } = await openOrder(
    { ...paid, lines: [...free, details.lines[0]!] },
    {
      [`POST ${orderPath}/refunds/preview`]: Response.json({
        amount: usd(2165),
        tax: usd(165),
        tip: usd(0),
        lines: [
          { lineId: 'm', quantity: 2, amount: usd(0) },
          { lineId: 'b', quantity: 2, amount: usd(0) },
          { lineId: 'c', quantity: 2, amount: usd(0) },
          { lineId: 'l1', quantity: 2, amount: usd(2165) },
        ],
      }),
    },
  );
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  const review = within(await dialog.findByRole('region', { name: 'This goes back' }));
  expect(review.getByText('2 × Burger meal')).toBeVisible();
  expect(review.getByText('2 × Cola')).toBeVisible();
});

test('a combo names only the parts it still has, and equal parts by a number', async () => {
  const [meal, burger, cola] = mealLines as [Line, Line, Line];
  const { dialog } = await openOrder({
    ...paid,
    lines: [meal, burger, { ...burger, id: 'b2', options: ['Bacon'] }, cola],
    refunds: [
      {
        ...refund,
        amount: usd(526),
        tip: usd(0),
        lines: [{ lineId: 'c', quantity: 2, amount: usd(526) }],
      },
    ],
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'Some items' }));

  expect(dialog.getByLabelText('Burger meal')).toHaveAccessibleDescription(
    'Goes back with what is left of its parts: Burger (No pickles), Burger (Bacon)',
  );
  expect(dialog.getByLabelText('Burger, 1 of 2 (from Burger meal)')).toBeVisible();
  expect(dialog.getByLabelText('Burger, 2 of 2 (from Burger meal)')).toBeVisible();
});

test('an order whose customer was erased takes no note', async () => {
  const { dialog } = await openOrder({ ...paid, detailsErased: true });
  await start(dialog);

  expect(dialog.getByLabelText('Why')).toBeVisible();
  expect(dialog.queryByLabelText('Note')).not.toBeInTheDocument();
});

test('only what is left can go back', async () => {
  const { dialog } = await openOrder({
    ...partly,
    refunded: usd(1882),
    refunds: [
      {
        ...refund,
        amount: usd(1182),
        tip: usd(200),
        lines: [{ lineId: 'l1', quantity: 1, amount: usd(982) }],
      },
      {
        ...refund,
        id: 'r2',
        amount: usd(700),
        lines: [{ lineId: 'l1', quantity: 0, amount: usd(700) }],
      },
      {
        ...refund,
        id: 'r3',
        status: 'failed' as const,
        lines: [{ lineId: 'l1', quantity: 1, amount: usd(100) }],
      },
      { ...refund, id: 'r4', reason: 'unusedPayment' as const, amount: usd(2465), lines: [] },
    ],
  });
  await start(dialog);

  expect(dialog.getByRole('radio', { name: 'Everything left, $5.83' })).toBeChecked();
  await userEvent.click(dialog.getByRole('radio', { name: 'Some items' }));
  expect(
    within(dialog.getByLabelText('Classic burger'))
      .getAllByRole('option')
      .map((o) => o.textContent),
  ).toEqual(['0', '1']);
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Amount (USD)'), '4.84');
  await userEvent.type(dialog.getByLabelText('Of the tip (USD)'), '1.01');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  expect(await dialog.findByText('Enter an amount from 0.01 to 4.83.')).toBeVisible();
  expect(dialog.getByText('Enter an amount up to 1.00.')).toBeVisible();
});

test('an order nobody started on can be cancelled with its money', async () => {
  const everything = { ...preview, amount: usd(2465), tip: usd(300) };
  const cancelled = {
    ...partly,
    status: 'cancelled' as const,
    canRefund: false,
    canCancel: false,
    refunds: [{ ...refund, amount: usd(2465), status: 'pending' as const }],
  };
  const { dialog, bodies } = await openOrder(paid, {
    [`GET ${orderPath}`]: [Response.json(paid), Response.json(cancelled)],
    [`POST ${orderPath}/refunds/preview`]: Response.json(everything),
    [`POST ${orderPath}/refunds`]: Response.json(cancelled),
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('checkbox', { name: 'Cancel the order too' }));
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Sold out');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(
    await dialog.findByRole('button', { name: 'Cancel the order and give back $24.65' }),
  );

  expect(
    await dialog.findByText(
      'The order is cancelled. $24.65 is on its way back. The payment provider still has to confirm it.',
    ),
  ).toBeVisible();
  expect(bodies('/refunds')).toMatchObject([{ kind: 'full', cancelOrder: true }]);
  expect(dialog.queryByRole('button', { name: 'Give money back' })).not.toBeInTheDocument();
});

test('an order whose money all went back before can still be cancelled', async () => {
  const { dialog, bodies } = await openOrder(
    { ...paid, canRefund: false, refunded: usd(2465), paymentStatus: 'refunded' },
    {
      [`POST ${orderPath}/refunds/preview`]: Response.json({
        amount: usd(0),
        tax: usd(0),
        tip: usd(0),
        lines: [],
      }),
      [`POST ${orderPath}/refunds`]: Response.json({
        ...paid,
        status: 'cancelled',
        canRefund: false,
        canCancel: false,
      }),
    },
  );
  await userEvent.click(dialog.getByRole('button', { name: 'Cancel this order' }));
  expect(dialog.queryByRole('radio')).not.toBeInTheDocument();
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Other');
  await userEvent.click(dialog.getByRole('button', { name: 'Next' }));
  expect(await dialog.findByText('No money is left to go back.')).toBeVisible();
  await userEvent.click(dialog.getByRole('button', { name: 'Cancel the order' }));

  expect(await dialog.findByText('The order is cancelled.')).toBeVisible();
  expect(bodies('/refunds')).toMatchObject([{ kind: 'full', cancelOrder: true, reason: 'other' }]);
});

test('a refund the provider refuses says that nothing went back', async () => {
  const { dialog } = await openOrder(paid, {
    [`POST ${orderPath}/refunds`]: Response.json({
      ...paid,
      refunds: [{ ...refund, status: 'failed' }],
      etag: '"13"',
    }),
  });
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(await dialog.findByRole('button', { name: 'Give back $5.00' }));

  const alert = await dialog.findByRole('alert');
  expect(alert).toHaveTextContent('The payment provider refused, so nothing went back.');
  expect(alert.parentElement).toHaveFocus();
});

test.each([
  ['a lost answer', () => Promise.reject(new TypeError('Failed to fetch'))],
  ['a server fault', () => problem(500, 'server.error')],
  ['a first try that still runs', () => problem(409, 'idempotency.in_progress')],
])('after %s the same refund is sent again, not a second one', async (_, answer) => {
  const { dialog, headers, bodies } = await openOrder(paid, {
    [`POST ${orderPath}/refunds`]: [answer, Response.json(partly)],
  });
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  const give = { name: 'Give back $5.00' };
  await userEvent.click(await dialog.findByRole('button', give));
  expect(await dialog.findByText(/the money goes back only once/)).toBeVisible();
  await waitFor(() => expect(dialog.getByRole('button', give)).toBeEnabled());
  await userEvent.click(dialog.getByRole('button', give));

  await dialog.findByText('$5.00 went back to the customer.');
  expect(headers[1]).toEqual(headers[0]);
  expect(bodies('/refunds')[1]).toEqual(bodies('/refunds')[0]);
});

test('after an unclear answer a changed refund is for the order as it was seen', async () => {
  const etags: (string | null)[] = [];
  const { dialog } = await openOrder(paid, {
    [`GET /api/backoffice/stores/${austin.id}/orders`]: [
      Response.json(page([summary(12, '"12"')])),
      Response.json(page([summary(12, '"13"')])),
    ],
    [`GET ${orderPath}`]: [Response.json(paid), Response.json(partly)],
    [`POST ${orderPath}/refunds/preview`]: (request) => {
      etags.push(request.headers.get('If-Match'));
      return Response.json(preview);
    },
    [`POST ${orderPath}/refunds`]: problem(500, 'server.error'),
  });
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(await dialog.findByRole('button', { name: 'Give back $5.00' }));
  await dialog.findByText(/the money goes back only once/);
  await dialog.findByRole('list', { name: 'Money given back' });
  await userEvent.click(dialog.getByRole('button', { name: 'Change' }));
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  await dialog.findByRole('heading', { name: 'This goes back' });
  expect(etags).toEqual(['"12"', '"12"']);
});

test('what is no longer offered after a reload is not sent', async () => {
  const noTip = { ...partly, refunds: [{ ...refund, tip: usd(300) }], refunded: usd(500) };
  const { dialog, bodies } = await openOrder(paid, {
    [`GET /api/backoffice/stores/${austin.id}/orders`]: [
      Response.json(page([summary(12, '"12"')])),
      Response.json(page([summary(12, '"13"')])),
    ],
    [`GET ${orderPath}`]: [Response.json(paid), Response.json(noTip)],
    [`POST ${orderPath}/refunds/preview`]: [
      problem(412, 'request.precondition_failed'),
      Response.json(preview),
    ],
  });
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Of the tip (USD)'), '1');
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(await dialog.findByRole('button', { name: 'Reload' }));
  await waitFor(() =>
    expect(dialog.queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument(),
  );
  expect(dialog.getByLabelText('Why')).toHaveValue('late');
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  expect(dialog.queryByLabelText('Of the tip (USD)')).not.toBeInTheDocument();
  await userEvent.type(dialog.getByLabelText('Amount (USD)'), '5');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));

  await dialog.findByRole('heading', { name: 'This goes back' });
  expect(bodies('/preview').at(-1)).toMatchObject({ kind: 'amount', amount: usd(500), tip: null });
});

test('what the server refuses is said, and the form is there to change', async () => {
  const { dialog } = await openOrder(paid, {
    [`POST ${orderPath}/refunds`]: problem(400, 'request.invalid', {
      errors: { Note: ['Leave out links.'] },
    }),
  });
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(await dialog.findByRole('button', { name: 'Give back $5.00' }));

  expect(await dialog.findByText('Leave out links.')).toBeVisible();
  expect(dialog.getByRole('button', { name: 'See what goes back' })).toBeEnabled();
});

test('an order that changed meanwhile is looked at again first', async () => {
  const { dialog } = await openOrder(paid, {
    [`GET ${orderPath}`]: [Response.json(paid), Response.json(partly)],
    [`POST ${orderPath}/refunds/preview`]: problem(412, 'request.precondition_failed'),
  });
  await start(dialog);
  await userEvent.selectOptions(dialog.getByLabelText('Why'), 'Late');
  await userEvent.click(dialog.getByRole('button', { name: 'See what goes back' }));
  await userEvent.click(await dialog.findByRole('button', { name: 'Reload' }));

  expect(await dialog.findByRole('radio', { name: 'Everything left, $19.65' })).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
});

test('a refund that is given up leaves nothing behind', async () => {
  const { dialog } = await openOrder(paid);
  await start(dialog);
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Amount (USD)'), '5');
  await userEvent.type(dialog.getByLabelText('Note'), 'Cold');
  await userEvent.click(dialog.getByRole('button', { name: 'Never mind' }));

  expect(dialog.getByRole('button', { name: 'Give money back' })).toHaveFocus();
  await start(dialog);
  expect(dialog.getByRole('radio', { name: /^Everything left/ })).toBeChecked();
  expect(dialog.getByLabelText('Note')).toHaveValue('');
  await userEvent.click(dialog.getByRole('radio', { name: 'An amount' }));
  expect(dialog.getByLabelText('Amount (USD)')).toHaveValue('');
});

test('without the permission no money can be given back', async () => {
  const { dialog } = await openOrder(details);

  expect(dialog.queryByRole('button', { name: 'Give money back' })).not.toBeInTheDocument();
});
