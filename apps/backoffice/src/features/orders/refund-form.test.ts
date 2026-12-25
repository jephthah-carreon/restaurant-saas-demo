import { expect, test } from 'vitest';
import { details, mealLines, usd } from '../../test/orders';
import { emptyRefund, leftOf, offered, toRequest } from './refund-form';

test('a line that cost nothing is not offered', () => {
  const [burger] = details.lines;
  const free = { ...burger!, id: 'l2', total: usd(0) };
  const taken = { ...burger!, id: 'l3', total: usd(500), discount: usd(500) };

  expect(leftOf({ ...details, lines: [burger!, free, taken] }).lines.map(({ id }) => id)).toEqual([
    'l1',
  ]);
});

test('what the order no longer has is left out of the form', () => {
  const filled = {
    ...emptyRefund,
    kind: 'lines' as const,
    quantities: { l1: '2', gone: '1' },
    tip: '1',
  };
  const line = { id: 'l1', comboId: null, name: 'Classic burger', quantity: 1 };

  expect(offered(filled, { amount: 900, tip: 0, lines: [line] })).toMatchObject({
    kind: 'lines',
    quantities: { l1: '1' },
    tip: '',
  });
  expect(offered(filled, { amount: 0, tip: 0, lines: [] }).kind).toBe('full');
});

test('a combo is left as often as one of its parts is', () => {
  const dip = { ...mealLines[2]!, id: 'd', name: 'Dip', unitPrice: usd(0), total: usd(0) };
  const given = (...lines: [string, number][]) =>
    leftOf({
      ...details,
      lines: [...mealLines, dip],
      refunds: [
        {
          id: 'r1',
          status: 'succeeded',
          amount: usd(100),
          tax: usd(0),
          tip: usd(0),
          reason: 'late',
          note: null,
          at: '2026-12-24T18:00:00Z',
          byName: null,
          lines: lines.map(([lineId, quantity]) => ({ lineId, quantity, amount: usd(100) })),
        },
      ],
    }).lines.map(({ id, quantity }) => [id, quantity]);

  expect(given(['b', 1])).toEqual([
    ['m', 2],
    ['b', 1],
    ['c', 2],
  ]);
  expect(given(['b', 2], ['c', 1])).toEqual([
    ['m', 1],
    ['c', 1],
  ]);
  expect(given(['b', 2], ['c', 2])).toEqual([]);
  expect(given(['m', 1], ['b', 1], ['c', 1])).toEqual([
    ['m', 1],
    ['b', 1],
    ['c', 1],
  ]);
});

test('a combo goes back with its parts, so they are not asked for again', () => {
  const left = leftOf({ ...details, lines: mealLines });
  const asked = (quantities: Record<string, string>) =>
    toRequest(offered({ ...emptyRefund, kind: 'lines', quantities }, left), 'USD').lines;

  expect(asked({ m: '1', b: '1' })).toEqual([{ lineId: 'm', quantity: 1 }]);
  expect(asked({ m: '0', b: '1' })).toEqual([{ lineId: 'b', quantity: 1 }]);
});
