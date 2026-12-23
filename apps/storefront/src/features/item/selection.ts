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

/** The options chosen in a group that can still be had. */
export function chosenIn({ id, options }: ModifierGroup, selection: Selection) {
  return options.filter((option) => !option.isSoldOut && selection[id]?.includes(option.id));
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
  freeSelections: free,
}: Pick<ModifierGroup, 'minSelections' | 'maxSelections' | 'freeSelections'>) {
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
