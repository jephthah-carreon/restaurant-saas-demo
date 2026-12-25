import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { majorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import {
  useFieldArray,
  useForm,
  useFormState,
  useWatch,
  type FieldPath,
  type UseFormReturn,
} from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { countSchema, countText, optionalCountSchema } from './count';
import { menuQuery, type Menu, type ModifierGroup } from './menu-query';
import { MoveButtons } from './move-buttons';
import { priceSchema } from './price';
import { FormProblem, StaleBanner } from '../../shared/use-save';
import { useMenuSave } from './use-save';

const nameSchema = z.string().trim().max(60, 'Use up to 60 characters.');

const schema = z.object({
  name: nameSchema.min(1, 'Enter a name.'),
  kitchenName: nameSchema,
  minSelections: countSchema,
  maxSelections: optionalCountSchema,
  freeSelections: countSchema,
  options: z
    .array(
      z.object({
        /** Null for an option that isn't saved yet. The field array keeps `id` for itself. */
        optionId: z.string().nullable(),
        name: nameSchema.min(1, 'Enter a name.'),
        price: priceSchema,
        taxCategoryId: z.string(),
        linkedMenuItemId: z.string(),
        isDefault: z.boolean(),
      }),
    )
    .min(1, 'Add at least one option.'),
});

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;
type Option = Values['options'][number];

/** The form's field for one the API names; an option's price is the only one called something else. */
function formField(field: string): FieldPath<Values> | undefined {
  const option = /^options\[(\d+)\]\.(name|priceDelta|taxCategoryId|linkedMenuItemId)$/.exec(field);
  if (option) {
    const name = option[2] === 'priceDelta' ? 'price' : option[2];
    return `options.${Number(option[1])}.${name as 'name' | 'price' | 'taxCategoryId' | 'linkedMenuItemId'}`;
  }

  return topFields.find((name) => name === field);
}

const topFields = [
  'name',
  'kitchenName',
  'minSelections',
  'maxSelections',
  'freeSelections',
  'options',
] as const;

const newOption: Option = {
  optionId: null,
  name: '',
  price: '0.00',
  taxCategoryId: '',
  linkedMenuItemId: '',
  isDefault: false,
};

function valuesOf(group: ModifierGroup | null): Values {
  return {
    name: group?.name ?? '',
    kitchenName: group?.kitchenName ?? '',
    minSelections: countText(group?.minSelections ?? 0),
    maxSelections: countText(group?.maxSelections),
    freeSelections: countText(group?.freeSelections ?? 0),
    options: group?.options.map(
      ({ id, priceDelta, taxCategoryId, linkedMenuItemId, ...option }) => ({
        ...option,
        optionId: id,
        price: majorUnits(priceDelta.amount),
        taxCategoryId: taxCategoryId ?? '',
        linkedMenuItemId: linkedMenuItemId ?? '',
      }),
    ) ?? [newOption],
  };
}

/** Adds a group, or changes `group`, with all its options. A shared demo restaurant's names and options are fixed. */
export function ModifierGroupForm({
  group,
  menu,
  onSaved,
}: {
  group: ModifierGroup | null;
  menu: Menu;
  onSaved: (saved: ModifierGroup) => Promise<void>;
}) {
  const [current, setCurrent] = useState(group);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(group),
  });
  const { save, stale, reload } = useMenuSave(
    form,
    formField,
    "Couldn't save the group. Try again.",
  );
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async ({ kitchenName, options, ...values }) => {
    const body = {
      ...values,
      kitchenName: kitchenName || null,
      options: options.map(({ optionId, price, taxCategoryId, linkedMenuItemId, ...option }) => ({
        ...option,
        id: optionId,
        priceDelta: { amount: price, currency: menu.currency },
        linkedMenuItemId: linkedMenuItemId || null,
        // A menu item brings its own.
        taxCategoryId: linkedMenuItemId ? null : taxCategoryId || null,
      })),
    };
    await save<ModifierGroup>(
      () =>
        current
          ? backoffice.PUT('/api/backoffice/menu/modifier-groups/{modifierGroupId}', {
              params: {
                path: { modifierGroupId: current.id },
                header: { 'If-Match': current.etag },
              },
              body,
            })
          : backoffice.POST('/api/backoffice/menu/modifier-groups', { body }),
      onSaved,
    );
  });

  function show(fresh: Menu) {
    const found = fresh.modifierGroups.find(({ id }) => id === current?.id);
    if (found) {
      setCurrent(found);
      form.reset(valuesOf(found), { keepFieldsRef: true });
      form.setFocus('name');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>{current ? `Edit ${current.name}` : 'Add a modifier group'}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="group"
          onReload={() =>
            void reload(
              menuQuery(),
              show,
              'This group is no longer on the menu. Close this to see what is.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Name</Field.Label>
        <Field.Control
          autoComplete="off"
          readOnly={menu.textLocked}
          className="read-only:bg-muted"
          {...form.register('name')}
        />
        <Field.Hint>What customers see, such as Choose a side.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.kitchenName?.message}>
        <Field.Label>Name in the kitchen</Field.Label>
        <Field.Control
          autoComplete="off"
          readOnly={menu.textLocked}
          className="read-only:bg-muted"
          {...form.register('kitchenName')}
        />
        <Field.Hint>Leave empty to use the name.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.minSelections?.message}>
        <Field.Label>Choose at least</Field.Label>
        <Field.Control inputMode="numeric" autoComplete="off" {...form.register('minSelections')} />
        <Field.Hint>1 or more makes a choice required.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.maxSelections?.message}>
        <Field.Label>Choose at most</Field.Label>
        <Field.Control inputMode="numeric" autoComplete="off" {...form.register('maxSelections')} />
        <Field.Hint>Leave empty for any number.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.freeSelections?.message}>
        <Field.Label>Free choices</Field.Label>
        <Field.Control
          inputMode="numeric"
          autoComplete="off"
          {...form.register('freeSelections')}
        />
        <Field.Hint>How many choices cost nothing before options add their price.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Options form={form} menu={menu} />
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : current ? 'Save group' : 'Add group'}
        </Button>
      </div>
    </form>
  );
}

