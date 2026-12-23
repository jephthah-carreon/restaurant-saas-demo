import { createFileRoute } from '@tanstack/react-router';
import { CheckoutPage } from '../features/checkout/checkout-page';
import { checkoutQuery } from '../features/checkout/checkout-query';
import { menuQuery } from '../features/menu/menu-query';

export const Route = createFileRoute('/$storeSlug_/checkout')({
  loader: ({ context, params }) => {
    void context.queryClient.prefetchQuery(menuQuery(params.storeSlug));
    void context.queryClient.prefetchQuery(checkoutQuery(params.storeSlug));
  },
  component: CheckoutRoute,
});

function CheckoutRoute() {
  const { storeSlug } = Route.useParams();
  return <CheckoutPage key={storeSlug} storeSlug={storeSlug} />;
}
