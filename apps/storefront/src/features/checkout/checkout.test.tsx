import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const soup = {
  id: 's1',
  name: 'Soup',
  description: null,
  price: usd(600),
  dietaryTags: [],
  image: null,
  isSoldOut: false,
  modifierGroups: [],
};
const line = {
  key: 's1:',
  menuItemId: 's1',
  name: 'Soup',
  optionIds: [],
  quantity: 2,
  price: usd(600),
};
const noon = '2027-01-04T18:00:00+00:00';
const sample = {
  contact: { name: 'Maya Collins', email: 'maya@example.test', phone: '(312) 555-0101' },
  address: {
    line1: '120 Sample Street',
    line2: null,
    city: 'Chicago',
    region: 'IL',
    postalCode: '60601',
  },
};

interface Cart {
  orderType: string;
  lines: unknown[];
  tip: { percent?: number; amount?: { amount: number } } | null;
  promoCode?: string;
  replaces?: string;
}

/** Prices no sum in the browser could give, so a total on screen came from here. */
const quote = ({ orderType, tip }: Cart, extra: Record<string, unknown> = {}) => ({
  pricesIncludeTax: false,
  lines: [
    {
      menuItemId: 's1',
      name: 'Soup',
      quantity: 2,
      options: [],
      parts: [],
      unitPrice: usd(600),
      total: usd(1200),
      problem: null,
    },
  ],
  subtotal: usd(1200),
  deliveryFee: orderType === 'delivery' ? usd(499) : null,
  tip: usd(tip ? (tip.amount?.amount ?? 219) : 0),
  taxes: [],
  tax: usd(0),
  total: usd(orderType === 'delivery' ? 1777 : tip ? 1444 : 1222),
  problems: [],
  canBePlaced: true,
  tipPercentages: [15, 20],
  ...extra,
});

interface Order {
  cart: Cart;
  total: { amount: number };
  contact: Record<string, string>;
  address: Record<string, string | null> | null;
  pickupAt: string | null;
  instructions: string | null;
  replaces: string | null;
  replacesAttempt: string | null;
}

type Answer = Response | object;
const problem = (status: number, code: string, extra: object = {}) =>
  Response.json({ status, code, title: 'Refused', ...extra }, { status });
const placed = (number: number) => ({
  number,
  token: `token-${number}`,
  total: usd(1222),
  payment: { provider: 'test', clientSecret: `secret-${number}`, publicKey: null },
});

let options: Record<string, unknown>;
let orderTypes: string[];
let priced: (cart: Cart) => Answer;
let ordered: (order: Order) => Answer;
let paid: (sent: { clientSecret: string; approve: boolean | null }) => Answer;
let found: (token: string) => Answer;
let tracked: () => object;
let hasPaid: boolean;
/** Holds the payment's answer back until it is resolved. */
let slowPayment: Promise<void> | undefined;
let orders: (Order & { key: string | null })[];
let payments: { clientSecret: string; approve: boolean | null }[];

beforeEach(() => {
  orders = [];
  payments = [];
  hasPaid = false;
  slowPayment = undefined;
  tracked = () => ({});
  orderTypes = ['pickup', 'delivery'];
  options = {
    pickupTimes: [noon],
    sample,
    instructions: null,
    takesOwnDetails: true,
    payment: { provider: 'test', publicKey: null, wallets: true },
  };
  priced = quote;
  ordered = () => placed(orders.length);
  paid = ({ approve }) => ({ state: approve ? 'succeeded' : 'pending' });
  found = (token) => placed(Number(token.slice(-1))).payment;
  document.cookie = '__Host-XSRF-TOKEN=token; Secure; Path=/';
});

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
});

const lost = () => {
  throw new TypeError('Failed to fetch');
};

function open(path = '/chicago/checkout', lines: unknown[] = [line]) {
  if (lines.length > 0) {
    localStorage.setItem('storefront-cart:chicago', JSON.stringify(lines));
    window.dispatchEvent(new StorageEvent('storage', { key: null }));
  }

  vi.stubGlobal('fetch', async (request: Request) => {
    const { pathname } = new URL(request.url);
    const respond = (answer: Answer) =>
      answer instanceof Response ? answer : Response.json(answer);
    if (pathname.endsWith('/quote')) {
      return respond(priced((await request.json()) as Cart));
    }

    if (pathname.endsWith('/orders/tracking')) {
      const { token } = (await request.json()) as { token: string };
      return Response.json({
        restaurantName: 'Harbor Grill',
        store: { slug: 'chicago', name: 'Harbor Grill Chicago', timeZone: 'America/Chicago' },
        number: Number(token.slice(-1)),
        type: 'pickup',
        status: hasPaid ? 'paid' : 'awaitingPayment',
        pickupAt: null,
        steps: [],
        lines: [],
        subtotal: usd(1200),
        discount: usd(0),
        staffDiscount: usd(0),
        refunded: usd(0),
        taxes: [],
        pricesIncludeTax: false,
        tip: usd(0),
        total: usd(1222),
        ...tracked(),
      });
    }

    if (pathname.endsWith('/orders/payment')) {
      const { token } = (await request.json()) as { token: string };
      return respond(found(token));
    }

    if (pathname.endsWith('/orders')) {
      const order = (await request.json()) as Order;
      orders.push({ ...order, key: request.headers.get('Idempotency-Key') });
      return respond(ordered(order));
    }

    if (pathname.endsWith('/test-payments')) {
      const sent = (await request.json()) as (typeof payments)[number];
      payments.push(sent);
      await slowPayment;
      const answer = paid(sent);
      hasPaid ||= 'state' in answer && answer.state === 'succeeded';
      return respond(answer);
    }

    if (pathname.endsWith('/checkout')) {
      return Response.json(options);
    }

    return Response.json({
      restaurantName: 'Harbor Grill',
      stores: [],
      currency: 'USD',
      pricesIncludeTax: false,
      store: {
        slug: 'chicago',
        name: 'Harbor Grill Chicago',
        timeZone: 'America/Chicago',
        isOpen: true,
        opensAt: null,
      },
      orderTypes,
      categories: [{ id: 'c1', name: 'Mains', itemIds: ['s1'] }],
      items: [soup],
      parts: [],
    });
  });
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  const page = render(
    <App queryClient={queryClient} router={createAppRouter(queryClient, history)} />,
  );
  return { ...page, refresh: () => act(() => queryClient.refetchQueries()) };
}

