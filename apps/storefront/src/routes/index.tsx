import { createFileRoute } from '@tanstack/react-router';
import { storesQuery } from '../features/menu/menu-query';
import { StoresPage } from '../features/menu/stores-page';

export const Route = createFileRoute('/')({
  loader: ({ context }) => void context.queryClient.prefetchQuery(storesQuery),
  component: StoresPage,
});
