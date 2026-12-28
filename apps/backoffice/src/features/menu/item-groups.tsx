import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useRef } from 'react';
import { flushSync } from 'react-dom';
import { useFieldArray, useFormState, type UseFormReturn } from 'react-hook-form';
import { countText } from './count';
import type { ItemOutput, ItemValues } from './item-schema';
import { isMadeOfItems, type Menu } from './menu-query';
import { MoveButtons } from './move-buttons';

/** The modifier groups an item offers, in order, each with the item's own limits when they differ from the group's. */
export function ItemGroups({
  form,
  menu,
  isCombo,
}: {
  form: UseFormReturn<ItemValues, unknown, ItemOutput>;
  menu: Menu;
  /** Only a combo can offer a group whose options are menu items. */
  isCombo: boolean;
}) {
  const { fields, append, remove, move } = useFieldArray({
    control: form.control,
    name: 'modifierGroups',
  });
  // What a shared demo restaurant's combos are made of stays.
  const fixed = isCombo && menu.textLocked;
  const picker = useRef<HTMLSelectElement>(null);
  const { errors } = useFormState({ control: form.control, name: 'modifierGroups' });
  const groupsById = new Map(menu.modifierGroups.map((group) => [group.id, group]));
  const chosen = new Set(fields.map(({ modifierGroupId }) => modifierGroupId));
  const others = menu.modifierGroups.filter(
    (group) => !chosen.has(group.id) && (isCombo || !isMadeOfItems(group)),
  );

  function add() {
    const modifierGroupId = picker.current?.value;
    if (modifierGroupId) {
      append(
        { modifierGroupId, minSelections: '', maxSelections: '' },
        { focusName: `modifierGroups.${fields.length}.minSelections` },
      );
    }
  }

  return (
    <section aria-labelledby="item-groups" className="flex flex-col gap-3">
      <h3 id="item-groups" className="text-sm font-medium">
        Modifier groups
      </h3>
      {fields.map(({ id, modifierGroupId }, index) => {
        const group = groupsById.get(modifierGroupId);
        const name = group?.name ?? 'A group that was archived';
        const problem = errors.modifierGroups?.[index]?.modifierGroupId?.message;
        return (
          <fieldset key={id} className="border-border flex flex-col gap-3 rounded-md border p-3">
            <legend className="px-1 text-sm font-medium">{name}</legend>
            {problem ? (
              <p role="alert" className="text-sm text-red-700">
                {problem}
              </p>
            ) : null}
            <div className="grid grid-cols-2 gap-3">
              <Field.Root error={errors.modifierGroups?.[index]?.minSelections?.message}>
                <Field.Label>Choose at least</Field.Label>
                <Field.Control
                  inputMode="numeric"
                  autoComplete="off"
                  placeholder={countText(group?.minSelections)}
                  {...form.register(`modifierGroups.${index}.minSelections`)}
                />
                <Field.Error />
              </Field.Root>
              <Field.Root error={errors.modifierGroups?.[index]?.maxSelections?.message}>
                <Field.Label>Choose at most</Field.Label>
                <Field.Control
                  inputMode="numeric"
                  autoComplete="off"
                  placeholder={countText(group?.maxSelections) || 'Any'}
                  {...form.register(`modifierGroups.${index}.maxSelections`)}
                />
                <Field.Error />
              </Field.Root>
            </div>
            <div className="flex flex-wrap gap-2">
              <MoveButtons
                name={name}
                index={index}
                count={fields.length}
                disabled={false}
                onMove={(step) => move(index, index + step)}
              />
              {fixed ? null : (
                <Button
                  variant="secondary"
                  aria-label={`Remove ${name}`}
                  onClick={() => {
                    flushSync(() => remove(index));
                    picker.current?.focus();
                  }}
                >
                  Remove
                </Button>
              )}
            </div>
          </fieldset>
        );
      })}
      {fields.length > 0 ? (
        <p className="text-muted-foreground text-sm">
          Leave a limit empty to use the group&rsquo;s.
        </p>
      ) : null}
      {others.length > 0 && !fixed ? (
        <Field.Root>
          <Field.Label>Add a modifier group</Field.Label>
          <div className="flex gap-2">
            <Field.Select ref={picker} className="min-w-0 flex-1">
              {others.map(({ id, name }) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </Field.Select>
            <Button variant="secondary" onClick={add}>
              {isCombo ? 'Add to combo' : 'Add to item'}
            </Button>
          </div>
        </Field.Root>
      ) : null}
    </section>
  );
}