const payButton = (total = '$12.22') => screen.findByRole('button', { name: `Pay ${total}` }, wait);
/** Waits until the total on the button is the server's. */
async function pay(total?: string) {
  const button = await payButton(total);
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'), wait);
  await userEvent.click(button);
}
const cart = () => JSON.parse(localStorage.getItem('storefront-cart:chicago') ?? '[]') as unknown[];
const heading = (name: string) => screen.findByRole('heading', { level: 1, name }, wait);

test('the cart leads to the checkout', async () => {
  open('/chicago/cart');
  await userEvent.click(await screen.findByRole('link', { name: 'Go to checkout' }, wait));

  expect(await heading('Checkout')).toHaveFocus();
});

test('the checkout lists the dishes, and the parts of a combo with their choices', async () => {
  const [soup] = quote({ orderType: 'pickup' } as Cart).lines;
  const choice = (name: string) => ({ id: name, name, price: usd(0), isSoldOut: false });
  const part = (name: string, options: string[]) => ({
    ...choice(name),
    menuItemId: name,
    optionId: name,
    options: options.map(choice),
    problem: null,
  });
  priced = (cart) =>
    quote(cart, {
      lines: [
        soup,
        {
          ...soup,
          menuItemId: 'm1',
          name: 'Burger meal',
          quantity: 1,
          options: [choice('Gift box')],
          parts: [part('Burger', ['No pickles', 'Bacon']), part('Cola', [])],
          total: usd(1600),
        },
      ],
    });
  open();

  const order = await screen.findByRole('region', { name: 'Your order' }, wait);
  const [first, second] = within(order).getAllByRole('listitem');
  expect(first).toHaveTextContent('2 × Soup$12.00');
  expect(second).toHaveTextContent('1 × Burger mealGift boxBurger, No pickles, BaconCola$16.00');
});

test('a customer picks a time and a tip, and pays', async () => {
  open();
  expect(await screen.findByLabelText('Name', {}, wait)).toHaveValue('Maya Collins');
  expect(screen.getByText(/don.t enter real details/)).toBeVisible();
  await userEvent.selectOptions(screen.getByLabelText('Pickup time'), '12:00 PM');
  await userEvent.click(screen.getByRole('radio', { name: /20%/ }));
  await pay('$14.44');

  expect(await heading('Order 1 is placed')).toHaveFocus();
  expect(orders).toHaveLength(1);
  expect(orders[0]).toMatchObject({
    cart: { orderType: 'pickup', tip: { percent: 20 }, lines: [{ menuItemId: 's1', quantity: 2 }] },
    total: usd(1444),
    contact: sample.contact,
    address: null,
    pickupAt: noon,
    instructions: null,
    replaces: null,
  });
  expect(orders[0]?.key).toMatch(/^[\da-f-]{36}$/);
  expect(payments).toEqual([{ clientSecret: 'secret-1', approve: true }]);
  expect(cart()).toEqual([]);
});

test('a surcharge has its own line before anything is paid', async () => {
  priced = (asked) =>
    quote(asked, { surcharge: { name: 'Sunday surcharge (10%)', amount: usd(120) } });
  open();

  expect(await screen.findByText('Sunday surcharge (10%)', {}, wait)).toBeInTheDocument();
  expect(screen.getByText('$1.20')).toBeInTheDocument();
});

const withCodes = (asked: Cart, promo: object = {}) =>
  quote(asked, {
    takesPromoCodes: true,
    promo: asked.promoCode
      ? { code: 'SPRING', discount: usd(120), minimum: null, problem: null, ...promo }
      : null,
    ...(asked.promoCode ? { total: usd(1100) } : {}),
  });
const promoField = () => screen.findByLabelText('Promo code (optional)', {}, wait);

test('a promo code lowers the total and goes with the order', async () => {
  priced = (asked) => withCodes(asked);
  open();
  await userEvent.type(await promoField(), ' spring {Enter}');

  expect(await screen.findByText('Discount (SPRING)')).toBeInTheDocument();
  expect(screen.getByText('-$1.20')).toBeInTheDocument();
  expect(orders).toEqual([]);
  await pay('$11.00');
  await heading('Order 1 is placed');
  expect(orders[0]).toMatchObject({ cart: { promoCode: 'spring' }, total: usd(1100) });
});

test('a promo code is taken off again', async () => {
  priced = (asked) => withCodes(asked);
  open();
  await userEvent.type(await promoField(), 'spring');
  await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
  await payButton('$11.00');
  await userEvent.click(screen.getByRole('button', { name: 'Remove' }));

  expect(await promoField()).toHaveValue('');
  expect(await promoField()).toHaveFocus();
  await pay();
  await heading('Order 1 is placed');
  expect(orders[0]?.cart.promoCode).toBeUndefined();
});

test('a typed code that was not applied is asked about before paying', async () => {
  priced = (asked) => withCodes(asked);
  open();
  await userEvent.type(await promoField(), 'spring');
  await pay();

  expect(await screen.findByText('Apply this code first, or clear it.')).toBeVisible();
  expect(await promoField()).toHaveFocus();
  expect(orders).toEqual([]);
  await userEvent.clear(await promoField());
  await pay();
  await heading('Order 1 is placed');
});

