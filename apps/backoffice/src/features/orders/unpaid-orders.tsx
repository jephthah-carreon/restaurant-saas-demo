import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { zonedTime } from '../../shared/dates';
import { typeNames } from './order-names';

type UnpaidOrder = BackofficeSchemas['OrderSummaryResponse'];

/** Orders the kitchen doesn't make yet, for staff who help a customer pay or take something off. */
export function UnpaidOrders({
  orders,
  hasMore,
  onDetails,
}: {
  orders: UnpaidOrder[];
  hasMore: boolean;
  onDetails: (order: UnpaidOrder) => void;
}) {
  return (
    <section aria-labelledby="unpaid-orders" className="flex flex-col gap-2">
      <h2 id="unpaid-orders" className="font-semibold">
        Waiting for payment
      </h2>
      <ul className="divide-border border-border divide-y rounded-xl border">
        {orders.map((order) => (
          <li
            key={order.id}
            className="flex flex-wrap items-center gap-x-4 gap-y-1 px-3 py-2 text-sm"
          >
            <span className="font-semibold">#{order.number}</span>
            <span>{typeNames[order.type]}</span>
            {order.customerName ? (
              <span className="min-w-0 break-words">{order.customerName}</span>
            ) : null}
            <span>Placed {zonedTime(order.placedAt)}</span>
            <span className="ml-auto font-medium">{formatMoney(order.total)}</span>
            <Button
              variant="secondary"
              aria-label={`Details of order ${order.number}`}
              onClick={() => onDetails(order)}
            >
              Details
            </Button>
          </li>
        ))}
      </ul>
      {hasMore ? (
        <p className="text-sm">There are more than fit here. The newest are shown.</p>
      ) : null}
    </section>
  );
}
