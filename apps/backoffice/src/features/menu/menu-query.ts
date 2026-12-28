import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type Menu = BackofficeSchemas['MenuResponse'];
export type MenuCategory = BackofficeSchemas['CategoryResponse'];
export type MenuItem = BackofficeSchemas['MenuItemResponse'];
export type MenuItemKind = BackofficeSchemas['MenuItemKind'];
export type ModifierGroup = BackofficeSchemas['ModifierGroupResponse'];
export type DietaryTag = BackofficeSchemas['DietaryTag'];

/** Whether an option of the group stands for a menu item, so that only a combo can offer it. */
export const isMadeOfItems = ({ options }: ModifierGroup) =>
  options.some(({ linkedMenuItemId }) => linkedMenuItemId !== null);

/** Whether a group offers the item as one of its options, which is what combos are made of. */
export const isPart = ({ id }: MenuItem, { modifierGroups }: Menu) =>
  modifierGroups.some(({ options }) =>
    options.some(({ linkedMenuItemId }) => linkedMenuItemId === id),
  );

/** The combos that have the item as one of their options, so it can be offered as one of them. */
export const mealsWith = ({ id }: MenuItem, { items, modifierGroups }: Menu) => {
  const groups = new Set(
    modifierGroups
      .filter(({ options }) => options.some(({ linkedMenuItemId }) => linkedMenuItemId === id))
      .map((group) => group.id),
  );
  return items.filter(
    (item) =>
      item.kind === 'combo' &&
      item.modifierGroups.some(({ modifierGroupId }) => groups.has(modifierGroupId)),
  );
};

export function menuQuery() {
  return queryOptions({
    queryKey: ['menu'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/menu')),
  });
}

/** Under the menu's key, so refreshing the menu also refreshes which dishes are on it. */
export function presetDishesQuery() {
  return queryOptions({
    queryKey: [...menuQuery().queryKey, 'preset-dishes'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/menu/preset-dishes')),
  });
}

export const tagNames: Record<DietaryTag, string> = {
  vegetarian: 'Vegetarian',
  vegan: 'Vegan',
  glutenFree: 'Gluten free',
  containsNuts: 'Contains nuts',
  spicy: 'Spicy',
};
