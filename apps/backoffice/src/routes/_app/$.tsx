import { createFileRoute } from '@tanstack/react-router';
import { NotFoundPage } from '../../shared/route-error';

export const Route = createFileRoute('/_app/$')({
  staticData: { crumb: 'Not found' },
  component: NotFoundPage,
});
