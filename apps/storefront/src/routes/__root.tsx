import type { QueryClient } from '@tanstack/react-query';
import { StorefrontMessage } from '@demo/ui/storefront';
import { createRootRouteWithContext, Link } from '@tanstack/react-router';

export const Route = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  notFoundComponent: () => (
    <StorefrontMessage title="There's no page at this address">
      <title>Not found</title>
      <Link to="/">Go to the menu</Link>
    </StorefrontMessage>
  ),
});