test.each([
  ['notFound', null, 'This code isn’t valid here.'],
  ['notStarted', null, 'This code doesn’t work yet.'],
  ['ended', null, 'This code has ended.'],
  ['usedUp', null, 'This code has been used up.'],
  ['belowMinimum', usd(2000), 'This code needs items for $20.00 or more.'],
])('a code that can not be used says why: %s', async (reason, minimum, text) => {
  priced = (asked) => {
    const answer = withCodes(asked, { problem: reason, minimum, discount: usd(0) });
    return asked.promoCode
      ? { ...answer, total: usd(1222), canBePlaced: false, problems: ['promoCodeNotUsable'] }
      : answer;
  };
  open();
  await userEvent.type(await promoField(), 'spring{Enter}');

  expect(await screen.findByText(text)).toBeVisible();
  expect(await promoField()).toHaveAttribute('aria-invalid', 'true');
  expect(screen.getByText('Remove the promo code to order without it.')).toBeVisible();
  expect(screen.queryByText(/^Discount/)).not.toBeInTheDocument();
  expect(await payButton()).toHaveAttribute('aria-disabled', 'true');

  await userEvent.type(await promoField(), '{Backspace}');
  expect(screen.queryByText(text)).not.toBeInTheDocument();
  await userEvent.clear(await promoField());
  await pay();
  await heading('Order 1 is placed');
});

test('a code whose last use went while paying says so', async () => {
  priced = (asked) => withCodes(asked);
  ordered = ({ cart: asked }) =>
    asked.promoCode
      ? problem(409, 'checkout.not_orderable', {
          quote: {
            ...withCodes(asked, { problem: 'usedUp', discount: usd(0) }),
            total: usd(1222),
            canBePlaced: false,
            problems: ['promoCodeNotUsable'],
          },
        })
      : placed(orders.length);
  open();
  await userEvent.type(await promoField(), 'spring{Enter}');
  await pay('$11.00');

  expect(await screen.findByText('This code has been used up.')).toBeVisible();
  expect(screen.getByText('Nothing was charged.')).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Remove' }));
  await pay();
  await heading('Order 2 is placed');
});

test('the price of an unpaid order keeps its use of the code', async () => {
  const asked: Cart[] = [];
  priced = (sent) => {
    asked.push(sent);
    return withCodes(sent);
  };
  const { refresh } = open();
  await userEvent.type(await promoField(), 'spring{Enter}');
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay('$11.00');
  await screen.findByRole('alert');
  await refresh();

  expect(asked.at(-1)).toMatchObject({ promoCode: 'spring', replaces: 'token-1' });
  expect(asked[0]).not.toHaveProperty('replaces');
});

test('an order whose answer was lost keeps its use of the code', async () => {
  const asked: Cart[] = [];
  priced = (sent) => {
    asked.push(sent);
    return withCodes(sent);
  };
  ordered = lost;
  const { refresh } = open();
  await userEvent.type(await promoField(), 'spring{Enter}');
  await pay('$11.00');
  await screen.findByRole('alert');
  await refresh();
  expect(asked.at(-1)).toMatchObject({ promoCode: 'spring', attempt: orders[0]?.key });

  ordered = () => placed(1);
  await pay('$11.00');
  await heading('Order 1 is placed');
  expect(orders[1]?.key).toBe(orders[0]?.key);
});

test.each([
  [409, 'checkout.pickup_time_gone', 'That time was just taken. Choose another.'],
  [503, 'checkout.payment_unavailable', /pay/],
])(
  'a changed order names the one whose answer was lost, also after a %i',
  async (status, code, text) => {
    ordered = lost;
    open();
    await pay();
    await screen.findByRole('alert');

    ordered = () => problem(status, code);
    await userEvent.click(screen.getByRole('radio', { name: /15%/ }));
    await pay('$14.44');
    await waitFor(() => expect(orders).toHaveLength(2), wait);
    if (typeof text === 'string') {
      await screen.findByText(text);
    } else {
      await screen.findByRole('alert');
    }

    ordered = () => placed(1);
    await userEvent.click(screen.getByRole('radio', { name: /20%/ }));
    await pay('$14.44');
    await heading('Order 1 is placed');

    expect(orders.map((order) => order.replacesAttempt)).toEqual([
      null,
      orders[0]?.key,
      orders[0]?.key,
    ]);
  },
);

test('a price that does not load after a code keeps what was typed', async () => {
  priced = (asked) => (asked.promoCode ? problem(429, 'request.rate_limited') : withCodes(asked));
  open();
  await userEvent.clear(await screen.findByLabelText('Name', {}, wait));
  await userEvent.type(screen.getByLabelText('Name'), 'Ana');
  await userEvent.type(await promoField(), 'spring{Enter}');

  const again = await screen.findByRole('button', { name: 'Try again' }, wait);
  expect(screen.getByLabelText('Name')).toHaveValue('Ana');
  expect(await payButton()).toHaveAttribute('aria-disabled', 'true');
  priced = (asked) => withCodes(asked);
  await userEvent.click(again);
  await pay('$11.00');
  await heading('Order 1 is placed');
  expect(orders[0]?.contact.name).toBe('Ana');
});

test('a code that leaves nothing to pay says so before paying', async () => {
  priced = (asked) => withCodes(asked, { discount: usd(1200) });
  const free = priced;
  priced = (asked) => (asked.promoCode ? { ...free(asked), total: usd(0) } : free(asked));
  open();
  await userEvent.type(await promoField(), 'spring{Enter}');

  expect(await screen.findByText(/leaves nothing to pay/)).toBeVisible();
  expect(await payButton('$0.00')).toHaveAttribute('aria-disabled', 'true');
});

