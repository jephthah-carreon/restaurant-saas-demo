import type { QueryClient } from '@tanstack/react-query';
import { createRouter, type RouterHistory } from '@tanstack/react-router';
import { routeTree } from './routeTree.gen';
import { RouteError } from './shared/route-error';
import { trackMoves } from './shared/title-focus';

export function createAppRouter(queryClient: QueryClient, history?: RouterHistory) {
  const router = createRouter({
    routeTree,
    context: { queryClient },
    basepath: import.meta.env.BASE_URL,
    defaultPreload: 'intent',
    defaultErrorComponent: RouteError,
    ...(history ? { history } : {}),
  });
  trackMoves(router);
  return router;
}

declare module '@tanstack/react-router' {
  interface HistoryState {
    /** The menu is the page before this one, so closing a dish goes back to it. */
    openedFromMenu?: boolean;
  }

  interface Register {
    router: ReturnType<typeof createAppRouter>;
  }
}
