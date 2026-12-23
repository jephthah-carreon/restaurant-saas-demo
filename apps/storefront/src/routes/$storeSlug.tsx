import { createFileRoute } from '@tanstack/react-router';
import { MenuPage } from '../features/menu/menu-page';
import { menuQuery } from '../features/menu/menu-query';

export const Route = createFileRoute('/$storeSlug')({
  validateSearch: (search: Record<string, unknown>): { item?: string } =>
    typeof search.item === 'string' ? { item: search.item } : {},
  loader: ({ context, params }) =>
    void context.queryClient.prefetchQuery(menuQuery(params.storeSlug)),
  component: StoreRoute,
});

function StoreRoute() {
  const { storeSlug } = Route.useParams();
  const { item } = Route.useSearch();
  return <MenuPage key={storeSlug} storeSlug={storeSlug} itemId={item} />;
}
