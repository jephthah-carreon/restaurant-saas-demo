import { useId, type ReactNode, type Ref } from 'react';
import { DishImage } from '../dish-image/dish-image';

/** A customer page: the restaurant's name on top, an optional `aside` beside it, and the page under it. */
export function StorefrontPage({
  restaurant,
  aside,
  children,
}: {
  restaurant: string;
  aside?: ReactNode;
  children: ReactNode;
}) {
  return (
    <div className="bg-background text-foreground isolate min-h-dvh font-sans">
      <header className="bg-primary text-primary-foreground">
        <div className="mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-x-6 gap-y-1 px-4 py-4">
          <p className="min-w-0 text-lg font-semibold wrap-break-word">{restaurant}</p>
          <div className="text-sm [&_a]:underline [&_a]:underline-offset-4">{aside}</div>
        </div>
      </header>
      <main className="mx-auto flex max-w-5xl flex-col gap-6 px-4 py-6">{children}</main>
    </div>
  );
}

/** A page with only a message, for when there is nothing else to show. `titleRef` can take focus. */
export function StorefrontMessage({
  title,
  titleRef,
  children,
}: {
  title: string;
  titleRef?: Ref<HTMLHeadingElement>;
  children?: ReactNode;
}) {
  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <div className="flex max-w-md flex-col items-center gap-4 text-center [&_a]:underline">
        <h1 ref={titleRef} tabIndex={-1} className="text-2xl font-semibold outline-none">
          {title}
        </h1>
        {children}
      </div>
    </main>
  );
}

/** The title of a customer page, with what goes under it. `titleRef` can take focus. */
export function StorefrontTitle({
  title,
  titleRef,
  children,
}: {
  title: string;
  titleRef?: Ref<HTMLHeadingElement>;
  children?: ReactNode;
}) {
  return (
    <div className="flex flex-col gap-1">
      <h1
        ref={titleRef}
        tabIndex={-1}
        className="text-3xl font-semibold text-balance wrap-break-word outline-none"
      >
        {title}
      </h1>
      <div className="text-muted-foreground">{children}</div>
    </div>
  );
}

export function StoreList({ children }: { children: ReactNode }) {
  return <ul className="grid grid-cols-1 gap-4 sm:grid-cols-2">{children}</ul>;
}

/** A store in the list. `link` is the link with its name; the whole card follows it. */
export function StoreCard({ link, status }: { link: ReactNode; status: ReactNode }) {
  return (
    <li className="border-border hover:bg-muted has-focus-visible:outline-ring relative flex flex-col gap-1 rounded-lg border p-5 has-focus-visible:outline-2 has-focus-visible:outline-offset-2">
      <h2 className="text-lg font-semibold wrap-break-word [&_a]:outline-none [&_a]:after:absolute [&_a]:after:inset-0">
        {link}
      </h2>
      <p className="text-muted-foreground text-sm">{status}</p>
    </li>
  );
}

/** Jumps to the menu's sections; it stays on screen, and scrolls sideways when there are many. */
export function MenuNav({ sections }: { sections: { id: string; name: string }[] }) {
  return (
    <nav
      aria-label="Menu categories"
      className="bg-background border-border sticky top-0 z-10 -mx-4 overflow-x-auto border-b px-4"
    >
      <ul className="flex gap-2 py-2">
        {sections.map(({ id, name }) => (
          <li key={id}>
            <a
              href={`#${id}`}
              className="hover:bg-muted focus-visible:outline-ring block rounded-md px-3 py-2 text-sm font-medium whitespace-nowrap focus-visible:outline-2 focus-visible:-outline-offset-2"
            >
              {name}
            </a>
          </li>
        ))}
      </ul>
    </nav>
  );
}

export function MenuSection({
  id,
  name,
  children,
}: {
  id: string;
  name: string;
  children: ReactNode;
}) {
  const headingId = `${id}-name`;
  return (
    <section id={id} aria-labelledby={headingId} className="flex scroll-mt-20 flex-col gap-3">
      <h2 id={headingId} className="text-xl font-semibold wrap-break-word">
        {name}
      </h2>
      <ul className="grid grid-cols-1 gap-4 md:grid-cols-2">{children}</ul>
    </section>
  );
}