function Options({ form, menu }: { form: UseFormReturn<Values, unknown, Output>; menu: Menu }) {
  const { fields, append, remove, move } = useFieldArray({
    control: form.control,
    name: 'options',
  });
  const addButton = useRef<HTMLButtonElement>(null);
  const { errors } = useFormState({ control: form.control });
  const problem = errors.options?.message ?? errors.options?.root?.message;
  const hasItems = menu.items.some(({ kind }) => kind === 'standard');
  const isFull = fields.length >= menu.limits.optionsPerGroup;

  return (
    <>
      {fields.map(({ id }, index) => (
        <OptionFields
          key={id}
          form={form}
          menu={menu}
          index={index}
          count={fields.length}
          onMove={(step) => move(index, index + step)}
          onRemove={() => {
            flushSync(() => remove(index));
            addButton.current?.focus();
          }}
        />
      ))}
      {problem ? (
        <p role="alert" className="text-sm text-red-700">
          {problem}
        </p>
      ) : null}
      {menu.textLocked ? null : isFull ? (
        <p className="text-sm">A group has room for {menu.limits.optionsPerGroup} options.</p>
      ) : (
        <div>
          <Button
            ref={addButton}
            variant="secondary"
            onClick={() =>
              append(newOption, {
                focusName: `options.${fields.length}.${hasItems ? 'linkedMenuItemId' : 'name'}`,
              })
            }
          >
            Add an option
          </Button>
        </div>
      )}
    </>
  );
}

