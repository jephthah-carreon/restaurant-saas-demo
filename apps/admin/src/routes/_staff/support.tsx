import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { SupportPage, type SupportAsk } from '../../features/support/support-page';

interface SupportSearch {
  session?: string;
  ask?: SupportAsk;
}

export const Route = createFileRoute('/_staff/support')({
  validateSearch: (search: Record<string, unknown>): SupportSearch =>
    typeof search.session === 'string' && (search.ask === 'allow' || search.ask === 'end')
      ? { session: search.session, ask: search.ask }
      : {},
  component: SupportRoute,
});

function SupportRoute() {
  const { session, ask } = Route.useSearch();
  const navigate = useNavigate();
  return (
    <SupportPage
      asked={session && ask ? { sessionId: session, ask } : undefined}
      onAnswered={() => void navigate({ to: '/support', search: {}, replace: true })}
    />
  );
}
