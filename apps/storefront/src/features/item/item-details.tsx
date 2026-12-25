import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import { ChoiceGroup, DishDetails, DishTotal } from '@demo/ui/storefront';
import { useState, type Ref } from 'react';
import { tagNames, taxNote, type MenuItem } from '../menu/menu-query';
import {
  askedOf,
  choicesOf,
  chosenIn,
  hintFor,
  missingFrom,
  priceOf,
  selectionOf,
  startingSelection,
  stillStanding,
  type Choices,
} from './selection';

/** What can be done with a dish once its choices are made. */
export interface ItemAction {
  label: string;
  /** Answers why it can't be done, or null when it was. */
  run: (choices: Choices, price: MenuItem['price']) => string | null;
}

/** One dish with its choices, and what it costs with them. It starts from `choices`, or from the defaults. */
export function ItemDetails({
  item,
  pricesIncludeTax,
  choices,
  action,
  titleRef,
}: {
  item: MenuItem;
  pricesIncludeTax: boolean;
  choices?: Choices;
  action?: ItemAction | undefined;
  titleRef?: Ref<HTMLHeadingElement>;
}) {
  const { name, description, dietaryTags, image, isSoldOut, modifierGroups } = item;
  const [chosen, setSelection] = useState(() =>
    choices ? selectionOf(modifierGroups, choices) : startingSelection(modifierGroups),
  );
  const [refusal, setRefusal] = useState<string | null>(null);
  const selection = stillStanding(modifierGroups, chosen);
  if (selection !== chosen) {
    setSelection(selection);
  }

  const groups = askedOf(modifierGroups, selection);
  const missing = missingFrom(groups, selection);
  const price = priceOf(item, selection);

  return (
    <>
      <DishDetails
        title={<Dialog.Title {...(titleRef ? { ref: titleRef } : {})}>{name}</Dialog.Title>}
        description={description}
        tags={dietaryTags.map((tag) => tagNames[tag])}
        imageUrl={image?.large.url}
        soldOut={isSoldOut}
      />
      {groups.map((group) => {
        const { id, name: groupName, options, minSelections, maxSelections } = group;
        const chosen = chosenIn(group, selection).map((option) => option.id);
        return (
          <ChoiceGroup
            key={id}
            legend={groupName}
            hint={hintFor(group)}
            single={maxSelections === 1}
            none={minSelections === 0}
            full={maxSelections !== null && chosen.length >= maxSelections}
            options={options.map((option) => ({
              id: option.id,
              name: option.name,
              note: [
                ...(option.part?.dietaryTags.map((tag) => tagNames[tag]) ?? []),
                ...(option.isSoldOut
                  ? ['Sold out']
                  : option.priceDelta.amount > 0
                    ? [`+${formatMoney(option.priceDelta)}`]
                    : []),
              ].join(' · '),
              disabled: option.isSoldOut,
            }))}
            value={chosen}
            onChange={(value) => setSelection((before) => ({ ...before, [id]: value }))}
          />
        );
      })}
      <DishTotal
        price={formatMoney(price)}
        note={taxNote(pricesIncludeTax)}
        status={
          isSoldOut
            ? 'Sold out'
            : missing.length > 0
              ? `Still to choose: ${missing.map((group) => group.name).join(', ')}`
              : refusal
        }
      >
        <Dialog.Close render={<Button variant="secondary" />}>Close</Dialog.Close>
        {action ? (
          <Button
            disabled={isSoldOut || missing.length > 0}
            onClick={() => setRefusal(action.run(choicesOf(modifierGroups, selection), price))}
          >
            {action.label}
          </Button>
        ) : null}
      </DishTotal>
    </>
  );
}
