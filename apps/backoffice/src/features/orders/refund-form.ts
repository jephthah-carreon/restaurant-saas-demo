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
  lines: { id: string; name: string; quantity: number }[];
}

/** What can still go back of an order. The server has the last word; this is what the form offers. */
export function leftOf(order: Order): Left {
  const given = order.refunds.filter(
    ({ status, reason }) => status !== 'failed' && reason !== 'unusedPayment',
  );
  const tip = given.reduce((left, refund) => left - refund.tip.amount, order.tip.amount);
  const back = new Map<string, number>();
  for (const { lineId, quantity } of given.flatMap(({ lines }) => lines)) {
    back.set(lineId, (back.get(lineId) ?? 0) + quantity);
  }

  return {
    amount: order.total.amount - order.refunded.amount - tip,
    tip,
    // A line that cost nothing, such as a part of a combo, has nothing to give back.
    lines: order.lines.flatMap(({ id, name, quantity, total, discount }) => {
      const left = quantity - (back.get(id) ?? 0);
      return total.amount > discount.amount && left > 0 ? [{ id, name, quantity: left }] : [];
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
  return {
    ...values,
    kind: kindsOf(left).includes(values.kind) ? values.kind : 'full',
    quantities: Object.fromEntries(
      left.lines.map(({ id, quantity }) => [
        id,
        String(Math.min(Number(values.quantities[id] ?? 0), quantity)),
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