/** A dish on the menu. When `name` is a link, the whole card follows it. */
export function MenuCard({
  name,
  description,
  price,
  tags,
  imageUrl,
  soldOut,
}: {
  name: ReactNode;
  description: string | null;
  price: string;
  tags: string[];
  imageUrl: string | null | undefined;
  soldOut: boolean;
}) {
  return (
    <li className="border-border has-[a]:hover:bg-muted has-focus-visible:outline-ring relative flex items-start justify-between gap-4 rounded-lg border p-4 has-focus-visible:outline-2 has-focus-visible:outline-offset-2">
      <div className="flex min-w-0 flex-col gap-1">
        <h3 className="font-medium wrap-break-word [&_a]:outline-none [&_a]:after:absolute [&_a]:after:inset-0">
          {name}
        </h3>
        {description ? (
          <p className="text-muted-foreground text-sm wrap-break-word">{description}</p>
        ) : null}
        {tags.length > 0 ? (
          <p className="text-muted-foreground text-xs">{tags.join(' · ')}</p>
        ) : null}
        <p className="font-medium tabular-nums">
          {price}
          {soldOut ? (
            <span className="bg-muted ml-2 rounded-md px-2 py-0.5 text-sm">Sold out</span>
          ) : null}
        </p>
      </div>
      <DishImage url={imageUrl} className={`w-28 ${soldOut ? 'opacity-50 grayscale' : ''}`} />
    </li>
  );
}

/** What a dish is, at the top of its details. */
export function DishDetails({
  title,
  description,
  tags,
  imageUrl,
  soldOut,
}: {
  title: ReactNode;
  description: string | null;
  tags: string[];
  imageUrl: string | null | undefined;
  soldOut: boolean;
}) {
  return (
    <div className="flex flex-col gap-2">
      <DishImage url={imageUrl} className="mb-2 w-full" />
      {title}
      {soldOut ? (
        <p>
          <span className="bg-muted rounded-md px-2 py-0.5 text-sm font-medium">Sold out</span>
        </p>
      ) : null}
      {description ? <p className="text-muted-foreground wrap-break-word">{description}</p> : null}
      {tags.length > 0 ? <p className="text-muted-foreground text-sm">{tags.join(' · ')}</p> : null}
    </div>
  );
}

export interface Choice {
  id: string;
  name: string;
  /** What it adds to the price, or why it can't be chosen. */
  note: string;
  disabled: boolean;
}

/**
 * One choice to make on a dish. A `single` one swaps its option, with "None" when `none` allows it; otherwise options are
 * ticked until it is `full`.
 */
export function ChoiceGroup({
  legend,
  hint,
  single,
  none,
  full,
  options,
  value,
  onChange,
}: {
  legend: string;
  hint: string;
  single: boolean;
  none: boolean;
  full: boolean;
  options: Choice[];
  value: string[];
  onChange: (value: string[]) => void;
}) {
  const name = useId();
  const hintId = `${name}-hint`;
  return (
    <fieldset aria-describedby={hintId} className="flex min-w-0 flex-col">
      <legend className="font-medium wrap-break-word">{legend}</legend>
      <p id={hintId} className="text-muted-foreground mb-1 text-sm">
        {hint}
      </p>
      {single && none ? (
        <ChoiceRow
          type="radio"
          name={name}
          choice={{ id: '', name: 'None', note: '', disabled: false }}
          checked={value.length === 0}
          onChange={() => onChange([])}
        />
      ) : null}
      {options.map((choice) => {
        const checked = value.includes(choice.id);
        return (
          <ChoiceRow
            key={choice.id}
            type={single ? 'radio' : 'checkbox'}
            name={name}
            choice={{ ...choice, disabled: choice.disabled || (!single && full && !checked) }}
            checked={checked}
            onChange={() =>
              onChange(
                single
                  ? [choice.id]
                  : checked
                    ? value.filter((id) => id !== choice.id)
                    : [...value, choice.id],
              )
            }
          />
        );
      })}
    </fieldset>
  );
}

function ChoiceRow({
  type,
  name,
  choice,
  checked,
  onChange,
}: {
  type: 'radio' | 'checkbox';
  name: string;
  choice: Choice;
  checked: boolean;
  onChange: () => void;
}) {
  return (
    <label className="has-disabled:text-muted-foreground flex min-h-11 items-center gap-3">
      <input
        type={type}
        name={name}
        // Keeps the total from covering the option that has focus.
        className="size-5 shrink-0 scroll-mb-32"
        checked={checked}
        disabled={choice.disabled}
        onChange={onChange}
      />
      <span className="min-w-0 flex-1 wrap-break-word">{choice.name}</span>{' '}
      <span className="text-sm tabular-nums">{choice.note}</span>
    </label>
  );
}

/** What a dish costs with its choices, always on screen at the end of its details. */
export function DishTotal({
  price,
  note,
  status,
  children,
}: {
  price: string;
  note: string;
  status: string | null;
  children: ReactNode;
}) {
  return (
    <div className="bg-background border-border sticky -bottom-6 -mx-6 -mb-6 flex items-center justify-between gap-4 border-t px-6 py-4">
      <div role="status" className="min-w-0">
        <p>
          <span className="text-lg font-semibold tabular-nums">{price}</span>{' '}
          <span className="text-muted-foreground text-sm">{note}</span>
        </p>
        {status ? <p className="text-sm wrap-break-word">{status}</p> : null}
      </div>
      {children}
    </div>
  );
}
