import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { browser } from '../../shared/browser';
import type { Me } from '../../shared/session';
import { useSession } from '../../shared/session-provider';
import { signOut } from '../../shared/sign-out';

type Support = NonNullable<Me['support']>;

/** In a support session (D1.2k): who is here, whether they can change things, the time left, and the way out. */
export function SupportBanner() {
  const { me } = useSession();
  return me.support ? <SupportSessionBanner support={me.support} /> : null;
}

function SupportSessionBanner({ support }: { support: Support }) {
  const minutesLeft = useMinutesLeft(String(support.endsAt));
  const Tone = support.readOnly ? Banner.Warning : Banner.Danger;

  // Only the short sentence is a live region, so the countdown isn't announced every minute.
  return (
    <div className="flex flex-col gap-2">
      <Tone>
        {support.readOnly
          ? `Support session: ${support.adminName} can look but not change anything.`
          : `Support session: ${support.adminName} can make changes.`}
      </Tone>
      <div className="flex flex-wrap items-center gap-3 text-sm">
        <span>
          {minutesLeft > 0
            ? `${minutesLeft} ${minutesLeft === 1 ? 'minute' : 'minutes'} left; it also ends after 15 minutes without use.`
            : 'It has reached its 60-minute limit.'}
        </span>
        {support.readOnly && minutesLeft > 0 ? (
          <a
            href={`${support.adminUrl}&ask=allow`}
            target="_blank"
            rel="noopener noreferrer"
            className="underline"
          >
            Allow changes
          </a>
        ) : null}
        <EndSessionButton adminUrl={support.adminUrl} />
      </div>
    </div>
  );
}

function EndSessionButton({ adminUrl }: { adminUrl: string }) {
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  const end = async () => {
    setBusy(true);
    setFailed(false);
    // The admin app closes the session; signing out first removes this browser's support cookie.
    if (await signOut(queryClient)) {
      browser.leave(`${adminUrl}&ask=end`);
    } else {
      setFailed(true);
      setBusy(false);
    }
  };

  return (
    <>
      <Button variant="secondary" disabled={busy} focusableWhenDisabled onClick={() => void end()}>
        End session
      </Button>
      {failed ? <span role="alert">Couldn't end the session here. Try again.</span> : null}
    </>
  );
}

function useMinutesLeft(endsAt: string) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 15_000);
    return () => clearInterval(timer);
  }, []);
  return Math.max(0, Math.ceil((new Date(endsAt).getTime() - now) / 60_000));
}
