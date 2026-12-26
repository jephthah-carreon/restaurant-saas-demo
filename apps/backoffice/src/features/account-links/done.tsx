import { useQueryClient } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useEffect } from 'react';
import { sessionKey } from '../../shared/session';

/** What just happened, and the way to the sign-in page. The session is read again there, since it may have ended. */
export function Done({ children }: { children: string }) {
  const queryClient = useQueryClient();
  useEffect(() => queryClient.removeQueries({ queryKey: sessionKey }), [queryClient]);

  return (
    <>
      <p ref={focusOnMount} tabIndex={-1} className="outline-none">
        {children}
      </p>
      <Link to="/sign-in" className="underline underline-offset-4">
        Go to sign in
      </Link>
    </>
  );
}

export const focusOnMount = (element: HTMLElement | null) => element?.focus();
