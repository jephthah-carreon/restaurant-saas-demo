import { formatMoney } from '@demo/ui/money';
import type { MenuItem } from '../menu/menu-query';
import {
  askedOf,
  choicesOf,
  chosenIn,
  missingFrom,
  priceOf,
  selectionOf,
  startingSelection,
  type Choices,
} from './selection';

/** Where a meal has the item: the group it is chosen in, and its option there. */
function placeOf(meal: MenuItem, item: MenuItem) {
  for (const group of meal.modifierGroups) {
    const option = group.options.find(
      ({ part, isSoldOut }) => part?.menuItemId === item.id && !isSoldOut,
    );
    if (option) {
      return { group, option };
    }
  }

  return undefined;
}

/** The meal to offer with an item, while it can be had with it. */
export function mealOf(items: MenuItem[], item: MenuItem) {
  const meal = items.find(({ id }) => id === item.mealComboId);
  return meal && !meal.isSoldOut && placeOf(meal, item) ? meal : undefined;
}

/** The meal's defaults, with the item and its choices in place of one of them. */
export function mealChoices(meal: MenuItem, item: MenuItem, { optionIds }: Choices): Choices {
  const start = startingSelection(meal.modifierGroups);
  const place = placeOf(meal, item);
  if (!place) {
    return choicesOf(meal.modifierGroups, start);
  }

  const { group, option } = place;
  const others = chosenIn(group, start)
    .map(({ id }) => id)
    .filter((id) => id !== option.id);
  const chosen = [option.id, ...others].slice(0, Math.max(start[group.id]?.length ?? 0, 1));
  const { parts = [], ...choices } = choicesOf(meal.modifierGroups, {
    ...start,
    [group.id]: chosen,
  });
  const made = selectionOf(meal.modifierGroups, {
    ...choices,
    parts: [
      ...parts.filter(({ optionId }) => optionId !== option.id),
      { optionId: option.id, optionIds },
    ],
  });
  return choicesOf(meal.modifierGroups, made);
}

/** What the meal costs next to the item as it was chosen. The cart asks the server for the real price. */
export function mealPrice(meal: MenuItem, item: MenuItem, choices: Choices) {
  const selection = selectionOf(meal.modifierGroups, mealChoices(meal, item, choices));
  const price = priceOf(meal, selection);
  const extra = price.amount - priceOf(item, selectionOf(item.modifierGroups, choices)).amount;
  const isOpen = missingFrom(askedOf(meal.modifierGroups, selection), selection).length > 0;
  const text = formatMoney({ ...price, amount: Math.abs(extra) });
  if (extra > 0) {
    return `for ${isOpen ? 'at least ' : ''}${text} more`;
  }

  // A choice still to make can cost more, so there is no saving to promise.
  return isOpen ? '' : extra === 0 ? 'for the same price' : `for ${text} less`;
}
