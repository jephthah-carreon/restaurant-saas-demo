import type { ReactNode } from 'react';

/** Lets a table wider than the page scroll by itself. */
export function TableBox({
  title,
  className = '',
  children,
}: {
  title: string;
  className?: string;
  children: ReactNode;
}) {
  return (
    // It takes focus so the keyboard can scroll it, which not every browser does by itself.
    <div
      role="group"
      aria-label={`${title}, table`}
      // eslint-disable-next-line jsx-a11y-x/no-noninteractive-tabindex
      tabIndex={0}
      className={`focus-visible:outline-ring overflow-x-auto focus-visible:outline-2 print:overflow-visible ${className}`}
    >
      {children}
    </div>
  );
}
