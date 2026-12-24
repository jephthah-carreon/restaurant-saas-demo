import { formatMoney } from '@demo/ui/money';
import { CartTotals, OrderLines } from '@demo/ui/storefront';
import type { TrackedOrder } from './order-query';

/** What an order has in it and what it comes to. */
export function OrderSummary({ order, note }: { order: TrackedOrder; note: string }) {
  const { discount, staffDiscount } = order;
  const fees = order.lines.filter(({ kind }) => kind === 'deliveryFee' || kind === 'surcharge');
  const items = order.lines.filter(({ kind }) => kind === 'item' || kind === 'combo');
  const discounts = [
    { label: 'Discount', amount: discount.amount - staffDiscount.amount },
    { label: 'Discount from the store', amount: staffDiscount.amount },
  ].filter(({ amount }) => amount > 0);
  return (
    <>
      <OrderLines
        lines={items.map(({ id, name, quantity, options, total }) => ({
          id,
          name: `${quantity} × ${name}`,
          details: [
            ...(options.length > 0 ? [options.join(', ')] : []),
            ...order.lines
              .filter(({ parentLineId }) => parentLineId === id)
              .map((part) => [`${part.quantity} × ${part.name}`, ...part.options].join(', ')),
          ],
          total: formatMoney(total),
        }))}
      />
      <CartTotals
        isUpdating={false}
        rows={[
          { label: 'Items', amount: formatMoney(order.subtotal) },
          ...discounts.map(({ label, amount }) => ({
            label,
            amount: formatMoney({ ...discount, amount: -amount }),
          })),
          ...fees.map(({ name, total }) => ({ label: name, amount: formatMoney(total) })),
          ...order.taxes.map(({ name, amount }) => ({
            label: order.pricesIncludeTax ? `Includes ${name}` : name,
            amount: formatMoney(amount),
          })),
          ...(order.tip.amount > 0 ? [{ label: 'Tip', amount: formatMoney(order.tip) }] : []),
        ]}
        total={formatMoney(order.total)}
        note={note}
      />
    </>
  );
}
