import { createFileRoute, useLocation } from '@tanstack/react-router';
import { NoOrder, OrderPage } from '../features/order/order-page';

/** The token stands after the #, so the browser never sends it with an address. */
export const Route = createFileRoute('/orders')({ component: OrdersRoute });

function OrdersRoute() {
  const token = useLocation({ select: ({ hash }) => new URLSearchParams(hash).get('token') });
  return token ? <OrderPage key={token} token={token} /> : <NoOrder />;
}
