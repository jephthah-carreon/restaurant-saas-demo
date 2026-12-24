import { expect, test } from 'vitest';
import { details, usd } from '../../test/orders';
import { emptyRefund, leftOf, offered } from './refund-form';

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
  const line = { id: 'l1', name: 'Classic burger', quantity: 1 };

  expect(offered(filled, { amount: 900, tip: 0, lines: [line] })).toMatchObject({
    kind: 'lines',
    quantities: { l1: '1' },
    tip: '',
  });
  expect(offered(filled, { amount: 0, tip: 0, lines: [] }).kind).toBe('full');
});
