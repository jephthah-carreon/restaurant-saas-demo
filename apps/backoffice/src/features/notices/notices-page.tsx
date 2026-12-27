import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { backoffice } from '../../shared/api';
import { sessionKey, signedOut } from '../../shared/session';
import { noticesQuery, type Notice } from './notices-query';

const when = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });

const endings: Record<string, string> = {
  manual: 'Ended by the platform',
  time_limit: 'Ended at its 60-minute limit',
  idle: 'Ended after 15 minutes without use',
  revoked: 'Ended by another platform admin',
};

/** The Owner's notices (D1.2j): each support session that ended here, and what it did. */
export function NoticesPage() {
  const { data: notices } = useSuspenseQuery(noticesQuery());
  const queryClient = useQueryClient();
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');
  const [message, setMessage] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const dismiss = async (notice: Notice) => {
    setBusy(true);
    setMessage(null);
    try {
      const { response, error } = await backoffice.POST('/api/backoffice/notices/{id}/read', {
        params: { path: { id: notice.id } },
      });
      if (response.status === 401) {
        queryClient.setQueryData(sessionKey, signedOut);
        return;
      }

      await queryClient.invalidateQueries({ queryKey: noticesQuery().queryKey });
      if (response.ok) {
        setAnnouncement(`Dismissed the notice about ${notice.adminName}.`);
        status.current?.focus();
      } else {
        setMessage(problemMessage(response, error, "Couldn't dismiss the notice. Try again."));
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div>
        <h1 className="text-3xl font-semibold">Notices</h1>
        <p className="text-muted-foreground mt-1">
          Each time platform staff worked in your back office, and what they did. The audit log has
          every entry.
        </p>
      </div>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {notices.length === 0 ? (
        <p>No support sessions so far.</p>
      ) : (
        <ul aria-label="Notices" className="divide-border flex flex-col divide-y">
          {notices.map((notice) => (
            <li key={notice.id} className="flex flex-col gap-2 py-4">
              <h2 className="font-medium">
                {notice.read ? '' : 'New: '}Support session by {notice.adminName}
              </h2>
              <p className="break-words">Reason: {notice.reason}</p>
              <p className="text-muted-foreground text-sm">
                {when.format(new Date(String(notice.startedAt)))} to{' '}
                {when.format(new Date(String(notice.endedAt)))}.{' '}
                {endings[notice.endedBy] ?? 'Ended'}.{' '}
                {notice.changesAllowed ? 'Changes were allowed.' : 'It could only look.'}
              </p>
              {notice.changes.length === 0 ? (
                <p className="text-sm">It recorded nothing else.</p>
              ) : (
                <ul
                  aria-label={`What ${notice.adminName}'s session did`}
                  className="list-disc pl-5 text-sm"
                >
                  {notice.changes.map((change, index) => (
                    <li key={index} className="break-words">
                      {when.format(new Date(String(change.at)))}: {change.action}
                      {change.entityType ? ` (${change.entityType} ${change.entityKey ?? ''})` : ''}
                      {change.reason ? `, reason: ${change.reason}` : ''}
                    </li>
                  ))}
                </ul>
              )}
              {notice.moreChanges ? (
                <p className="text-sm">It did more than this. The audit log has every entry.</p>
              ) : null}
              {notice.read ? null : (
                <Button
                  variant="secondary"
                  disabled={busy}
                  focusableWhenDisabled
                  className="self-start"
                  aria-label={`Dismiss the notice about ${notice.adminName}`}
                  onClick={() => void dismiss(notice)}
                >
                  Dismiss
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
