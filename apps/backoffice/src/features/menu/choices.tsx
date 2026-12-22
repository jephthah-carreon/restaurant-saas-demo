import type { Menu } from './menu-query';

/** Checkboxes that together hold a list of ids. */
export function Choices<T extends string>({
  legend,
  options,
  value,
  onChange,
}: {
  legend: string;
  options: readonly { id: T; name: string }[];
  value: readonly T[];
  onChange: (value: T[]) => void;
}) {
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-1.5 text-sm font-medium">{legend}</legend>
      <div className="flex flex-wrap gap-x-5 gap-y-2">
        {options.map(({ id, name }) => (
          <label key={id} className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              className="size-5"
              checked={value.includes(id)}
              onChange={(event) =>
                onChange(
                  event.target.checked ? [...value, id] : value.filter((chosen) => chosen !== id),
                )
              }
            />
            {name}
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/** The chosen categories the menu still has: one archived meanwhile is no longer shown, so it can't be unticked. */
export function stillOnMenu(categoryIds: readonly string[], menu: Menu) {
  return categoryIds.filter((chosen) => menu.categories.some(({ id }) => id === chosen));
}
