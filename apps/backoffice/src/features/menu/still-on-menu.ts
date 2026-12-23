import type { Menu } from './menu-query';

/** The chosen categories the menu still has: one archived meanwhile is no longer shown, so it can't be unticked. */
export function stillOnMenu(categoryIds: readonly string[], menu: Menu) {
  return categoryIds.filter((chosen) => menu.categories.some(({ id }) => id === chosen));
}
