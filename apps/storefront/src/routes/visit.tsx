import { createFileRoute } from '@tanstack/react-router';
import { VisitPage } from '../features/visit/visit-page';
import { useHashToken } from '../shared/use-hash-token';

/** The code stands after the #, so the browser never sends it with an address. */
export const Route = createFileRoute('/visit')({ component: VisitRoute });

function VisitRoute() {
  const code = useHashToken('/visit', 'code');
  const to = useHashToken('/visit', 'to');
  return <VisitPage key={code} code={code} to={to} />;
}
