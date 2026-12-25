import type { MenuItem, ModifierGroup } from '../menu/menu-query';

/** The chosen option ids by modifier group id. A combo's parts can share a group, so theirs has the part's option before it. */
export type Selection = Record<string, string[]>;

/** The choices of a dish as the API takes them: its own options, and those of a combo's parts. */
export interface Choices {
  optionIds: string[];
  parts?: { optionId: string; optionIds: string[] }[];
}

type Option = ModifierGroup['options'][number];

const partGroups = ({ id, name, part }: Option) =>
  part?.modifierGroups.map((group) => ({
    ...group,
    id: `${id}/${group.id}`,
    name: `${name}: ${group.name}`,
  })) ?? [];

/** The dish's groups with those of every part that a combo could have. */
const everyGroup = (groups: ModifierGroup[]) =>
  groups.flatMap((group) => [group, ...group.options.flatMap(partGroups)]);

/** The groups to choose from now: a chosen part's own come after the one it was chosen in. */
export function askedOf(groups: ModifierGroup[], selection: Selection) {
  const names = groups.flatMap((group) => chosenIn(group, selection).map(({ name }) => name));
  const isTwice = (name: string) => names.indexOf(name) !== names.lastIndexOf(name);
  return groups.flatMap((group) => [
    group,
    ...chosenIn(group, selection).flatMap((option) =>
      partGroups(
        isTwice(option.name) ? { ...option, name: `${group.name}, ${option.name}` } : option,
      ),
    ),
  ]);
}

/** A part that a combo always has: a required choice of one item. */
const isFixed = ({ options, minSelections }: ModifierGroup) =>
  minSelections > 0 &&
  options.length === 1 &&
  options.every(({ part, isSoldOut }) => part && !isSoldOut);

/** The defaults, and each fixed part of a combo. */
export function startingSelection(groups: ModifierGroup[]): Selection {
  return Object.fromEntries(
    everyGroup(groups).map((group) => [
      group.id,
      group.options
        .filter(({ isDefault }) => isDefault || isFixed(group))
        .map((option) => option.id),
    ]),
  );
}

/** The choices a dish in the cart was given. A part it doesn't have starts from the defaults. */
export function selectionOf(
  groups: ModifierGroup[],
  { optionIds, parts = [] }: Choices,
): Selection {
  const pick = (from: ModifierGroup[], ids: string[]): [string, string[]][] =>
    from.map((group) => [
      group.id,
      group.options.map(({ id }) => id).filter((id) => ids.includes(id) || isFixed(group)),
    ]);
  return {
    ...startingSelection(groups),
    ...Object.fromEntries([
      ...pick(groups, optionIds),
      ...groups
        .flatMap(({ options }) => options)
        .filter(({ id }) => optionIds.includes(id))
        .flatMap((option) =>
          pick(
            partGroups(option),
            parts.find(({ optionId }) => optionId === option.id)?.optionIds ?? [],
          ),
        ),
    ]),
  };
}

export function choicesOf(groups: ModifierGroup[], selection: Selection): Choices {
  const chosen = groups.flatMap((group) => chosenIn(group, selection));
  const parts = chosen
    .map((option) => ({
      optionId: option.id,
      optionIds: partGroups(option).flatMap((group) => idsIn(group, selection)),
    }))
    .filter(({ optionIds }) => optionIds.length > 0);
  return {
    optionIds: chosen.map(({ id }) => id),
    ...(parts.length > 0 ? { parts } : {}),
  };
}

const idsIn = (group: ModifierGroup, selection: Selection) =>
  chosenIn(group, selection).map(({ id }) => id);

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
    everyGroup(groups).map((group) => [group.id, idsIn(group, selection)]),
  );
  return count(kept) === count(selection) ? selection : kept;
}

/** The dish's price with its choices. A group's free choices are its dearest ones, so the order they were made in never matters. */
export function priceOf(
  { price, modifierGroups }: Pick<MenuItem, 'price' | 'modifierGroups'>,
  selection: Selection,
) {
  const added = askedOf(modifierGroups, selection).flatMap((group) =>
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
