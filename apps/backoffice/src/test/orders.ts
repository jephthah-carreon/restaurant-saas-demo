import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { austin } from './serve';

export const minutesAgo = (minutes: number) =>
  new Date(Date.now() - minutes * 60_000).toISOString();

export const usd = (amount: number) => ({ amount, currency: 'USD' });
export const details: BackofficeSchemas['OrderResponse'] = {
  id: 'order-12',
  storeId: austin.id,
  storeName: austin.name,
  number: 12,
  businessDate: '2026-12-24',
  placedAt: minutesAgo(13),
  source: 'web',
  type: 'delivery',
  status: 'paid',
  paymentStatus: 'paid',
  pickupAt: null,
  tableNumber: null,
  customer: { name: 'Sam Diaz', email: 'sam@example.test', phone: '555 0100' },
  address: { line1: '1 Main St', line2: null, city: 'Austin', region: 'TX', postalCode: '78701' },
  instructions: 'Ring twice',
  detailsErased: false,
  lines: [
    {
      id: 'l1',
      kind: 'item',
      parentLineId: null,
      name: 'Classic burger',
      quantity: 2,
      options: ['No onion'],
      unitPrice: usd(1000),
      total: usd(2000),
      discount: usd(0),
    },
  ],
  discounts: [{ kind: 'promoCode', code: 'SPRING', reason: null, amount: usd(200) }],
  taxes: [{ name: 'Sales tax', rate: 0.0825, amount: usd(165) }],
  pricesIncludeTax: false,
  subtotal: usd(2000),
  charges: usd(0),
  discount: usd(200),
  tax: usd(165),
  tip: usd(300),
  total: usd(2465),
  refunded: usd(0),
  payments: [
    {
      state: 'succeeded',
      amount: usd(2465),
      method: 'card',
      cardBrand: 'visa',
      cardLast4: '4242',
      paidAt: minutesAgo(12),
    },
  ],
  history: [
    { to: 'awaitingPayment', at: minutesAgo(13), actorType: 'customer', actorName: null },
    { to: 'paid', at: minutesAgo(12), actorType: 'system', actorName: null },
    { to: 'preparing', at: minutesAgo(5), actorType: 'staffMember', actorName: 'Alex Kim' },
  ],
  nextStatuses: ['preparing'],
  canChange: true,
  readOnlyReason: null,
  canDiscount: false,
  canRefund: false,
  canCancel: false,
  refunds: [],
  etag: '"12"',
};

export const page = (orders: BackofficeSchemas['OrderSummaryResponse'][]) => ({
  storeId: austin.id,
  storeName: austin.name,
  orders,
  nextCursor: null,
});
export const summary = (number: number, etag: string, total = 2465) => ({
  id: `order-${number}`,
  number,
  businessDate: '2026-12-24',
  placedAt: minutesAgo(3),
  source: 'web' as const,
  type: 'pickup' as const,
  status: 'awaitingPayment' as const,
  paymentStatus: 'unpaid' as const,
  refundFailed: false,
  customerName: 'Sam Diaz',
  detailsErased: false,
  tableNumber: null,
  pickupAt: null,
  total: usd(total),
  etag,
});

/** Two meals for 30.00, each of a burger without pickles and a cola. The API shows a combo at the price of the whole. */
export const mealLines: BackofficeSchemas['OrderResponse']['lines'] = [
  {
    ...details.lines[0]!,
    id: 'm',
    kind: 'combo',
    name: 'Burger meal',
    options: [],
    unitPrice: usd(1500),
    total: usd(3000),
  },
  {
    ...details.lines[0]!,
    id: 'b',
    kind: 'comboPart',
    parentLineId: 'm',
    name: 'Burger',
    options: ['No pickles'],
    unitPrice: usd(1257),
    total: usd(2514),
  },
  {
    ...details.lines[0]!,
    id: 'c',
    kind: 'comboPart',
    parentLineId: 'm',
    name: 'Cola',
    options: [],
    unitPrice: usd(243),
    total: usd(486),
  },
];