test('why a code is refused is read out', async () => {
  priced = (asked) => withCodes(asked, { problem: 'ended', discount: usd(0) });
  open();
  await promoField();
  const regions = screen.getAllByRole('status');
  await userEvent.type(await promoField(), 'spring{Enter}');

  const reason = await screen.findByText('This code has ended.');
  expect(regions.some((region) => region.contains(reason))).toBe(true);
});

test('a restaurant without promo codes asks for none', async () => {
  open();
  await payButton();

  expect(screen.queryByLabelText('Promo code (optional)')).not.toBeInTheDocument();
});

test('a delivery needs an address', async () => {
  options.sample = null;
  open();
  await userEvent.click(await screen.findByRole('radio', { name: 'Delivery' }, wait));
  await pay('$17.77');

  expect(await screen.findAllByText('Required.')).toHaveLength(7);
  expect(orders).toEqual([]);
  expect(screen.queryByText(/don.t enter real details/)).not.toBeInTheDocument();

  for (const [label, text] of [
    ['Name', 'Ana'],
    ['Email', 'ana@example.test'],
    ['Phone', '1'],
    ['Street address', '1 Road'],
    ['City or suburb', 'Austin'],
    ['State or region', 'TX'],
    ['Postal code', '78701'],
  ] as const) {
    await userEvent.type(screen.getByLabelText(label), text);
  }

  await pay('$17.77');
  await heading('Order 1 is placed');
  expect(orders[0]?.address).toEqual({
    line1: '1 Road',
    line2: null,
    city: 'Austin',
    region: 'TX',
    postalCode: '78701',
  });
  expect(orders[0]?.pickupAt).toBeNull();
});

test('a shared restaurant takes only its made-up details', async () => {
  options = { ...options, takesOwnDetails: false, instructions: ['Extra napkins'] };
  open();

  expect(await screen.findByLabelText('Email', {}, wait)).toHaveAttribute('readonly');
  await userEvent.selectOptions(screen.getByLabelText('Note (optional)'), 'Extra napkins');
  await pay();
  await heading('Order 1 is placed');
  expect(orders[0]?.instructions).toBe('Extra napkins');
});

test('a tip of their own is checked before it is priced', async () => {
  const tips: unknown[] = [];
  priced = (asked) => {
    tips.push(asked.tip);
    return quote(asked);
  };
  open();
  await userEvent.click(await screen.findByRole('radio', { name: 'Other amount' }, wait));
  await userEvent.type(screen.getByLabelText('Tip amount'), '100.01');
  expect(await screen.findByText('Enter an amount up to 100, such as 5.00.')).toBeVisible();
  await userEvent.click(await payButton());
  expect(orders).toEqual([]);

  await userEvent.clear(screen.getByLabelText('Tip amount'));
  await userEvent.type(screen.getByLabelText('Tip amount'), '3.50');
  await payButton('$14.44');
  expect(tips.filter(Boolean).at(-1)).toEqual({ amount: usd(350) });
  expect(tips).not.toContainEqual({ amount: usd(10001) });
});

test('a declined card can be tried again on the same order', async () => {
  open();
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Your card was declined. Nothing was charged.',
  );
  expect(cart()).toHaveLength(1);

  await userEvent.click(screen.getByRole('radio', { name: /approved/ }));
  await pay();
  await heading('Order 1 is placed');
  expect(orders).toHaveLength(1);
  expect(payments.map(({ clientSecret }) => clientSecret)).toEqual(['secret-1', 'secret-1']);
});

test('an order changed after a decline takes the place of the first', async () => {
  open();
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  await screen.findByRole('alert');
  await userEvent.click(screen.getByRole('radio', { name: /approved/ }));
  await userEvent.click(screen.getByRole('radio', { name: /15%/ }));
  await pay('$14.44');

  await heading('Order 2 is placed');
  expect(orders.map(({ replaces }) => replaces)).toEqual([null, 'token-1']);
  expect(orders[1]?.key).not.toBe(orders[0]?.key);
});

test('a total that changed is shown before anything is paid', async () => {
  const now = usd(1300);
  ordered = ({ total, cart: asked }) => {
    if (total.amount === now.amount) {
      return placed(1);
    }

    priced = (cart) => quote(cart, { total: now });
    return problem(409, 'checkout.total_changed', { quote: quote(asked, { total: now }) });
  };
  open();
  await pay();
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'The total changed from $12.22 to $13.00. Nothing was charged. Check it, then pay.',
  );
  expect(payments).toEqual([]);

  await pay('$13.00');
  await heading('Order 1 is placed');
  expect(orders[1]?.total).toEqual(now);
});

