import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { DishImage } from '@demo/ui/dish-image';
import { Field } from '@demo/ui/field';
import { majorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery } from '@tanstack/react-query';
import { useEffect, useEffectEvent } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { Choices } from '../../shared/choices';
import { stillOnMenu } from './still-on-menu';
import { presetDishesQuery, tagNames, type Menu, type MenuItem } from './menu-query';
import { priceSchema } from './price';
import { FormProblem } from '../../shared/use-save';
import { useMenuSave } from './use-save';

type PresetDish = BackofficeSchemas['PresetDishResponse'];

const schema = z.object({
  presetKey: z.string(),
  price: priceSchema,
  categoryIds: z.array(z.string()),
});

type Values = z.input<typeof schema>;

const formField = (field: string) =>
  field === 'basePrice' ? 'price' : field === 'presetKey' ? field : undefined;

interface PresetFormProps {
  menu: Menu;
  onSaved: (saved: MenuItem) => Promise<void>;
}

/** Adds one of the ready-made dishes the menu doesn't have yet. */
export function PresetForm({ menu, onSaved }: PresetFormProps) {
  const { data, isError, isFetching, refetch } = useQuery(presetDishesQuery());
  const dishes = data?.filter((dish) => !dish.onMenu);

  return (
    <>
      <Dialog.Title>Add a preset dish</Dialog.Title>
      {dishes?.[0] ? (
        <DishForm
          menu={menu}
          dishes={dishes}
          first={dishes[0]}
          nameOf={(dishKey) => data?.find(({ key }) => key === dishKey)?.name}
          onSaved={onSaved}
        />
      ) : (
        <>
          {dishes ? (
            <p>Every preset dish is on the menu already.</p>
          ) : isError && !isFetching ? (
            <Banner.Danger>
              <span>The preset dishes didn&rsquo;t load.</span>
              <Button variant="secondary" onClick={() => void refetch()}>
                Try again
              </Button>
            </Banner.Danger>
          ) : (
            <p role="status">Loading the dishes…</p>
          )}
          <div className="flex justify-end">
            <Dialog.Close render={<Button variant="ghost" />}>Close</Dialog.Close>
          </div>
        </>
      )}
    </>
  );
}

function DishForm({
  menu,
  dishes,
  first,
  nameOf,
  onSaved,
}: PresetFormProps & {
  dishes: PresetDish[];
  first: PresetDish;
  nameOf: (dishKey: string) => string | undefined;
}) {
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: {
      presetKey: first.key,
      price: majorUnits(first.suggestedPrice.amount),
      categoryIds: [],
    },
  });
  const { save } = useMenuSave(form, formField, "Couldn't add the dish. Try again.");
  const { errors, isSubmitting } = form.formState;
  const chosenKey = useWatch({ control: form.control, name: 'presetKey' });
  const chosen = dishes.find(({ key }) => key === chosenKey);
  const image = menu.presetImages.find(({ key }) => key === chosen?.imageKey);

  const submit = form.handleSubmit(async ({ presetKey, price, categoryIds }) => {
    const body = {
      presetKey,
      basePrice: { amount: price, currency: menu.currency },
      categoryIds: stillOnMenu(categoryIds, menu),
    };
    await save(() => backoffice.POST('/api/backoffice/menu/items/from-preset', { body }), onSaved);
  });

  function suggestPrice(dish: PresetDish | undefined) {
    if (dish) {
      form.setValue('price', majorUnits(dish.suggestedPrice.amount));
      form.clearErrors('price');
    }
  }

  // The chosen dish can get on the menu while the form is open; the list then shows its first one instead.
  const moveOn = useEffectEvent(() => {
    const name = nameOf(chosenKey);
    if (name) {
      form.setError('root', { message: `${name} is on the menu already.` });
    }

    form.setValue('presetKey', first.key);
    suggestPrice(first);
  });
  // One that this form is adding leaves the list too, just before the dialog closes.
  const isGone = chosen === undefined && !isSubmitting;
  useEffect(() => {
    if (isGone) {
      moveOn();
    }
  }, [isGone]);

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.presetKey?.message}>
        <Field.Label>Dish</Field.Label>
        <Field.Select
          {...form.register('presetKey', {
            onChange: (event: { target: { value: string } }) =>
              suggestPrice(dishes.find(({ key }) => key === event.target.value)),
          })}
        >
          {dishes.map(({ key, name }) => (
            <option key={key} value={key}>
              {name}
            </option>
          ))}
        </Field.Select>
        <Field.Error />
      </Field.Root>
      {chosen ? (
        <div className="flex items-start gap-4">
          <DishImage url={image?.url} className="w-32" />
          <div className="text-muted-foreground flex-1 text-sm">
            <p>{chosen.description}</p>
            {chosen.dietaryTags.length > 0 ? (
              <p>{chosen.dietaryTags.map((tag) => tagNames[tag]).join(', ')}</p>
            ) : null}
          </div>
        </div>
      ) : null}
      <Field.Root error={errors.price?.message}>
        <Field.Label>Price ({menu.currency})</Field.Label>
        <Field.Control inputMode="decimal" autoComplete="off" {...form.register('price')} />
        <Field.Error />
      </Field.Root>
      {menu.categories.length > 0 ? (
        <Controller
          control={form.control}
          name="categoryIds"
          render={({ field }) => (
            <Choices
              legend="Categories"
              options={menu.categories}
              value={field.value}
              onChange={field.onChange}
            />
          )}
        />
      ) : null}
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Adding…' : 'Add dish'}
        </Button>
      </div>
    </form>
  );
}
