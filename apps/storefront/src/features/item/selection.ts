import type { MenuItem, ModifierGroup } from '../menu/menu-query';

/** The chosen option ids by modifier group id. */
export type Selection = Record<string, string[]>;

export function startingSelection(groups: ModifierGroup[]): Selection {
  return Object.fromEntries(
    groups.map(({ id, options }) => [
      id,
      options.filter(({ isDefault }) => isDefault).map((option) => option.id),
    ]),
  );
}

/** The choices a dish in the cart was given. */
export function selectionOf(groups: ModifierGroup[], optionIds: string[]): Selection {
  return Object.fromEntries(
    groups.map(({ id, options }) => [
      id,
      options.map((option) => option.id).filter((option) => optionIds.includes(option)),
    ]),
  );
}

/** The options chosen in a group that can still be had; none when they are more than a limit that was lowered since. */
export function chosenIn({ id, options, maxSelections }: ModifierGroup, selection: Selection) {
  const chosen = options.filter(
    (option) => !option.isSoldOut && selection[id]?.includes(option.id),
  );
  return maxSelections !== null && chosen.length > maxSelections ? [] : chosen;
}

/** The choices that still stand, or the same selection when all of them do. */
export function stillStanding(groups: ModifierGroup[], selection: Selection): Selection {
  const count = (of: Selection) => Object.values(of).reduce((sum, ids) => sum + ids.length, 0);
  const kept = Object.fromEntries(
    groups.map((group) => [group.id, chosenIn(group, selection).map((option) => option.id)]),
  );
  return count(kept) === count(selection) ? selection : kept;
}

/** The dish's price with its choices. A group's free choices are its dearest ones, so the order they were made in never matters. */
export function priceOf(
  { price, modifierGroups }: Pick<MenuItem, 'price' | 'modifierGroups'>,
  selection: Selection,
) {
  const added = modifierGroups.flatMap((group) =>
    chosenIn(group, selection)
      .map(({ priceDelta }) => priceDelta.amount)
      .sort((one, other) => other - one)
      .slice(group.freeSelections),
  );
  return { ...price, amount: added.reduce((total, amount) => total + amount, price.amount) };
}

/** The groups that need more choices. */
export function missingFrom(groups: ModifierGroup[], selection: Selection) {
  return groups.filter((group) => chosenIn(group, selection).length < group.minSelections);
}

/** What a group's limits ask for. */
export function hintFor({
  minSelections: min,
  maxSelections: max,
  freeSelections,
}: Pick<ModifierGroup, 'minSelections' | 'maxSelections' | 'freeSelections'>) {
  const free = Math.min(freeSelections, max ?? freeSelections);
  const count =
    min === 0
      ? max === null
        ? ''
        : max === 1
          ? ', choose 1'
          : `, choose up to ${max}`
      : max === null
        ? `, choose at least ${min}`
        : min === max
          ? `, choose ${min}`
          : `, choose ${min} to ${max}`;
  const freebies = free === 0 ? '' : free === 1 ? '. 1 is free' : `. ${free} are free`;
  return `${min === 0 ? 'Optional' : 'Required'}${count}${freebies}`;
}
