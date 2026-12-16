import { safeNextPath } from '@demo/api-client/demo';
import { createPlatformClient } from '@demo/api-client/platform';
import { createFileRoute } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';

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
  const [failed, setFailed] = useState(false);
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
            setFailed(true);
          }
        },
        () => setFailed(true),
      );
  }, [next]);

  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <p role="status" className="text-center text-gray-700">
        {failed ? "The demo admin sign-in isn't available right now." : 'Signing you in…'}
      </p>
    </main>
  );
}
