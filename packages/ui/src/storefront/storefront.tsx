import { useId, type ReactNode, type Ref } from 'react';
import { Button } from '../button/button';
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
          <div className="text-sm print:hidden [&_a]:underline [&_a]:underline-offset-4">
            {aside}
          </div>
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
        <h3 className="font-medium wrap-break-word [&_a]:outline-none [&_a]:scroll-mb-24 [&_a]:after:absolute [&_a]:after:inset-0">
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
    <label className="has-disabled:text-muted-foreground flex min-h-11 flex-wrap items-center gap-x-3">
      <input
        type={type}
        name={name}
        // Keeps the total from covering the option that has focus.
        className="size-5 shrink-0 scroll-mb-44"
        checked={checked}
        disabled={choice.disabled}
        onChange={onChange}
      />
      <span className="min-w-32 flex-1 wrap-break-word">{choice.name}</span>{' '}
      <span className="ml-auto text-sm tabular-nums">{choice.note}</span>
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
    <div className="bg-background border-border sticky -bottom-6 -mx-6 -mb-6 flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border-t px-6 py-4">
      <div role="status" className="min-w-0">
        <p>
          <span className="text-lg font-semibold tabular-nums">{price}</span>{' '}
          <span className="text-muted-foreground text-sm">{note}</span>
        </p>
        {status ? <p className="text-sm wrap-break-word">{status}</p> : null}
      </div>
      <div className="ml-auto flex gap-2">{children}</div>
    </div>
  );
}

/** The way to the cart, always on screen at the end of the menu. */
export function CartBar({ children }: { children: ReactNode }) {
  return (
    <div className="[&_a]:bg-primary [&_a]:text-primary-foreground [&_a]:focus-visible:outline-ring bg-background border-border sticky bottom-0 z-10 -mx-4 -mb-6 border-t px-4 py-3 [&_a]:flex [&_a]:min-h-11 [&_a]:items-center [&_a]:justify-center [&_a]:rounded-md [&_a]:px-4 [&_a]:font-medium [&_a]:focus-visible:outline-2 [&_a]:focus-visible:outline-offset-2">
      {children}
    </div>
  );
}

export function CartList({ children }: { children: ReactNode }) {
  return (
    <ul className="divide-border border-border flex flex-col divide-y border-y">{children}</ul>
  );
}

/** One line of the cart. Its prices are null while they are asked for, or when it can't be ordered. */
export function CartLineCard({
  name,
  details,
  unitPrice,
  total,
  notes,
  quantity,
  maxQuantity,
  onQuantity,
  onChange,
  onRemove,
}: {
  name: string;
  /** Its choices, and a line for each part of a combo. */
  details: string[];
  unitPrice: string | null;
  total: string | null;
  notes: string[];
  quantity: number;
  maxQuantity: number;
  onQuantity: (quantity: number) => void;
  /** Left out when the dish has no choices to change. */
  onChange?: (() => void) | undefined;
  onRemove: () => void;
}) {
  return (
    <li
      tabIndex={-1}
      className="focus-visible:outline-ring flex flex-col gap-2 py-4 focus-visible:outline-2"
    >
      <div className="flex items-start justify-between gap-4">
        <div className="min-w-0">
          <h2 className="font-medium wrap-break-word">{name}</h2>
          {details.map((detail, index) => (
            <p key={index} className="text-muted-foreground text-sm wrap-break-word">
              {detail}
            </p>
          ))}
          {unitPrice ? (
            <p className="text-muted-foreground text-sm tabular-nums">{`${unitPrice} each`}</p>
          ) : null}
        </div>
        <p className="font-medium tabular-nums">{total}</p>
      </div>
      {notes.map((note) => (
        <p
          key={note}
          className="rounded-md border border-amber-300 bg-amber-50 px-3 py-2 text-sm text-amber-950"
        >
          {note}
        </p>
      ))}
      <div className="flex flex-wrap items-center gap-2">
        <Button
          variant="secondary"
          className="w-10 px-0"
          aria-label={`One fewer ${name}`}
          disabled={quantity <= 1}
          focusableWhenDisabled
          onClick={() => onQuantity(quantity - 1)}
        >
          −
        </Button>
        <span className="min-w-8 text-center tabular-nums">
          <span className="sr-only">Quantity </span>
          {quantity}
        </span>
        <Button
          variant="secondary"
          className="w-10 px-0"
          aria-label={`One more ${name}`}
          disabled={quantity >= maxQuantity}
          focusableWhenDisabled
          onClick={() => onQuantity(quantity + 1)}
        >
          +
        </Button>
        {onChange ? (
          <Button variant="ghost" aria-label={`Change choices of ${name}`} onClick={onChange}>
            Change choices
          </Button>
        ) : null}
        <Button
          variant="ghost"
          aria-label={`Remove ${name}`}
          onClick={({ currentTarget }) => {
            // The button goes away with its line, so the focus moves to the next one.
            const line = currentTarget.closest('li');
            const next = line?.nextElementSibling ?? line?.previousElementSibling;
            if (next instanceof HTMLElement) {
              next.focus();
            }

            onRemove();
          }}
        >
          Remove
        </Button>
      </div>
    </li>
  );
}

