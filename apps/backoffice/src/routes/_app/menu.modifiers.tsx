import { createFileRoute } from '@tanstack/react-router';
import { ModifiersPage } from '../../features/menu/modifiers-page';

export const Route = createFileRoute('/_app/menu/modifiers')({
  staticData: { crumb: 'Modifier groups' },
  component: ModifiersPage,
});
