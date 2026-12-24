import type { AnyRouter } from '@tanstack/react-router';

let moved = false;

/** Remembers when the customer moves to another page, so its title can take the focus the old page had. */
export function trackMoves(router: AnyRouter) {
  router.subscribe('onBeforeNavigate', ({ fromLocation, pathChanged }) => {
    if (fromLocation && pathChanged) {
      moved = true;
    }
  });
}

/** For something that goes away when it is pressed, and would take the focus with it. */
export function focusTitle() {
  document.querySelector('h1')?.focus({ preventScroll: true });
}

/** For the title of a loaded page; the first page opened leaves the focus alone. */
export function focusAfterMove(title: HTMLElement | null) {
  if (title && moved) {
    moved = false;
    title.focus({ preventScroll: true });
  }
}

/** For the title of a view that takes another's place on the same page. */
export function focusNow(title: HTMLElement | null) {
  title?.focus({ preventScroll: true });
}
