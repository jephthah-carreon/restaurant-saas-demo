import { useEffect } from 'react';

/** The browser tab's title. Until a page sets one, the app's own from its index.html shows. */
export function PageTitle({ children }: { children: string }) {
  useEffect(() => {
    document.title = children;
  }, [children]);

  return null;
}
