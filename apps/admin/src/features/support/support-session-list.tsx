import { Button } from '@demo/ui/button';
import type { SupportSession } from './support-query';

const time = new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' });

interface SupportSessionListProps {
  sessions: SupportSession[];
  busy: boolean;
  onEnd: (session: SupportSession) => void;
}

/** Open support sessions, each with its reason and an End button. */
export function SupportSessionList({ sessions, busy, onEnd }: SupportSessionListProps) {
  if (sessions.length === 0) {
    return <p>No support sessions are open.</p>;
  }

  return (
    <ul className="divide-border flex flex-col divide-y">
      {sessions.map((session) => (
        <li key={session.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
          <div className="min-w-0">
            <p className="font-medium">
              {session.adminName}
              {session.isYours ? ' (you)' : ''} in {session.tenantName}
            </p>
            <p className="text-sm break-words">{session.reason}</p>
            <p className="text-muted-foreground text-sm">
              Started {time.format(new Date(String(session.startedAt)))}, ends by{' '}
              {time.format(new Date(String(session.expiresAt)))}
            </p>
          </div>
          <Button
            variant="secondary"
            disabled={busy}
            focusableWhenDisabled
            aria-label={`End session: ${session.adminName} in ${session.tenantName}`}
            onClick={() => onEnd(session)}
          >
            End session
          </Button>
        </li>
      ))}
    </ul>
  );
}
