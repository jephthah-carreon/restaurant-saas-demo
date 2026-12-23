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
  startingSelection,
  stillStanding,
} from './selection';

/** One dish with its choices, and what it costs with them. */
export function ItemDetails({
  item,
  pricesIncludeTax,
}: {
  item: MenuItem;
  pricesIncludeTax: boolean;
}) {
  const { name, description, dietaryTags, image, isSoldOut, modifierGroups } = item;
  const [chosen, setSelection] = useState(() => startingSelection(modifierGroups));
  const selection = stillStanding(modifierGroups, chosen);
  if (selection !== chosen) {
    setSelection(selection);
  }

  const missing = missingFrom(modifierGroups, selection);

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
        price={formatMoney(priceOf(item, selection))}
        note={taxNote(pricesIncludeTax)}
        status={
          isSoldOut
            ? 'Sold out'
            : missing.length > 0
              ? `Still to choose: ${missing.map((group) => group.name).join(', ')}`
              : null
        }
      >
        <Dialog.Close render={<Button variant="secondary" />}>Close</Dialog.Close>
      </DishTotal>
    </>
  );
}
