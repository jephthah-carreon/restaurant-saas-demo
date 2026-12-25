import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import type { Money } from '@demo/ui/money';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';
import { instant } from '../../shared/dates';
import { menuQuery } from './menu-query';

export type StoreMenu = BackofficeSchemas['StoreMenuResponse'];
type StoreItem = BackofficeSchemas['StoreMenuItemResponse'];
type StoreOption = BackofficeSchemas['StoreModifierOptionResponse'];

const dayMs = 86_400_000;

/** How long until something here is back in stock by itself, up to a day; `false` when nothing is. */
function nextBackInStock(menu: StoreMenu | undefined) {
  const waits = [...(menu?.items ?? []), ...(menu?.options ?? [])].flatMap(({ soldOut }) => {
    const wait = soldOut?.until ? instant(soldOut.until).getTime() - Date.now() : 0;
    return wait > 0 ? [wait] : [];
  });
  return waits.length > 0 && Math.min(...waits, dayMs) + 1_000;
}

/** Under the menu's key, so refreshing the menu also refreshes what stores change about it. */
export function storeMenuQuery(storeId: string) {
  return queryOptions({
    queryKey: [...menuQuery().queryKey, 'store', storeId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/menu', {
          params: { path: { storeId } },
        }),
      ),
    refetchInterval: ({ state }) => nextBackInStock(state.data),
  });
}

/** An item or a modifier option at a store. The page treats them alike. */
export interface StoreMenuEntry {
  kind: 'item' | 'option';
  id: string;
  name: string;
  base: Money;
  own: Money | null;
  isHidden: boolean;
  sortOrder: number | null;
  soldOut: StoreItem['soldOut'];
  /** What an option of a combo stands for, and why the store has none of it. */
  standsFor: string | null;
  /** The groups of an item with too little left to choose from, so nobody can order it. */
  lacking: string[];
  etag: string;
}

export const itemEntry = (item: StoreItem, { lacking }: StoreMenu): StoreMenuEntry => ({
  kind: 'item',
  id: item.menuItemId,
  name: item.name,
  base: item.basePrice,
  own: item.price,
  isHidden: item.isHidden,
  sortOrder: item.sortOrder,
  soldOut: item.soldOut,
  standsFor: null,
  lacking:
    lacking.find(({ menuItemId }) => menuItemId === item.menuItemId)?.modifierGroupNames ?? [],
  etag: item.etag,
});

export const optionEntry = (option: StoreOption, menu: StoreMenu): StoreMenuEntry => ({
  kind: 'option',
  id: option.modifierOptionId,
  name: option.name,
  base: option.basePriceDelta,
  own: option.priceDelta,
  isHidden: option.isHidden,
  sortOrder: null,
  soldOut: option.soldOut,
  standsFor: standsFor(option, menu),
  lacking: [],
  etag: option.etag,
});

function standsFor({ linkedMenuItemId }: StoreOption, { items, lacking }: StoreMenu) {
  if (linkedMenuItemId === null) {
    return null;
  }

  const item = items.find(({ menuItemId }) => menuItemId === linkedMenuItemId);
  return !item
    ? 'an item that was archived, so it can’t be ordered'
    : item.isHidden
      ? `${item.name}, which is hidden here`
      : item.soldOut
        ? `${item.name}, which is sold out`
        : lacking.some(({ menuItemId }) => menuItemId === linkedMenuItemId)
          ? `${item.name}, which has too little left to choose from`
          : item.name;
}

/** The entry as the menu has it now, if it is still there. */
export function findEntry(menu: StoreMenu, { kind, id }: StoreMenuEntry) {
  const entries =
    kind === 'item'
      ? menu.items.map((item) => itemEntry(item, menu))
      : menu.options.map((option) => optionEntry(option, menu));
  return entries.find((entry) => entry.id === id);
}

/** The options by the group they are in; they arrive sorted that way. */
export function groupsOf(options: StoreOption[]) {
  const groups = new Map<string, { id: string; name: string; options: StoreOption[] }>();
  for (const option of options) {
    const { modifierGroupId: id, modifierGroupName: name } = option;
    const group = groups.get(id) ?? { id, name, options: [] };
    group.options.push(option);
    groups.set(id, group);
  }

  return [...groups.values()];
}
