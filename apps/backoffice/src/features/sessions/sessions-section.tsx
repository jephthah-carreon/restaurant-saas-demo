import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { queryOptions, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { backoffice, read } from '../../shared/api';
import { shortDateTime } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { useWrite } from '../../shared/use-write';

export function sessionsQuery() {
  return queryOptions({
    queryKey: ['sessions'],
    queryFn: async () => read(await backoffice.GET('/api/auth/sessions')).sessions,
  });
}

/** Ends one session; one that has already ended (404) counts as done. */
async function endSession(sessionId: string) {
  const result = await backoffice.DELETE('/api/auth/sessions/{sessionId}', {
    params: { path: { sessionId } },
  });
  return result.response.status === 404
    ? { response: new Response(null, { status: 204 }) }
    : result;
}

/** Where the signed-in person is signed in, and ending the ones they don't recognise. */
export function SessionsSection() {
  const { me } = useSession();
  const { data: sessions } = useSuspenseQuery(sessionsQuery());
  const queryClient = useQueryClient();
  const { run, busy, message } = useWrite();
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');

  async function change(
    write: () => Promise<{ response: Response; error?: unknown }>,
    done: string,
  ) {
    setAnnouncement('');
    if (await run(write, "Couldn't end the session. Try again.")) {
      setAnnouncement(done);
      status.current?.focus();
    }

    await queryClient.invalidateQueries({ queryKey: sessionsQuery().queryKey });
  }

  return (
    <section aria-labelledby="sessions-heading" className="flex flex-col gap-4">
      <h2 id="sessions-heading" className="text-lg font-semibold">
        Your sessions
      </h2>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <ul className="divide-border flex flex-col divide-y">
        {sessions.map(({ id, device, signedInAt, lastActiveAt, isCurrent }) => (
          <li key={id} className="flex flex-wrap items-center justify-between gap-3 py-3">
            <div>
              <p className="font-medium">
                {device}
                {isCurrent ? ' (this session)' : ''}
              </p>
              <p className="text-muted-foreground text-sm">
                Signed in {shortDateTime(signedInAt)}, last active {shortDateTime(lastActiveAt)}
              </p>
            </div>
            {isCurrent ? null : (
              <Button
                variant="secondary"
                disabled={busy}
                focusableWhenDisabled
                aria-label={`Sign out ${device}, signed in ${shortDateTime(signedInAt)}`}
                onClick={() => void change(() => endSession(id), `Signed out ${device}.`)}
              >
                Sign out
              </Button>
            )}
          </li>
        ))}
      </ul>
      {me.demo ? (
        <p>Demo accounts are shared, so only this session is listed.</p>
      ) : (
        <div className="flex flex-col gap-2">
          <p>
            Signing out everywhere else also ends your sessions at other restaurants, within 5
            minutes.
          </p>
          <Button
            variant="secondary"
            disabled={busy}
            focusableWhenDisabled
            className="self-start"
            onClick={() =>
              void change(
                () => backoffice.POST('/api/auth/sessions/sign-out-others'),
                'Signed out everywhere else.',
              )
            }
          >
            Sign out everywhere else
          </Button>
        </div>
      )}
    </section>
  );
}
