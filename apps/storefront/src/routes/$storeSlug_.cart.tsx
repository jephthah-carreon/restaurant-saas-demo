import { createFileRoute } from '@tanstack/react-router';
import { CartPage } from '../features/cart/cart-page';
import { menuQuery } from '../features/menu/menu-query';

export const Route = createFileRoute('/$storeSlug_/cart')({
  loader: ({ context, params }) =>
    void context.queryClient.prefetchQuery(menuQuery(params.storeSlug)),
  component: CartRoute,
});

function CartRoute() {
  const { storeSlug } = Route.useParams();
  return <CartPage key={storeSlug} storeSlug={storeSlug} />;
}
