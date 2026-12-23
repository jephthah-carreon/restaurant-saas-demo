import type { QueryClient } from '@tanstack/react-query';
import { StorefrontMessage } from '@demo/ui/storefront';
import { createRootRouteWithContext, Link } from '@tanstack/react-router';
import { focusAfterMove } from '../shared/title-focus';

export const Route = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  notFoundComponent: () => (
    <StorefrontMessage title="There's no page at this address" titleRef={focusAfterMove}>
      <title>Not found</title>
      <Link to="/">Go to the menu</Link>
    </StorefrontMessage>
  ),
});
