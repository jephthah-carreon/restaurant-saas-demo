import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { Link, useRouter, type ErrorComponentProps } from '@tanstack/react-router';
import type { ReactNode } from 'react';
import { ProblemError } from './api';
import { sessionKey } from './session';

/** What a page shows when its guard or its data was refused. */
export function RouteError({ error }: ErrorComponentProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const retry = () => {
    const shown = queryClient.getQueryCache().find({ queryKey: sessionKey, type: 'active' });
    // The page failed on what it had read, so all of it is dropped and read again. A session the layout shows stays
    // until its new answer is in, or the whole layout would go blank.
    void queryClient.resetQueries({
      predicate: (query) => query !== shown,
    });
    void queryClient.invalidateQueries({ queryKey: sessionKey });
    void router.invalidate();
  };
  if (error instanceof ProblemError && error.status === 403) {
    return (
      <Message title="You don't have access to this page">
        {error.permission ? (
          <p>
            Your role doesn't include the <code>{error.permission}</code> permission. Ask an Owner
            if you need it.
          </p>
        ) : (
          <p>Your account can't see this page. Ask an Owner if you need it.</p>
        )}
      </Message>
    );
  }

  if (error instanceof ProblemError && error.status === 404) {
    return <NotFoundPage />;
  }

  return (
    <Message title="This page didn't load">
      <p>Check your connection and try again.</p>
      <Button onClick={retry} className="self-start">
        Try again
      </Button>
    </Message>
  );
}

export function NotFoundPage() {
  return (
    <Message title="Page not found">
      <p>There's nothing at this address, or it belongs to a store you don't work in.</p>
      <Link to="/" className="self-start underline">
        Go to the home page
      </Link>
    </Message>
  );
}

function Message({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-2xl font-semibold">{title}</h1>
      {children}
    </div>
  );
}