test('a dish that sold out sends the customer back to the cart', async () => {
  const soldOut = (asked: Cart) => ({
    ...quote(asked, { canBePlaced: false }),
    lines: [{ ...quote(asked).lines[0], problem: 'soldOut', unitPrice: usd(0), total: usd(0) }],
  });
  ordered = ({ cart: asked }) => {
    priced = soldOut;
    return problem(409, 'checkout.not_orderable', { quote: soldOut(asked) });
  };
  open();
  await pay();

  expect(await screen.findByText(/Something in your cart can.t be ordered now/)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Change your cart' })).toBeVisible();
  expect(await payButton()).toHaveAttribute('aria-disabled', 'true');
  expect(
    within(screen.getByRole('region', { name: 'Your order' })).getByRole('listitem'),
  ).toHaveTextContent(/^2 × SoupSold out\. Remove it to order the rest\.$/);
});

test('a dish that left the menu while paying is still named', async () => {
  const gone = (asked: Cart) => ({
    ...quote(asked, { canBePlaced: false }),
    lines: [
      {
        ...quote(asked).lines[0],
        name: null,
        problem: 'notOnMenu',
        unitPrice: usd(0),
        total: usd(0),
      },
    ],
  });
  ordered = ({ cart: asked }) => {
    priced = gone;
    return problem(409, 'checkout.not_orderable', { quote: gone(asked) });
  };
  open();
  await pay();

  expect(
    await screen.findByText('No longer on the menu. Remove it to order the rest.'),
  ).toBeVisible();
  expect(screen.getByText('2 × Soup')).toBeVisible();
});

test('a pickup time that is gone is chosen again', async () => {
  ordered = () => {
    options = { ...options, pickupTimes: [] };
    return problem(409, 'checkout.pickup_time_gone');
  };
  open();
  await userEvent.selectOptions(await screen.findByLabelText('Pickup time', {}, wait), '12:00 PM');
  await pay();

  expect(await screen.findByText('That time was just taken. Choose another.')).toBeVisible();
  expect(screen.getByLabelText('Pickup time')).toHaveValue('');
});

test('a lost connection while ordering sends the same request again', async () => {
  ordered = lost;
  open();
  await pay();
  expect(await screen.findByRole('alert')).toHaveTextContent(/Couldn.t reach the server/);

  ordered = () => placed(1);
  await pay();
  await heading('Order 1 is placed');
  expect(orders[1]).toEqual(orders[0]);
});

test('a lost connection while paying asks about the same payment again', async () => {
  paid = lost;
  open();
  await pay();
  expect(await screen.findByRole('alert')).toHaveTextContent(
    /The connection was lost while you paid.*you are never charged twice/,
  );

  paid = () => ({ state: 'succeeded' });
  await pay();
  await heading('Order 1 is placed');
  expect(orders).toHaveLength(1);
});

test('a page opened again finds out that the order was paid', async () => {
  paid = lost;
  const { unmount } = open();
  await pay();
  await screen.findByRole('alert');
  unmount();

  payments = [];
  paid = () => ({ state: 'succeeded' });
  open();
  await heading('Order 1 is placed');
  expect(payments).toEqual([{ clientSecret: 'secret-1', approve: null }]);
  expect(cart()).toEqual([]);
});

test('what pays an order is never stored', async () => {
  await loseThePayment();

  expect(localStorage.getItem('storefront-order:chicago')).toContain('token-1');
  expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain('secret');
});

test('an order from before a reload is asked about until what pays it is known', async () => {
  const order = { number: 7, token: 'token-7', total: usd(1222), state: 'open' };
  localStorage.setItem('storefront-order:chicago', JSON.stringify(order));
  found = () => problem(503, 'checkout.payment_unavailable');
  paid = () => ({ state: 'succeeded' });
  open();
  await payButton();
  expect(payments).toEqual([]);

  found = (token) => ({ provider: 'test', clientSecret: `of-${token}`, publicKey: null });
  expect(await heading('Order 7 is placed')).toBeVisible();
  expect(payments).toEqual([{ clientSecret: 'of-token-7', approve: null }]);
}, 15_000);

test('an order that was paid elsewhere is not paid again', async () => {
  open();
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  await screen.findByRole('alert');
  ordered = () => problem(409, 'checkout.already_paid');
  paid = () => ({ state: 'succeeded' });
  await userEvent.click(screen.getByRole('radio', { name: /15%/ }));
  await pay('$14.44');

  await heading('Order 1 is placed');
  expect(payments.at(-1)).toEqual({ clientSecret: 'secret-1', approve: null });
});

test('an order whose time ran out is placed anew', async () => {
  paid = () => ({ state: 'cancelled' });
  tracked = () => ({ status: 'expired' });
  open();
  await pay();
  expect(await screen.findByRole('alert')).toHaveTextContent('The time to pay ran out');

  paid = () => ({ state: 'succeeded' });
  tracked = () => ({});
  await pay();
  await heading('Order 2 is placed');
  expect(orders[1]?.replaces).toBeNull();
  expect(orders[1]?.key).not.toBe(orders[0]?.key);
});

test('a slow payment says so and asks for no other', async () => {
  paid = () => ({ state: 'processing' });
  open();
  await pay();

  await heading('Order 1 is waiting for your payment');
  expect(screen.getByText(/don.t need to pay again/)).toBeVisible();
  expect(cart()).toEqual([]);
});

/** Pays, loses the answer and closes the page. */
async function loseThePayment() {
  paid = lost;
  const { unmount } = open();
  await pay();
  await screen.findByRole('alert');
  unmount();
}

test('a customer who paid finds out though the store has closed since', async () => {
  await loseThePayment();
  priced = (asked) => quote(asked, { canBePlaced: false, problems: ['storeClosed'] });
  paid = () => ({ state: 'succeeded' });
  open();

  expect(await heading('Order 1 is placed')).toBeVisible();
});

test('a payment whose answer was lost is checked without paying again', async () => {
  paid = ({ approve }) => (approve ? lost() : { state: 'succeeded' });
  open();
  await pay();

  expect(await heading('Order 1 is placed')).toBeVisible();
  expect(payments.map(({ approve }) => approve)).toEqual([true, null]);
});

test('an earlier order that was not paid is explained, and replaced', async () => {
  await loseThePayment();
  paid = ({ approve }) => ({ state: approve ? 'succeeded' : 'pending' });
  open();
  expect(
    await screen.findByText('Order 1 isn’t paid, and nothing was charged for it.', {}, wait),
  ).toBeVisible();

  await pay();
  await heading('Order 2 is placed');
  expect(orders.at(-1)?.replaces).toBe('token-1');
});

test('an order of another tab is not forgotten with this one', async () => {
  open();
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  await screen.findByRole('alert');
  const stored = 'storefront-order:chicago';
  const other = { ...(JSON.parse(localStorage.getItem(stored)!) as object), token: 'other-tab' };
  localStorage.setItem(stored, JSON.stringify(other));
  paid = () => ({ state: 'cancelled' });
  tracked = () => ({ status: 'expired' });
  await pay();
  await waitFor(() =>
    expect(screen.getByRole('alert')).toHaveTextContent('The time to pay ran out'),
  );

  paid = () => ({ state: 'succeeded' });
  tracked = () => ({});
  await pay();
  await heading('Order 2 is placed');
  expect(orders.at(-1)?.replaces).toBe('other-tab');
});

/** What another tab leaves behind once an order is paid, in the order that a browser tells it. */
function payInAnotherTab(order: object, left: unknown[] = []) {
  localStorage.setItem('storefront-order:chicago', JSON.stringify(order));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-order:chicago' }));
  });
  localStorage.setItem('storefront-cart:chicago', JSON.stringify(left));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
  });
}

