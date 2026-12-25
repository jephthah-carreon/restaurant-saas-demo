import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useEffect, useId, useState } from 'react';
import { focusNow } from '../../shared/title-focus';
import { addToCart, limitText, swapOne, type CartItem } from '../cart/cart-store';
import type { MenuItem, StorefrontMenu } from '../menu/menu-query';
import { ItemDetails } from './item-details';
import { mealChoices, mealOf, mealPrice } from './meal';
import type { Choices } from './selection';

/** The items a meal was offered with, by store. A visit lasts as long as the page. */
const asked = new Set<string>();

/**
 * The item a customer opened on the menu. Once it is in the cart they can be asked if they want its meal, which then
 * takes its place there, so leaving halfway keeps the item.
 */
export function OpenedItem({
  item,
  menu,
  takesOrders,
  onAdded,
  onAsking,
  onClose,
}: {
  item: MenuItem;
  menu: StorefrontMenu;
  takesOrders: boolean;
  onAdded: (name: string) => void;
  /** Whether the question about the meal is on screen now. */
  onAsking: (isAsking: boolean) => void;
  onClose: () => void;
}) {
  const { store, items, pricesIncludeTax } = menu;
  const [added, setAdded] = useState<CartItem>();
  const [mealId, setMealId] = useState<string>();
  // The menu stops naming a meal that sells out, but one that is open stays and says so.
  const meal =
    mealId !== undefined
      ? items.find(({ id }) => id === mealId)
      : takesOrders
        ? mealOf(items, item)
        : undefined;

  const isGone = added !== undefined && meal === undefined;
  useEffect(() => {
    if (isGone) {
      onClose();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- closing is for the moment the meal goes
  }, [isGone]);

  const lineOf = ({ id, name }: MenuItem, choices: Choices, price: MenuItem['price']) => ({
    menuItemId: id,
    name,
    ...choices,
    price,
  });

  function add(choices: Choices, price: MenuItem['price']) {
    const line = lineOf(item, choices, price);
    const limit = addToCart(store.slug, line);
    if (limit) {
      return limitText[limit];
    }

    onAdded(item.name);
    const key = `${store.slug}:${item.id}`;
    if (meal && !asked.has(key)) {
      asked.add(key);
      setAdded(line);
    } else {
      onClose();
    }

    return null;
  }

  function addMeal(from: CartItem, combo: MenuItem, choices: Choices, price: MenuItem['price']) {
    const limit = swapOne(store.slug, from, lineOf(combo, choices, price));
    if (limit) {
      return limitText[limit];
    }

    onAdded(combo.name);
    onClose();
    return null;
  }

  if (isGone) {
    return null;
  }

  if (!added || !meal) {
    return (
      <ItemDetails
        item={item}
        pricesIncludeTax={pricesIncludeTax}
        action={takesOrders ? { label: 'Add to cart', run: add } : undefined}
      />
    );
  }

  if (mealId !== undefined) {
    return (
      <ItemDetails
        key={meal.id}
        titleRef={focusNow}
        item={meal}
        pricesIncludeTax={pricesIncludeTax}
        choices={mealChoices(meal, item, added)}
        action={
          takesOrders
            ? {
                label: 'Add to cart',
                run: (choices, price) => addMeal(added, meal, choices, price),
              }
            : undefined
        }
      />
    );
  }

  const price = mealPrice(meal, item, added);
  return (
    <MealQuestion
      offer={`${item.name} is in your cart. You can have it as ${meal.name}${price ? ` ${price}` : ''}.`}
      onAsking={onAsking}
      onAccept={() => setMealId(meal.id)}
    />
  );
}

function MealQuestion({
  offer,
  onAsking,
  onAccept,
}: {
  offer: string;
  onAsking: (isAsking: boolean) => void;
  onAccept: () => void;
}) {
  const offerId = useId();
  useEffect(() => {
    onAsking(true);
    return () => onAsking(false);
  }, [onAsking]);

  return (
    <>
      <Dialog.Title ref={focusNow} describedBy={offerId}>
        Make it a meal?
      </Dialog.Title>
      <Dialog.Description id={offerId}>{offer}</Dialog.Description>
      <div className="flex flex-wrap justify-end gap-2">
        <Dialog.Close render={<Button variant="secondary" />}>No thanks</Dialog.Close>
        <Button onClick={onAccept}>Make it a meal</Button>
      </div>
    </>
  );
}
