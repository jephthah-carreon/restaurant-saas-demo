import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { backoffice } from '../../shared/api';
import { shortTime } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { useChanges } from '../../shared/use-changes';
import { chime } from './chime';
import { OrderCard } from './order-card';
import { OrderDetails } from './order-details';
import { statusNames } from './order-names';
import {
  kitchenQuery,
  ordersKey,
  unpaidQuery,
  type Kitchen,
  type KitchenOrder,
  type OrderStatus,
} from './orders-query';
import { useLiveOrders } from './use-live-orders';
import { UnpaidOrders } from './unpaid-orders';
import { useNow } from './use-now';

const columns = [
  { status: 'paid', name: 'New' },
  { status: 'preparing', name: 'Preparing' },
  { status: 'ready', name: 'Ready' },
  { status: 'outForDelivery', name: 'Out for delivery' },
] as const satisfies readonly { status: OrderStatus; name: string }[];

/** What a store has work on, a column for each status, kept up to date by itself (D11.1 (6)). */
export function LiveBoard({ kitchen }: { kitchen: Kitchen }) {
  const { storeId, orders } = kitchen;
  const live = useLiveOrders(storeId);
  const now = useNow() - kitchen.clockAhead;
  const { me } = useSession();
  const { isRefetchError, dataUpdatedAt } = useQuery(kitchenQuery(storeId));
  const { data: unpaid } = useQuery(unpaidQuery(storeId));
  const changes = useChanges<Pick<KitchenOrder, 'id' | 'number'>>(ordersKey(storeId));
  const [firstSeen] = useState(() => new Set(orders.map(({ id }) => id)));
  const [sound, setSound] = useState(false);
  const arrivals = useArrivals(orders, sound);
  const focused = useRef<Pick<KitchenOrder, 'id' | 'status'>>(undefined);
  const board = useRef<HTMLDivElement>(null);

  // A card that moves takes its button along, so the focus that was on it goes to the card, or to where it was.
  useEffect(() => {
    const from = focused.current;
    if (from && document.activeElement === document.body) {
      const card = board.current?.querySelector<HTMLElement>(`[data-order="${from.id}"]`);
      const column = board.current?.querySelector<HTMLElement>(`[data-column="${from.status}"]`);
      (card ?? column)?.focus();
    }
  }, [orders]);

  async function move(order: KitchenOrder, status: OrderStatus) {
    const result = await changes.change(
      () =>
        backoffice.POST('/api/backoffice/stores/{storeId}/orders/{orderId}/status', {
          params: { path: { storeId, orderId: order.id } },
          body: { status, expectedStatus: order.status },
        }),
      `Order ${order.number} couldn't be moved. Try again.`,
      (body) => movedMeanwhile(order.number, body),
    );
    if (!result?.data) {
      return;
    }

    // The same move by someone else a moment earlier is accepted too, and then the order is theirs to make.
    const mover = result.data.history.findLast(({ to }) => to === status)?.actorName;
    if (mover && mover !== (me.support ? 'Platform Support' : me.displayName)) {
      changes.warn(alreadyMoved(order.number, status, mover));
    } else {
      changes.say(`Order ${order.number} is ${statusNames[status]}.`);
    }
  }

  return (
    <>
      <div className="flex flex-wrap items-center gap-x-6 gap-y-2">
        <p role="status" className="text-sm">
          {live === null
            ? 'Connecting… Until then the orders are read again every 30 seconds.'
            : live
              ? 'Live'
              : 'Not live. The orders are read again every 30 seconds.'}
        </p>
        <Button
          variant="secondary"
          aria-pressed={sound}
          onClick={() => {
            setSound(!sound);
            if (!sound) {
              chime();
            }
          }}
        >
          Sound for new orders <span aria-hidden="true">{sound ? 'on' : 'off'}</span>
        </Button>
      </div>
      {kitchen.readOnlyReason ? <Banner.Warning>{kitchen.readOnlyReason}</Banner.Warning> : null}
      {isRefetchError ? (
        <Banner.Warning>
          Couldn&rsquo;t reach the server. These orders are from {shortTime(dataUpdatedAt)}.
        </Banner.Warning>
      ) : null}
      {kitchen.hasMore ? (
        <Banner.Warning>
          There are more orders than fit here. The ones that wait longest and the newest are shown.
          Finish or refund old ones to see the rest.
        </Banner.Warning>
      ) : null}
      {kitchen.failedRefunds > 0 ? (
        <Banner.Warning>
          {kitchen.failedRefunds === 1
            ? 'A refund failed, so its customer still has to get the money. '
            : `Refunds of ${kitchen.failedRefunds} orders failed, so their customers still have to get the money. `}
          Search for failed refunds in{' '}
          <Link to="/orders/all" className="underline">
            All orders
          </Link>
          .
        </Banner.Warning>
      ) : null}
      {changes.feedback}
      <p role="status" className="sr-only">
        {arrivals}
      </p>
      <div
        ref={board}
        onFocus={({ target }) => {
          const id = target.closest<HTMLElement>('[data-order]')?.dataset.order;
          focused.current = orders.find((order) => order.id === id);
        }}
        onBlur={() => (focused.current = undefined)}
        className="grid items-start gap-4 lg:grid-cols-2 2xl:grid-cols-4"
      >
        {columns.map(({ status, name }) => {
          const inColumn = orders.filter((order) => order.status === status);
          return (
            <section
              key={status}
              aria-label={name}
              data-column={status}
              tabIndex={-1}
              className="bg-muted flex min-w-0 flex-col gap-3 rounded-xl p-3 outline-none"
            >
              <h2 className="flex justify-between px-1 font-semibold">
                {name} <span>{inColumn.length}</span>
              </h2>
              {inColumn.map((order) => (
                <OrderCard
                  key={order.id}
                  order={order}
                  now={now}
                  isNew={status === 'paid' && !firstSeen.has(order.id)}
                  busy={changes.busy}
                  onMove={kitchen.canChange ? (next) => void move(order, next) : undefined}
                  onDetails={() => changes.open(order)}
                />
              ))}
              {inColumn.length === 0 ? (
                <p className="text-muted-foreground px-1 text-sm">No orders</p>
              ) : null}
            </section>
          );
        })}
      </div>
      {unpaid && unpaid.orders.length > 0 ? (
        <UnpaidOrders
          orders={unpaid.orders}
          hasMore={unpaid.nextCursor !== null}
          onDetails={changes.open}
        />
      ) : null}
      {changes.dialog(
        changes.opened ? (
          <OrderDetails
            storeId={storeId}
            orderId={changes.opened.id}
            number={changes.opened.number}
            version={
              [...orders, ...(unpaid?.orders ?? [])].find(({ id }) => id === changes.opened?.id)
                ?.etag
            }
          />
        ) : null,
      )}
    </>
  );
}