test('an unpaid order that another tab pays is not called unpaid', async () => {
  const order = { number: 7, token: 'token-7', total: usd(1222), state: 'open' };
  localStorage.setItem('storefront-order:chicago', JSON.stringify(order));
  open();
  await screen.findByText(/Order 7 isn’t paid/, {}, wait);

  hasPaid = true;
  payInAnotherTab({ ...order, state: 'paid' });

  expect(await heading('Order 7 is placed')).toBeVisible();
});

test.each(['paid', 'processing'] as const)(
  'a lost payment that another tab finds %s is not called uncharged',
  async (state) => {
    const tea = { ...line, key: 's2:', menuItemId: 's2', name: 'Tea', quantity: 1 };
    paid = lost;
    open();
    await pay();
    await screen.findByText(/keeps checking/, {}, wait);

    paid = () => ({ state: state === 'paid' ? 'succeeded' : 'processing' });
    hasPaid = state === 'paid';
    const stored = JSON.parse(localStorage.getItem('storefront-order:chicago')!) as object;
    payInAnotherTab({ ...stored, state }, [tea]);

    const title = state === 'paid' ? 'Order 1 is placed' : 'Order 1 is waiting for your payment';
    expect(await heading(title)).toBeVisible();
    expect(screen.queryByText(/didn’t go through/)).not.toBeInTheDocument();
  },
);

test('a slow payment is still asked about when another tab orders again', async () => {
  paid = () => ({ state: 'processing' });
  open();
  await pay();
  await heading('Order 1 is waiting for your payment');

  const newer = { number: 9, token: 'token-9', total: usd(1222), state: 'open' };
  payInAnotherTab(newer);
  expect(await heading('Order 1 is waiting for your payment')).toBeVisible();
  const asked = payments.length;
  await waitFor(() => expect(payments.length).toBeGreaterThan(asked), { timeout: 8_000 });
  expect(payments.at(-1)?.clientSecret).toBe('secret-1');
}, 20_000);

test('a slow payment that ends does not take the place of a newer paid order', async () => {
  paid = () => ({ state: 'processing' });
  open();
  await pay();
  await heading('Order 1 is waiting for your payment');

  payInAnotherTab({ number: 9, token: 'token-9', total: usd(1222), state: 'paid' });
  hasPaid = true;
  paid = () => ({ state: 'succeeded' });

  await waitFor(
    () => expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Order 1 is placed'),
    { timeout: 15_000 },
  );
  expect(localStorage.getItem('storefront-order:chicago')).toContain('token-9');
}, 30_000);

test('a lost order that another tab replaced and paid leads to the paid one', async () => {
  paid = lost;
  open();
  await pay();
  await screen.findByText(/keeps checking/, {}, wait);

  hasPaid = true;
  tracked = () => ({ status: 'cancelled' });
  payInAnotherTab({ number: 9, token: 'token-9', total: usd(1222), state: 'paid' });
  paid = () => ({ state: 'cancelled' });

  await waitFor(
    () => expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Order 9'),
    { timeout: 15_000 },
  );
  expect(localStorage.getItem('storefront-order:chicago')).toContain('token-9');
}, 30_000);

test('an order paid in another tab opens instead of an older one', async () => {
  const older = { number: 3, token: 'token-3', total: usd(1222), state: 'paid' };
  localStorage.setItem('storefront-order:chicago', JSON.stringify(older));
  open();
  await payButton();

  hasPaid = true;
  payInAnotherTab({ ...older, number: 9, token: 'token-9' });

  expect(await heading('Order 9 is placed')).toBeVisible();
});

test('an order that another tab is still paying is left to it', async () => {
  open();
  await payButton();
  const order = { number: 9, token: 'token-9', total: usd(1222), state: 'open' };
  localStorage.setItem('storefront-order:chicago', JSON.stringify(order));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-order:chicago' }));
  });
  await pay();

  await heading('Order 1 is placed');
  expect(orders.at(-1)?.replaces).toBe('token-9');
  expect(payments.map(({ clientSecret }) => clientSecret)).toEqual(['secret-1']);
});

test('a page that found out a lost payment was not made stops saying that it checks', async () => {
  paid = ({ approve }) => (approve ? lost() : { state: 'pending' });
  open();
  await pay();

  expect(await screen.findByText(/That payment didn’t go through/, {}, wait)).toBeVisible();
  expect(screen.queryByText(/keeps checking/)).not.toBeInTheDocument();
});

