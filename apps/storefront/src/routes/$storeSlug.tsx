import { createFileRoute } from '@tanstack/react-router';
import { MenuPage } from '../features/menu/menu-page';
import { menuQuery } from '../features/menu/menu-query';

export const Route = createFileRoute('/$storeSlug')({
  loader: ({ context, params }) =>
    void context.queryClient.prefetchQuery(menuQuery(params.storeSlug)),
  component: StoreRoute,
});

function StoreRoute() {
  const { storeSlug } = Route.useParams();
  return <MenuPage key={storeSlug} storeSlug={storeSlug} />;
}
