import { Banner } from '@demo/ui/banner';
import { useQuery } from '@tanstack/react-query';
import { endSession } from './end-session';
import { supportSessionsQuery } from './support-query';
import { SupportSessionList } from './support-session-list';
import { useSupportWrite } from './use-support-write';

export function SupportPage() {
  const sessions = useQuery(supportSessionsQuery());
  const { run, busy, message, announcement, status } = useSupportWrite();

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div>
        <h1 className="text-3xl font-semibold">Support sessions</h1>
        <p className="text-muted-foreground mt-1">
          Who from the platform is in a restaurant&rsquo;s back office now, and why. Start one from
          the tenant&rsquo;s page.
        </p>
      </div>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {sessions.isPending ? (
        <p>Loading support sessions…</p>
      ) : sessions.data ? (
        <SupportSessionList
          sessions={sessions.data}
          busy={busy}
          onEnd={(session) => void endSession(run, session)}
        />
      ) : (
        <Banner.Danger>
          The support sessions didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      )}
    </div>
  );
}