test('a slow payment is mentioned after a reload with something left in the cart', async () => {
  const order = { number: 8, token: 'token-8', total: usd(1222), state: 'processing' };
  localStorage.setItem('storefront-order:chicago', JSON.stringify(order));
  paid = () => ({ state: 'processing' });
  const { refresh } = open();
  expect(
    await screen.findByText(/payment for order 8 is still being processed/, {}, wait),
  ).toBeVisible();

  paid = () => ({ state: 'succeeded' });
  await refresh();
  expect(await screen.findByText('Order 8 is paid.', {}, wait)).toBeVisible();
});

test('an order that the browser can not store is still replaced', async () => {
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new DOMException('Full', 'QuotaExceededError');
  });
  localStorage['storefront-cart:chicago'] = JSON.stringify([line]);
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
  open('/chicago/checkout', []);
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  await screen.findByRole('alert');
  await userEvent.click(screen.getByRole('radio', { name: /approved/ }));
  await userEvent.click(screen.getByRole('radio', { name: /15%/ }));
  await pay('$14.44');
  await heading('Order 2 is placed');
  vi.restoreAllMocks();

  expect(orders.at(-1)?.replaces).toBe('token-1');
});

test.each([
  ['succeeded', 'Order 1 is placed', []],
  ['pending', 'Checkout', [line]],
])('a slow payment that is %s in the end is told', async (state, title, left) => {
  paid = () => ({ state: 'processing' });
  const { refresh } = open();
  await pay();
  await heading('Order 1 is waiting for your payment');
  paid = () => ({ state });
  await refresh();

  await heading(title);
  expect(cart()).toEqual(left);
  if (state === 'pending') {
    expect(screen.getByText('Order 1 isn’t paid, and nothing was charged for it.')).toBeVisible();
    paid = () => ({ state: 'succeeded' });
    await pay();
    await heading('Order 2 is placed');
    expect(orders.at(-1)?.replaces).toBe('token-1');
  }
});

test('a store that stops deliveries leaves pickup to choose', async () => {
  const { refresh } = open();
  await userEvent.click(await screen.findByRole('radio', { name: 'Delivery' }, wait));
  await payButton('$17.77');
  orderTypes = ['pickup'];
  priced = (asked) =>
    asked.orderType === 'delivery'
      ? quote(asked, { canBePlaced: false, problems: ['orderTypeOff'] })
      : quote(asked);
  await refresh();
  expect(await screen.findByText(/isn.t taking delivery orders/)).toBeVisible();
  await userEvent.click(screen.getByRole('radio', { name: 'Pickup' }));
  await pay();

  await heading('Order 1 is placed');
});

test('a store that stops tips drops the tip', async () => {
  const { refresh } = open();
  await userEvent.click(await screen.findByRole('radio', { name: 'Other amount' }, wait));
  await userEvent.type(screen.getByLabelText('Tip amount'), 'x');
  priced = (asked) => quote(asked, { tipPercentages: [] });
  await refresh();
  await waitFor(() => expect(screen.queryByLabelText('Tip amount')).not.toBeInTheDocument());
  await pay();

  await heading('Order 1 is placed');
});

test('two quick taps order once', async () => {
  open();
  const button = await payButton();
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'), wait);
  // Both come before the page is drawn again.
  act(() => {
    button.click();
    button.click();
  });

  await heading('Order 1 is placed');
  expect(orders).toHaveLength(1);
  expect(payments).toHaveLength(1);
});

test('what the server refuses is shown at its field', async () => {
  ordered = () =>
    problem(400, 'request.invalid', { errors: { 'Contact.Phone': ['Use one line.'] } });
  open();
  await pay();

  expect(await screen.findByText('Use one line.')).toBeVisible();
  expect(screen.getByLabelText('Phone')).toHaveAttribute('aria-invalid', 'true');
});

test('a restaurant that takes no payments now says so', async () => {
  options.payment = null;
  open();

  expect(await screen.findByText(/can.t take payments right now/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^Pay/ })).not.toBeInTheDocument();
});

test('an empty cart has nothing to pay', async () => {
  open('/chicago/checkout', []);

  expect(await screen.findByText('Your cart is empty.', {}, wait)).toBeVisible();
  expect(within(screen.getByRole('main')).queryByRole('button')).not.toBeInTheDocument();
});

/** Orders with a card that is declined; then the store takes something off that order, which gets a new payment. */
async function declinedThenDiscounted() {
  const page = open();
  await userEvent.click(await screen.findByRole('radio', { name: /declined/ }, wait));
  await pay();
  await screen.findByRole('alert');
  found = () => ({ provider: 'test', clientSecret: 'secret-new', publicKey: null });
  paid = ({ clientSecret, approve }) =>
    clientSecret === 'secret-new'
      ? { state: approve ? 'succeeded' : 'pending' }
      : { state: 'cancelled' };
  tracked = () => ({
    lines: [
      {
        id: 'l1',
        kind: 'item',
        parentLineId: null,
        name: 'Soup',
        quantity: 2,
        options: [],
        total: usd(1200),
      },
    ],
    discount: usd(300),
    staffDiscount: usd(300),
    total: usd(922),
  });
  payments = [];
  return page;
}

test('an unpaid order the store took something off is paid as it is', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();

  await heading('Pay order 1');
  expect(screen.getByText('Discount from the store')).toBeVisible();
  expect(screen.getByText('-$3.00')).toBeVisible();
  await pay('$9.22');

  await heading('Order 1 is placed');
  expect(payments).toEqual([{ clientSecret: 'secret-new', approve: true }]);
  expect(orders).toHaveLength(1);
  expect(cart()).toEqual([]);
});

