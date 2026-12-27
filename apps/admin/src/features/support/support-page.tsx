import { PageTitle } from '@demo/ui/page-title';
import { Banner } from '@demo/ui/banner';
import { useQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { AllowChangesDialog } from './allow-changes-dialog';
import { endSession } from './end-session';
import { EndSessionDialog } from './end-session-dialog';
import { supportSessionsQuery, type SupportSession } from './support-query';
import { SupportSessionList } from './support-session-list';
import { useSupportWrite } from './use-support-write';

export type SupportAsk = 'allow' | 'end';

interface SupportPageProps {
  /** What the back office's banner sent the admin here to do, for one session. */
  asked: { sessionId: string; ask: SupportAsk } | undefined;
  onAnswered: () => void;
}

export function SupportPage({ asked, onAnswered }: SupportPageProps) {
  const sessions = useQuery(supportSessionsQuery());
  const { run, busy, message, announcement, status } = useSupportWrite();
  const [allowing, setAllowing] = useState<SupportSession>();
  const heading = useRef<HTMLHeadingElement>(null);
  // A dialog the banner opened has no button to return focus to; one opened from the list does.
  const [openedFromList, setOpenedFromList] = useState(false);
  const askedFor = asked
    ? sessions.data?.find((open) => open.id === asked.sessionId && open.isYours)
    : undefined;
  const asking = asked && askedFor && !(asked.ask === 'allow' && askedFor.changesAllowed);

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div>
        <PageTitle>Support sessions · Admin</PageTitle>
        <h1 ref={heading} tabIndex={-1} className="text-3xl font-semibold outline-none">
          Support sessions
        </h1>
        <p className="text-muted-foreground mt-1">
          Who from the platform is in a restaurant&rsquo;s back office now, and why. Start one from
          the tenant&rsquo;s page.
        </p>
      </div>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {asked && sessions.data && !askedFor ? (
        <Banner.Info>
          That support session isn&rsquo;t open any more, or isn&rsquo;t yours.
        </Banner.Info>
      ) : null}
      {asked?.ask === 'allow' && askedFor?.changesAllowed ? (
        <Banner.Info>Changes are already allowed in {askedFor.tenantName}.</Banner.Info>
      ) : null}
      {sessions.isPending ? (
        <p>Loading support sessions…</p>
      ) : sessions.data ? (
        <SupportSessionList
          sessions={sessions.data}
          busy={busy}
          onEnd={(session) => void endSession(run, session)}
          onAllow={(session) => {
            setOpenedFromList(true);
            setAllowing(session);
          }}
        />
      ) : (
        <Banner.Danger>
          The support sessions didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      )}
      <AllowChangesDialog
        session={allowing ?? (asking && asked.ask === 'allow' ? askedFor : undefined)}
        run={run}
        {...(openedFromList ? {} : { finalFocus: heading })}
        onClose={() => {
          setAllowing(undefined);
          onAnswered();
        }}
      />
      <EndSessionDialog
        session={asking && asked.ask === 'end' ? askedFor : undefined}
        onEnd={(session) => void endSession(run, session)}
        onClose={onAnswered}
        finalFocus={heading}
      />
    </div>
  );
}