/** A part of the checkout under its own heading. */
export function CheckoutSection({ title, children }: { title: string; children: ReactNode }) {
  const headingId = useId();
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-4">
      <h2 id={headingId} className="text-xl font-semibold">
        {title}
      </h2>
      {children}
    </section>
  );
}

/** What the cart costs. It fades while newer prices are on their way. */
export function CartTotals({
  rows,
  total,
  note,
  isUpdating,
}: {
  rows: { label: string; amount: string }[];
  total: string;
  note: string;
  isUpdating: boolean;
}) {
  return (
    <section aria-label="Totals" aria-busy={isUpdating} className="flex flex-col gap-2">
      <dl className={`flex flex-col gap-1 tabular-nums ${isUpdating ? 'opacity-50' : ''}`}>
        {rows.map(({ label, amount }, index) => (
          <div key={`${index} ${label}`} className="flex justify-between gap-4">
            <dt className="min-w-0 wrap-break-word">{label}</dt>
            <dd>{amount}</dd>
          </div>
        ))}
        <div className="flex justify-between gap-4 text-lg font-semibold">
          <dt>Total</dt>
          <dd aria-live="polite">{total}</dd>
        </div>
      </dl>
      <p className="text-muted-foreground text-sm">{isUpdating ? 'Updating prices…' : note}</p>
    </section>
  );
}

/** What happened to an order so far, with the time of each step. */
export function OrderSteps({ steps }: { steps: { name: string; time: string }[] }) {
  return (
    <ol aria-label="Steps" className="flex flex-col gap-1 tabular-nums print:hidden">
      {steps.map(({ name, time }, index) => (
        <li key={index} className="flex max-w-sm justify-between gap-4 last:font-medium">
          <span>{name}</span>
          <span>{time}</span>
        </li>
      ))}
    </ol>
  );
}

/** What a receipt says about the sale itself. */
export function ReceiptDetails({ rows }: { rows: { label: string; value: string }[] }) {
  return (
    <dl className="flex flex-col gap-1 tabular-nums">
      {rows.map(({ label, value }) => (
        <div key={label} className="flex justify-between gap-4">
          <dt>{label}</dt>
          <dd className="min-w-0 text-right wrap-break-word">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** What was ordered, which can't be changed here. */
export function OrderLines({
  lines,
}: {
  lines: { id: string; name: string; details: string[]; total: string }[];
}) {
  return (
    <CartList>
      {lines.map(({ id, name, details, total }) => (
        <li key={id} className="flex items-start justify-between gap-4 py-3">
          <div className="min-w-0 wrap-break-word">
            <p className="font-medium">{name}</p>
            {details.map((detail, index) => (
              <p key={index} className="text-muted-foreground text-sm">
                {detail}
              </p>
            ))}
          </div>
          <p className="tabular-nums">{total}</p>
        </li>
      ))}
    </CartList>
  );
}