/** Sounds for orders that came in since the last look, if asked to, and says which. */
function useArrivals(orders: KitchenOrder[], sound: boolean) {
  const [known, setKnown] = useState(() => new Set(orders.map(({ id }) => id)));
  const [said, setSaid] = useState('');
  const arrived = orders.filter(({ id }) => !known.has(id));
  if (arrived.length > 0) {
    setKnown(new Set([...known, ...arrived.map(({ id }) => id)]));
    const numbers = arrived.map(({ number }) => number).join(', ');
    setSaid(arrived.length === 1 ? `Order ${numbers} came in.` : `Orders ${numbers} came in.`);
  }

  const count = known.size;
  const sounded = useRef(count);
  useEffect(() => {
    if (count > sounded.current && sound) {
      chime();
    }

    sounded.current = count;
  }, [count, sound]);

  return said;
}

/** For an order someone else moved first: who, and where it is now. */
function movedMeanwhile(number: number, body: unknown) {
  if (
    typeof body !== 'object' ||
    body === null ||
    !('code' in body) ||
    body.code !== 'order.moved' ||
    !('order' in body)
  ) {
    return undefined;
  }

  const { status, actorName } = body.order as { status: OrderStatus; actorName: string | null };
  return alreadyMoved(number, status, actorName);
}

function alreadyMoved(number: number, status: OrderStatus, actorName: string | null) {
  const by = actorName ? ` by ${actorName}` : '';
  return `Order ${number} was already moved${by}. It is now ${statusNames[status]}.`;
}