/** One option. It reads its own errors, so they show and clear without the rest of the list changing. */
function OptionFields({
  form,
  menu,
  index,
  count,
  onMove,
  onRemove,
}: {
  form: UseFormReturn<Values, unknown, Output>;
  menu: Menu;
  index: number;
  count: number;
  onMove: (step: -1 | 1) => void;
  onRemove: () => void;
}) {
  const [typed, linkedId] = useWatch({
    control: form.control,
    name: [`options.${index}.name`, `options.${index}.linkedMenuItemId`],
  });
  const { errors: all } = useFormState({ control: form.control, name: `options.${index}` });
  const errors = all.options?.[index];
  const name = typed?.trim() || `option ${index + 1}`;
  const items = menu.items.filter(({ kind }) => kind === 'standard');

  const nameOf = (itemId: string) =>
    items
      .find(({ id }) => id === itemId)
      ?.name.slice(0, 60)
      .trim();
  // Outlasts taking the item off, so a name that nobody typed never stays for another item.
  const [filledIn, setFilledIn] = useState(() => nameOf(linkedId));

  /** Names the option after its item, unless someone gave it a name of its own. */
  function nameAfter(itemId: string) {
    const [next, current] = [nameOf(itemId), form.getValues(`options.${index}.name`).trim()];
    if (next && (!current || current === filledIn)) {
      form.setValue(`options.${index}.name`, next, { shouldValidate: true });
      setFilledIn(next);
    }
  }

  return (
    <fieldset className="border-border flex flex-col gap-3 rounded-md border p-3">
      <legend className="px-1 text-sm font-medium">Option {index + 1}</legend>
      {menu.textLocked ? (
        linkedId ? (
          <p className="text-sm">
            {`Stands for ${items.find(({ id }) => id === linkedId)?.name ?? 'an item that was archived'}`}
          </p>
        ) : null
      ) : linkedId || items.length > 0 ? (
        <Field.Root error={errors?.linkedMenuItemId?.message}>
          <Field.Label>Menu item</Field.Label>
          <Field.Select
            {...form.register(`options.${index}.linkedMenuItemId`, {
              onChange: (event: { target: { value: string } }) => nameAfter(event.target.value),
            })}
            // The items can change while the form is open.
            value={linkedId}
          >
            <option value="">None, a choice of its own</option>
            {linkedId && !items.some(({ id }) => id === linkedId) ? (
              <option value={linkedId}>An item that was archived</option>
            ) : null}
            {items.map((item) => (
              <option key={item.id} value={item.id}>
                {item.name}
              </option>
            ))}
          </Field.Select>
          <Field.Hint>For a combo: the item a customer gets with this option.</Field.Hint>
          <Field.Error />
        </Field.Root>
      ) : null}
      <Field.Root error={errors?.name?.message}>
        <Field.Label>Option name</Field.Label>
        <Field.Control
          autoComplete="off"
          readOnly={menu.textLocked}
          className="read-only:bg-muted"
          {...form.register(`options.${index}.name`)}
        />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors?.price?.message}>
        <Field.Label>Adds to the price ({menu.currency})</Field.Label>
        <Field.Control
          inputMode="decimal"
          autoComplete="off"
          {...form.register(`options.${index}.price`)}
        />
        <Field.Error />
      </Field.Root>
      {linkedId ? null : (
        <Field.Root error={errors?.taxCategoryId?.message}>
          <Field.Label>Tax category</Field.Label>
          <Field.Select {...form.register(`options.${index}.taxCategoryId`)}>
            <option value="">Same as the item</option>
            {menu.taxCategories.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </Field.Select>
          <Field.Error />
        </Field.Root>
      )}
      <label className="flex items-center gap-2 text-sm">
        <input
          type="checkbox"
          className="size-5"
          {...form.register(`options.${index}.isDefault`)}
        />
        Chosen to start with
      </label>
      <div className="flex flex-wrap gap-2">
        <MoveButtons name={name} index={index} count={count} disabled={false} onMove={onMove} />
        {menu.textLocked ? null : (
          <Button variant="secondary" aria-label={`Remove ${name}`} onClick={onRemove}>
            Remove
          </Button>
        )}
      </div>
    </fieldset>
  );
}
