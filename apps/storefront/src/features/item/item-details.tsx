import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import { ChoiceGroup, DishDetails, DishTotal } from '@demo/ui/storefront';
import { useState } from 'react';
import { tagNames, taxNote, type MenuItem } from '../menu/menu-query';
import {
  chosenIn,
  hintFor,
  missingFrom,
  priceOf,
  selectionOf,
  startingSelection,
  stillStanding,
} from './selection';

/** What can be done with a dish once its choices are made. */
export interface ItemAction {
  label: string;
  /** Answers why it can't be done, or null when it was. */
  run: (optionIds: string[], price: MenuItem['price']) => string | null;
}

/** One dish with its choices, and what it costs with them. It starts from `optionIds`, or from the defaults. */
export function ItemDetails({
  item,
  pricesIncludeTax,
  optionIds,
  action,
}: {
  item: MenuItem;
  pricesIncludeTax: boolean;
  optionIds?: string[];
  action?: ItemAction | undefined;
}) {
  const { name, description, dietaryTags, image, isSoldOut, modifierGroups } = item;
  const [chosen, setSelection] = useState(() =>
    optionIds ? selectionOf(modifierGroups, optionIds) : startingSelection(modifierGroups),
  );
  const [refusal, setRefusal] = useState<string | null>(null);
  const selection = stillStanding(modifierGroups, chosen);
  if (selection !== chosen) {
    setSelection(selection);
  }

  const missing = missingFrom(modifierGroups, selection);
  const price = priceOf(item, selection);

  return (
    <>
      <DishDetails
        title={<Dialog.Title>{name}</Dialog.Title>}
        description={description}
        tags={dietaryTags.map((tag) => tagNames[tag])}
        imageUrl={image?.large.url}
        soldOut={isSoldOut}
      />
      {modifierGroups.map((group) => {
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
              note: option.isSoldOut
                ? 'Sold out'
                : option.priceDelta.amount > 0
                  ? `+${formatMoney(option.priceDelta)}`
                  : '',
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
            onClick={() => setRefusal(action.run(Object.values(selection).flat(), price))}
          >
            {action.label}
          </Button>
        ) : null}
      </DishTotal>
    </>
  );
}
