import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import {
  CheckoutSection,
  OrderSteps,
  ReceiptDetails,
  StorefrontMessage,
  StorefrontPage,
  StorefrontTitle,
} from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { clock, longDay } from '../../shared/clock';
import { LoadProblem, Loading } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { isFinished, orderQuery, type OrderStatus, type TrackedOrder } from './order-query';
import { OrderSummary } from './order-summary';
import { useLiveOrder } from './use-live-order';

/** Where an order is, for whoever has its private link. */
export function OrderPage({ token }: { token: string }) {
  const { data, errorUpdateCount, isFetching, isRefetchError, refetch } = useQuery(
    orderQuery(token),
  );
  useLiveOrder(token, Boolean(data && !isFinished(data)));
  if (data === null) {
    return <NoOrder />;
  }

  if (data === undefined) {
    return errorUpdateCount > 0 ? (
      <LoadProblem retrying={isFetching} onRetry={() => void refetch()} />
    ) : (
      <Loading />
    );
  }

  return <OrderDetails order={data} isStale={isRefetchError} />;
}

export function NoOrder() {
  return (
    <StorefrontMessage title="There’s no order at this link" titleRef={focusAfterMove}>
      <title>Not found</title>
      <p>Open the link from your confirmation email again, all of it.</p>
      <Link to="/">Go to the menu</Link>
    </StorefrontMessage>
  );
}

function OrderDetails({ order, isStale }: { order: TrackedOrder; isStale: boolean }) {
  const { restaurantName, store, status, type, receipt } = order;
  const { title, text } = about(order);
  return (
    <StorefrontPage
      restaurant={restaurantName}
      aside={
        store.slug === null ? null : (
          <Link to="/$storeSlug" params={{ storeSlug: store.slug }}>
            Back to the menu
          </Link>
        )
      }
    >
      <title>{`${title} · ${store.name}`}</title>
      <StorefrontTitle title={title} titleRef={focusAfterMove}>
        <p>{store.name}</p>
      </StorefrontTitle>
      {isStale ? (
        <Banner.Warning>
          This may be out of date. Check your connection; the page keeps trying.
        </Banner.Warning>
      ) : null}
      <div className="print:hidden">
        {/* The title says it too, but only a status is read out when it changes. */}
        <p role="status">
          <span className="sr-only">{`${title}. `}</span>
          {text}
        </p>
        {type === 'pickup' && typeof order.pickupAt === 'string' && !isFinished(order) ? (
          <p>{`Pickup at ${clock(order.pickupAt, store.timeZone)}`}</p>
        ) : null}
      </div>
      <OrderSteps
        steps={order.steps.map((step) => ({
          name: stepNames[step.status],
          time: clock(String(step.at), store.timeZone),
        }))}
      />
      <CheckoutSection title={receipt?.title ?? 'Your order'}>
        {receipt ? (
          <ReceiptDetails
            rows={[
              { label: 'Order', value: String(order.number) },
              ...(order.tableNumber === null ? [] : [{ label: 'Table', value: order.tableNumber }]),
              ...order.steps
                .slice(0, 1)
                .map(({ at }) => ({ label: 'Date', value: longDay(String(at), store.timeZone) })),
              ...(receipt.taxIdLabel !== null && receipt.taxId !== null
                ? [{ label: receipt.taxIdLabel, value: receipt.taxId }]
                : []),
            ]}
          />
        ) : null}
        <OrderSummary
          order={order}
          note={
            status === 'expired'
              ? 'Not paid.'
              : order.refunded.amount > 0
                ? `${formatMoney(order.refunded)} goes back to you. Banks can take 5 to 10 days to show it.`
                : ''
          }
        />
        {receipt ? (
          <div className="print:hidden">
            <Button variant="secondary" onClick={() => window.print()}>
              Print
            </Button>
          </div>
        ) : null}
      </CheckoutSection>
    </StorefrontPage>
  );
}

const stepNames: Record<OrderStatus, string> = {
  awaitingPayment: 'Ordered',
  paid: 'Paid',
  preparing: 'Being prepared',
  ready: 'Ready',
  outForDelivery: 'On its way',
  completed: 'Complete',
  delivered: 'Delivered',
  cancelled: 'Cancelled',
  expired: 'Time to pay ran out',
};

/** Where the order is, as its title, and what that means for the customer. */
function about({ number, status, type, refunded }: TrackedOrder): { title: string; text: string } {
  const order = `Order ${number}`;
  switch (status) {
    case 'awaitingPayment':
      return {
        title: `${order} is waiting for your payment to arrive`,
        text: 'This can take a moment. The store starts when it arrives. You don’t need to pay again.',
      };
    case 'paid':
      return { title: `${order} is placed`, text: 'The store has it and starts soon.' };
    case 'preparing':
      return { title: `${order} is being prepared`, text: 'The store is making it now.' };
    case 'ready':
      return {
        title: `${order} is ready`,
        text:
          type === 'pickup'
            ? 'Come and pick it up. Give your order number.'
            : type === 'delivery'
              ? 'It leaves the store soon.'
              : 'It comes to your table.',
      };
    case 'outForDelivery':
      return { title: `${order} is on its way`, text: 'It has left the store.' };
    case 'completed':
      return { title: `${order} is complete`, text: 'Enjoy your meal.' };
    case 'delivered':
      return { title: `${order} is delivered`, text: 'Enjoy your meal.' };
    case 'cancelled':
      return {
        title: `${order} is cancelled`,
        text:
          refunded.amount > 0
            ? 'The store won’t make it, and your money goes back to you.'
            : 'The store won’t make it. Ask them if you have a question.',
      };
    case 'expired':
      return {
        title: `${order} has expired`,
        text: 'The time to pay ran out, so the store won’t make it.',
      };
  }
}