test.each([
  ['succeeded', 'Order 1 is placed'],
  ['processing', 'Order 1 is waiting for your payment'],
])(
  'what was added to the cart after an order stays when its payment is %s',
  async (state, title) => {
    const { refresh } = await declinedThenDiscounted();
    const tea = { ...line, key: 's2:', menuItemId: 's2', name: 'Tea', quantity: 1 };
    act(() => {
      localStorage.setItem(
        'storefront-cart:chicago',
        JSON.stringify([{ ...line, quantity: line.quantity + 1 }, tea]),
      );
      window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
    });
    await refresh();
    await heading('Pay order 1');
    paid = () => ({ state });
    await pay('$9.22');

    await heading(title);
    expect(cart()).toEqual([{ ...line, quantity: 1 }, tea]);
  },
);

test('an order that is heard to be paid twice leaves the cart once', async () => {
  const { refresh } = await declinedThenDiscounted();
  localStorage.setItem('storefront-cart:chicago', JSON.stringify([{ ...line, quantity: 5 }]));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
  });
  await refresh();
  await heading('Pay order 1');
  let answer = () => {};
  paid = () => ({ state: 'succeeded' });
  slowPayment = new Promise((resolve) => (answer = resolve));
  await pay('$9.22');
  await waitFor(() => expect(payments).toHaveLength(1));
  const discounted = tracked();
  tracked = () => ({ ...discounted, status: 'paid' });
  await refresh();
  await heading('Order 1 is placed');
  await act(async () => {
    answer();
    await new Promise((resolve) => setTimeout(resolve, 50));
  });

  expect(cart()).toEqual([{ ...line, quantity: 3 }]);
});

test('a slow payment that fails puts its dishes back next to what was left', async () => {
  const { refresh } = await declinedThenDiscounted();
  const tea = { ...line, key: 's2:', menuItemId: 's2', name: 'Tea', quantity: 1 };
  localStorage.setItem('storefront-cart:chicago', JSON.stringify([line, tea]));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
  });
  await refresh();
  await heading('Pay order 1');
  paid = () => ({ state: 'processing' });
  await pay('$9.22');
  await heading('Order 1 is waiting for your payment');
  expect(cart()).toEqual([tea]);
  paid = () => ({ state: 'pending' });
  await refresh();

  await waitFor(() => expect(cart()).toEqual([line, tea]), wait);
});

test('an order that is paid after its first payment failed leaves the cart again', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();
  await heading('Pay order 1');
  paid = () => ({ state: 'processing' });
  await pay('$9.22');
  await heading('Order 1 is waiting for your payment');
  paid = () => ({ state: 'pending' });
  await refresh();
  await waitFor(() => expect(cart()).toEqual([line]), wait);
  await heading('Pay order 1');
  paid = () => ({ state: 'succeeded' });
  await pay('$9.22');
  await heading('Order 1 is placed');

  expect(cart()).toEqual([]);
});

test('what another tab already did with the cart is not done again', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();
  await heading('Pay order 1');
  paid = () => ({ state: 'processing' });
  await pay('$9.22');
  await heading('Order 1 is waiting for your payment');
  const stored = JSON.parse(localStorage.getItem('storefront-order:chicago')!) as object;
  localStorage.setItem('storefront-order:chicago', JSON.stringify({ ...stored, state: 'open' }));
  localStorage.setItem('storefront-cart:chicago', JSON.stringify([line]));
  act(() => {
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
  });
  paid = () => ({ state: 'pending' });
  await refresh();
  await heading('Pay order 1');

  expect(cart()).toEqual([line]);
});

test('paying at the moment the price goes down shows the new price first', async () => {
  await declinedThenDiscounted();
  await pay();

  await heading('Pay order 1');
  expect(orders).toHaveLength(1);
  expect(
    payments.every(({ clientSecret, approve }) => clientSecret === 'secret-1' && approve === false),
  ).toBe(true);
});

test('a page opened again still pays the order with its discount', async () => {
  const { unmount } = await declinedThenDiscounted();
  unmount();
  open();

  await heading('Pay order 1');
  await userEvent.click(screen.getByRole('radio', { name: /declined/ }));
  await pay('$9.22');
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Your card was declined. Nothing was charged.',
  );
  await userEvent.click(screen.getByRole('radio', { name: /approved/ }));
  await pay('$9.22');
  await heading('Order 1 is placed');
});

test('a new payment that is known a moment later is waited for', async () => {
  await declinedThenDiscounted();
  let asked = 0;
  const renewed = found;
  found = (token) => (++asked > 1 ? renewed(token) : placed(1).payment);
  await pay();

  await heading('Pay order 1');
  expect(orders).toHaveLength(1);
});

test('a lost answer while paying the cheaper order is checked, and the outcome said', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();
  await heading('Pay order 1');
  paid = ({ approve }) => (approve ? lost() : { state: 'pending' });
  await pay('$9.22');

  expect(await screen.findByText(/Order 1 isn’t paid, and nothing was charged/)).toBeVisible();
  expect(screen.queryByText(/keeps checking/)).not.toBeInTheDocument();
});

test('changing the order instead gives the discount up, and can be undone', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();
  await heading('Pay order 1');
  await userEvent.click(screen.getByRole('button', { name: 'Change the order' }));

  expect(await heading('Checkout')).toHaveFocus();
  expect(screen.getByText(/took \$3.00 off order 1/)).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Pay order 1' }));
  expect(await heading('Pay order 1')).toHaveFocus();
});

test('an order with a discount that was cancelled leads back to the cart', async () => {
  const { refresh } = await declinedThenDiscounted();
  await refresh();
  await heading('Pay order 1');
  const discounted = tracked();
  tracked = () => ({ ...discounted, status: 'cancelled' });
  await refresh();

  await heading('Checkout');
  expect(screen.getByText('Order 1 isn’t paid, and nothing was charged for it.')).toBeVisible();
  expect(localStorage.getItem('storefront-order:chicago')).toBeNull();
});
