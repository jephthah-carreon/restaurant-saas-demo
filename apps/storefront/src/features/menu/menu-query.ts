import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { queryOptions } from '@tanstack/react-query';
import { readOrNull, storefront } from '../../shared/api';
import type { Table } from '../table/table-store';

export type StorefrontStore = StorefrontSchemas['StorefrontStoreResponse'];
type SentMenu = StorefrontSchemas['StorefrontMenuResponse'];
type SentGroup = StorefrontSchemas['StorefrontModifierGroupResponse'];
type Grouped<T> = Omit<T, 'modifierGroups'> & { modifierGroups: ModifierGroup[] };
type Part = Grouped<StorefrontSchemas['StorefrontPartResponse']>;
type Option = Omit<SentGroup['options'][number], 'partId'> & {
  /** The dish it stands for in a combo, with choices of its own. */
  part: Part | null;
};
export type ModifierGroup = Omit<SentGroup, 'options'> & { options: Option[] };
export type MenuItem = Grouped<StorefrontSchemas['StorefrontItemResponse']>;
export type StorefrontMenu = Omit<SentMenu, 'items' | 'parts'> & { items: MenuItem[] };

/** Puts each part at the options that stand for it: the menu has it once, however many combos it is in. */
function withParts(sent: SentMenu | null): StorefrontMenu | null {
  if (!sent) {
    return null;
  }

  const { items, parts, ...menu } = sent;
  const partsById = new Map<string, Part>();
  const grouped = <T extends { modifierGroups: SentGroup[] }>(dish: T) => ({
    ...dish,
    modifierGroups: dish.modifierGroups.map((group) => ({
      ...group,
      options: group.options.map(({ partId, ...option }) => ({
        ...option,
        part: (partId && partsById.get(partId)) || null,
      })),
    })),
  });
  // No option of a part stands for another, so their order doesn't matter.
  for (const part of parts) {
    partsById.set(part.menuItemId, grouped(part));
  }

  return { ...menu, items: items.map(grouped) };
}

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
    // Not in the query itself, so an unchanged menu is compared as it was sent, with each part once.
    select: withParts,
    refetchInterval,
  });
}

/** The orders a customer can place from here: at a table, only one for that table, which starts from its own code. */
export const typesOffered = ({ orderTypes }: StorefrontMenu, table: Table | null) =>
  orderTypes.filter((type) => (type === 'dineIn') === (table !== null));

/** What to start with. A store that takes none is still asked for its prices. */
export function firstType(menu: StorefrontMenu, table: Table | null) {
  const types = typesOffered(menu, table);
  const usual = table ? 'dineIn' : 'pickup';
  return types.includes(usual) ? usual : (types[0] ?? usual);
}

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
