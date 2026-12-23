import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { queryOptions } from '@tanstack/react-query';
import { read, storefront } from '../../shared/api';

export type StorefrontStore = StorefrontSchemas['StorefrontStoreResponse'];
export type StorefrontMenu = StorefrontSchemas['StorefrontMenuResponse'];
export type MenuItem = StorefrontSchemas['StorefrontItemResponse'];

// Stores open and close, and dishes sell out, while a page is open.
const refetchInterval = 60_000;

export const storesQuery = queryOptions({
  queryKey: ['stores'],
  queryFn: async () => read(await storefront.GET('/api/storefront/stores')),
  refetchInterval,
});

export function menuQuery(storeSlug: string) {
  return queryOptions({
    queryKey: ['menu', storeSlug],
    queryFn: async () =>
      read(
        await storefront.GET('/api/storefront/{storeSlug}/menu', {
          params: { path: { storeSlug } },
        }),
      ),
    refetchInterval,
  });
}

export const tagNames: Record<StorefrontSchemas['DietaryTag'], string> = {
  vegetarian: 'Vegetarian',
  vegan: 'Vegan',
  glutenFree: 'Gluten free',
  containsNuts: 'Contains nuts',
  spicy: 'Spicy',
};
