import { Field } from '@demo/ui/field';
import type { ComboCounting } from './reports-query';

/** How the products of a report count a combo. */
export function ComboField({
  value,
  onChange,
}: {
  value: ComboCounting;
  onChange: (value: ComboCounting) => void;
}) {
  return (
    <Field.Root>
      <Field.Label>Combos</Field.Label>
      <Field.Select
        value={value}
        onChange={(event) => onChange(event.target.value as ComboCounting)}
      >
        <option value="parts">As the items in them</option>
        <option value="whole">As one product</option>
      </Field.Select>
    </Field.Root>
  );
}
