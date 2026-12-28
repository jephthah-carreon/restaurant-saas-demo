import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { majorUnits, parseMinorUnits } from '@demo/ui/money';
import { z } from 'zod';
import type { refundReasons } from './order-names';
import type { Order } from './orders-query';

export type RefundRequest = BackofficeSchemas['OrderRefundRequest'];

export interface Left {
  /** What is left of the lines, tax included, without the tip. */
  amount: number;
  tip: number;
  /** A part of a combo names its combo, which goes back with all of its parts. */
  lines: { id: string; comboId: string | null; name: string; quantity: number }[];
}

const countedRefunds = (order: Order) =>
  order.refunds.filter(({ status, reason }) => status !== 'failed' && reason !== 'unusedPayment');

/** How many of a line didn't go back yet. */
export function quantityLeftIn(order: Order) {
  const back = new Map<string, number>();
  for (const { lineId, quantity } of countedRefunds(order).flatMap(({ lines }) => lines)) {
    back.set(lineId, (back.get(lineId) ?? 0) + quantity);
  }

  return ({ id, quantity }: Order['lines'][number]) => quantity - (back.get(id) ?? 0);
}

/** What can still go back of an order. The server has the last word; this is what the form offers. */
export function leftOf(order: Order): Left {
  const tip = countedRefunds(order).reduce(
    (left, refund) => left - refund.tip.amount,
    order.tip.amount,
  );
  const quantityLeft = quantityLeftIn(order);
  return {
    amount: order.total.amount - order.refunded.amount - tip,
    tip,
    // A line that cost nothing has nothing to give back.
    lines: order.lines.flatMap((line) => {
      const { id, parentLineId, name, total, discount } = line;
      const parts = order.lines.filter((part) => part.parentLineId === id);
      // Without a price of its own, a combo is worth what is left of its parts.
      const isOnlyParts =
        parts.length > 0 &&
        parts.reduce((sum, part) => sum + part.total.amount, 0) === total.amount;
      const left = isOnlyParts
        ? Math.min(
            quantityLeft(line),
            Math.max(
              0,
              ...parts.filter((part) => part.total.amount > part.discount.amount).map(quantityLeft),
            ),
          )
        : quantityLeft(line);
      return total.amount > discount.amount && left > 0
        ? [{ id, comboId: parentLineId, name, quantity: left }]
        : [];
    }),
  };
}

export const emptyRefund = {
  kind: 'full' as 'full' | 'lines' | 'amount',
  quantities: {} as Record<string, string>,
  amount: '',
  tip: '',
  reason: '',
  note: '',
  cancel: false,
};

export type RefundValues = typeof emptyRefund;

/** Which parts the form can offer. */
export function kindsOf(left: Left): RefundValues['kind'][] {
  return left.amount > 0
    ? ['full', ...(left.lines.length > 0 ? ['lines' as const] : []), 'amount']
    : ['full'];
}

/** The form without what it no longer offers, since the order can change under it and a hidden field keeps its value. */
export function offered(values: RefundValues, left: Left): RefundValues {
  const withCombo = (comboId: string | null) =>
    comboId !== null && Number(values.quantities[comboId] ?? 0) > 0;
  return {
    ...values,
    kind: kindsOf(left).includes(values.kind) ? values.kind : 'full',
    quantities: Object.fromEntries(
      left.lines.map(({ id, comboId, quantity }) => [
        id,
        withCombo(comboId) ? '0' : String(Math.min(Number(values.quantities[id] ?? 0), quantity)),
      ]),
    ),
    tip: left.tip > 0 ? values.tip : '',
  };
}

/** Checks the form against what is left. */
export function refundSchema(left: Left) {
  return z
    .object({
      kind: z.enum(['full', 'lines', 'amount']),
      quantities: z.record(z.string(), z.string()),
      amount: z.string().trim(),
      tip: z.string().trim(),
      reason: z.string().min(1, 'Choose why.'),
      note: z.string().trim(),
      cancel: z.boolean(),
    })
    .superRefine((values, context) => {
      const refuse = (field: keyof RefundValues, message: string) =>
        context.addIssue({ code: 'custom', path: [field], message });
      if (values.kind === 'full') {
        return;
      }

      const tip = values.tip === '' ? 0 : parseMinorUnits(values.tip);
      if (tip === null || tip > left.tip) {
        refuse('tip', `Enter an amount up to ${majorUnits(left.tip)}.`);
      }

      if (values.kind === 'lines') {
        if (!tip && !Object.values(values.quantities).some((quantity) => Number(quantity) > 0)) {
          refuse(
            'kind',
            left.tip > 0
              ? 'Choose at least one item, or some of the tip.'
              : 'Choose at least one item.',
          );
        }

        return;
      }

      const amount = parseMinorUnits(values.amount);
      if (values.amount === '' ? !tip : !amount || amount > left.amount) {
        refuse('amount', `Enter an amount from 0.01 to ${majorUnits(left.amount)}.`);
      }
    });
}

/** The form as the API takes it. */
export function toRequest(values: RefundValues, currency: string): RefundRequest {
  const money = (text: string) => {
    const amount = parseMinorUnits(text);
    return amount ? { amount, currency } : null;
  };
  return {
    kind: values.kind,
    lines:
      values.kind === 'lines'
        ? Object.entries(values.quantities).flatMap(([lineId, quantity]) =>
            Number(quantity) > 0 ? [{ lineId, quantity: Number(quantity) }] : [],
          )
        : null,
    amount: values.kind === 'amount' ? money(values.amount) : null,
    tip: values.kind === 'full' ? null : money(values.tip),
    reason: values.reason as keyof typeof refundReasons,
    note: values.note || null,
    cancelOrder: values.kind === 'full' && values.cancel,
  };
}
