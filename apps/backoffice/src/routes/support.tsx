import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, useLocation, useNavigate } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { backoffice } from '../shared/api';

const expired =
  'This link has expired or was already used. Open the back office again from the admin app.';

export const Route = createFileRoute('/support')({
  component: SupportEntry,
});

/** Where the admin app's support link lands: trades its one-time code for a support sign-in, then opens the home page. */
function SupportEntry() {
  const { hash } = useLocation();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [code] = useState(() => new URLSearchParams(hash).get('code'));
  const [failed, setFailed] = useState(code ? undefined : expired);
  const used = useRef(false);

  useEffect(() => {
    // The code works once, so a second run (Strict Mode, a re-render) must not send it again.
    if (used.current) {
      return;
    }

    used.current = true;
    void navigate({ to: '/support', replace: true });
    if (!code) {
      return;
    }

    void (async () => {
      try {
        const { response, error } = await backoffice.POST('/api/auth/support', { body: { code } });
        if (!response.ok) {
          setFailed(problemMessage(response, error, expired));
          return;
        }

        queryClient.clear();
        await navigate({ to: '/', replace: true });
      } catch {
        setFailed(unreachableMessage);
      }
    })();
  }, [code, navigate, queryClient]);

  return (
    <AuthPage title="Opening the back office for support">
      {failed ? <Banner.Danger>{failed}</Banner.Danger> : <p role="status">Signing you in…</p>}
    </AuthPage>
  );
}
