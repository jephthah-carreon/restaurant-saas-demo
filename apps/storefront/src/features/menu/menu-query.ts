import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { queryOptions } from '@tanstack/react-query';
import { readOrNull, storefront } from '../../shared/api';

export type StorefrontStore = StorefrontSchemas['StorefrontStoreResponse'];
export type StorefrontMenu = StorefrontSchemas['StorefrontMenuResponse'];
export type MenuItem = StorefrontSchemas['StorefrontItemResponse'];
export type ModifierGroup = StorefrontSchemas['StorefrontModifierGroupResponse'];

// Stores open and close, and dishes sell out, while a page is open. A page that didn't load waits for its button.
const refetchInterval = ({ state }: { state: { data: unknown } }) => (state.data ? 60_000 : false);

export const storesQuery = queryOptions({
  queryKey: ['stores'],
  queryFn: async () => readOrNull(await storefront.GET('/api/storefront/stores')),
  refetchInterval,
});

export function menuQuery(storeSlug: string) {
  return queryOptions({
    queryKey: ['menu', storeSlug],
    queryFn: async () =>
      readOrNull(
        await storefront.GET('/api/storefront/{storeSlug}/menu', {
          params: { path: { storeSlug } },
        }),
      ),
    refetchInterval,
  });
}

/** The orders a customer can place from here. One at a table starts from the table's own code. */
export const typesOffered = ({ orderTypes }: StorefrontMenu) =>
  orderTypes.filter((type) => type !== 'dineIn');

/** How a price relates to tax. The market with tax inside its prices is Australia and New Zealand, where it is GST. */
export const taxNote = (pricesIncludeTax: boolean) =>
  pricesIncludeTax ? 'including GST' : 'before tax';

export const tagNames: Record<StorefrontSchemas['DietaryTag'], string> = {
  vegetarian: 'Vegetarian',
  vegan: 'Vegan',
  glutenFree: 'Gluten free',
  containsNuts: 'Contains nuts',
  spicy: 'Spicy',
};
