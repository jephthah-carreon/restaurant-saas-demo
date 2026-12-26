import { safeNextPath } from '@demo/api-client/demo';
import { createPlatformClient } from '@demo/api-client/platform';
import { unreachableMessage } from '@demo/api-client/problems';
import { createFileRoute } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';

const unavailableMessage = "The demo admin sign-in isn't available right now.";
const tooManyMessage = 'Too many demo sign-ins from your network. Wait a while, then refresh.';

interface DemoStartSearch {
  next?: string;
}

export const Route = createFileRoute('/demo/start')({
  validateSearch: (search: Record<string, unknown>): DemoStartSearch =>
    typeof search.next === 'string' ? { next: search.next } : {},
  component: DemoStartPage,
});

/** Signs the visitor in as a temporary demo platform admin, then goes to `next` on this host (D1.2m, D7.2 (4)). */
function DemoStartPage() {
  const { next } = Route.useSearch();
  const [problem, setProblem] = useState<string>();
  const started = useRef(false);

  useEffect(() => {
    if (started.current) {
      return;
    }

    started.current = true;
    void createPlatformClient()
      .POST('/api/platform/auth/demo')
      .then(
        ({ response }) => {
          if (response.ok) {
            window.location.replace(safeNextPath(next, '/'));
          } else {
            setProblem(response.status === 429 ? tooManyMessage : unavailableMessage);
          }
        },
        () => setProblem(unreachableMessage),
      );
  }, [next]);

  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <p role="status" className="text-center text-gray-700">
        {problem ?? 'Signing you in…'}
      </p>
    </main>
  );
}
