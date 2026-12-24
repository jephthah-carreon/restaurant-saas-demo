import { createFileRoute } from '@tanstack/react-router';
import { NoOrder, OrderPage } from '../features/order/order-page';
import { useHashToken } from '../shared/use-hash-token';

/** The token stands after the #, so the browser never sends it with an address. */
export const Route = createFileRoute('/orders')({ component: OrdersRoute });

function OrdersRoute() {
  const token = useHashToken('/orders', 'token');
  return token ? <OrderPage key={token} token={token} /> : <NoOrder />;
}
