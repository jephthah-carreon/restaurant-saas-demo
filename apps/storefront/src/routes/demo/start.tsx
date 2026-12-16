import { createBackofficeClient } from '@demo/api-client/backoffice';
import { safeNextPath } from '@demo/api-client/demo';
import { createFileRoute } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';

interface DemoStartSearch {
  persona: string;
  next?: string;
}

export const Route = createFileRoute('/demo/start')({
  validateSearch: (search: Record<string, unknown>): DemoStartSearch => ({
    persona: typeof search.persona === 'string' ? search.persona : '',
    ...(typeof search.next === 'string' ? { next: search.next } : {}),
  }),
  component: DemoStartPage,
});

/** Signs the visitor in as one of this restaurant's demo personas, then goes to `next` on this host (D7.2 (2)). */
function DemoStartPage() {
  const { persona, next } = Route.useSearch();
  const [failed, setFailed] = useState(false);
  const started = useRef(false);

  useEffect(() => {
    if (started.current) {
      return;
    }

    started.current = true;
    void createBackofficeClient()
      .POST('/api/auth/demo/{persona}', { params: { path: { persona } } })
      .then(
        ({ response }) => {
          if (response.ok) {
            window.location.replace(safeNextPath(next, '/manage/'));
          } else {
            setFailed(true);
          }
        },
        () => setFailed(true),
      );
  }, [persona, next]);

  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <p role="status" className="text-center text-gray-700">
        {failed
          ? "This demo sign-in isn't available. Go back and pick another persona."
          : 'Signing you in…'}
      </p>
    </main>
  );
}
