import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type Menu = BackofficeSchemas['MenuResponse'];
export type MenuCategory = BackofficeSchemas['CategoryResponse'];
export type MenuItem = BackofficeSchemas['MenuItemResponse'];
export type ModifierGroup = BackofficeSchemas['ModifierGroupResponse'];
export type DietaryTag = BackofficeSchemas['DietaryTag'];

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
