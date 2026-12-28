import { Button } from '@demo/ui/button';
import { instant, zonedDateTime, zonedTime } from '../../shared/dates';
import { typeNames } from './order-names';
import type { KitchenOrder, OrderStatus } from './orders-query';
import { PartOf } from './part-of';

const actions: Partial<Record<OrderStatus, { text: string; name: (number: number) => string }>> = {
  preparing: { text: 'Start', name: (number) => `Start order ${number}` },
  ready: { text: 'Mark ready', name: (number) => `Mark order ${number} ready` },
  completed: { text: 'Hand over', name: (number) => `Hand over order ${number}` },
  outForDelivery: { text: 'Send out', name: (number) => `Send out order ${number}` },
  delivered: { text: 'Mark delivered', name: (number) => `Mark order ${number} delivered` },
};

/** An order to make or hand over. Without `onMove` it can only be looked at. */
export function OrderCard({
  order,
  now,
  isNew,
  busy,
  onMove,
  onDetails,
}: {
  order: KitchenOrder;
  now: number;
  isNew: boolean;
  busy: boolean;
  onMove: ((status: OrderStatus) => void) | undefined;
  onDetails: () => void;
}) {
  const { number } = order;
  const waited = Math.max(0, Math.floor((now - instant(order.paidAt).getTime()) / 60_000));

  return (
    <article
      aria-label={`Order ${number}`}
      data-order={order.id}
      tabIndex={-1}
      className={`bg-background focus:outline-ring flex flex-col gap-2 rounded-lg border p-3 focus:outline-2 ${
        isNew ? 'border-amber-500 ring-2 ring-amber-300' : 'border-border'
      }`}
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-lg font-semibold">#{number}</h3>
        {isNew ? (
          <span className="rounded bg-amber-300 px-2 py-0.5 text-sm font-medium text-amber-950">
            New
          </span>
        ) : null}
        <span className="text-sm">Waiting {waited} min</span>
      </div>
      <p className="flex flex-wrap gap-x-3 text-sm">
        <span>{typeNames[order.type]}</span>
        {order.tableNumber ? <span>Table {order.tableNumber}</span> : null}
        {order.customerName ? <span className="break-words">{order.customerName}</span> : null}
      </p>
      {paidLate(order) ? (
        <p className="rounded bg-amber-100 p-2 text-sm font-medium text-amber-950">
          Paid late: placed at {zonedTime(order.placedAt)}, paid at {zonedTime(order.paidAt)}. Check
          that it is still wanted.
        </p>
      ) : null}
      {order.pickupAt ? (
        <p className="text-sm font-medium">For {pickupTime(order.pickupAt, now)}</p>
      ) : null}
      <ul className="flex flex-col gap-1">
        {order.lines.map((line) => (
          <li key={line.id} className={line.parentLineId ? 'pl-4 text-sm' : ''}>
            <span className="font-medium">
              {line.quantity} × {line.name}
              <PartOf line={line} lines={order.lines} />
            </span>
            {line.givenBack > 0 ? (
              <strong className="ml-2 text-sm text-red-700">{line.givenBack} refunded</strong>
            ) : null}
            {line.options.length > 0 ? (
              <span className="text-muted-foreground block pl-4 text-sm">
                {line.options.join(', ')}
              </span>
            ) : null}
          </li>
        ))}
      </ul>
      {order.instructions ? (
        <p className="bg-muted rounded p-2 text-sm break-words">{order.instructions}</p>
      ) : null}
      <div className="flex flex-wrap gap-2">
        {onMove
          ? order.nextStatuses.map((status) => {
              const action = actions[status];
              return action ? (
                <Button
                  key={status}
                  aria-label={action.name(number)}
                  disabled={busy}
                  focusableWhenDisabled
                  onClick={() => onMove(status)}
                >
                  {action.text}
                </Button>
              ) : null;
            })
          : null}
        <Button variant="secondary" aria-label={`Details of order ${number}`} onClick={onDetails}>
          Details
        </Button>
      </div>
    </article>
  );
}

/** Paid after the half hour an unpaid order has, or after its own pickup time: the customer may not wait for it any more. */
function paidLate({ placedAt, paidAt, pickupAt }: KitchenOrder) {
  const paid = instant(paidAt).getTime();
  return (
    paid - instant(placedAt).getTime() >= 30 * 60_000 ||
    (pickupAt != null && paid > instant(pickupAt).getTime())
  );
}

function pickupTime(value: unknown, now: number) {
  return instant(value).toDateString() === new Date(now).toDateString()
    ? zonedTime(value)
    : zonedDateTime(value);
}
