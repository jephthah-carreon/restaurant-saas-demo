import type { ReactNode, Ref } from 'react';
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
    <div className="bg-background text-foreground min-h-dvh font-sans">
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

/** A dish on the menu. */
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
    <li className="border-border flex items-start justify-between gap-4 rounded-lg border p-4">
      <div className="flex min-w-0 flex-col gap-1">
        <h3 className="font-medium wrap-break-word">{name}</h3>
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
