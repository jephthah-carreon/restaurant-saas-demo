import { Banner } from '@demo/ui/banner';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { shortDate } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { AuthenticatorSetup } from './authenticator-setup';
import { mfaQuery, useMfaWrite, type MfaStatus } from './mfa-query';
import { PasskeySetup } from './passkey-setup';
import { RecoveryCodes } from './recovery-codes';

/** The signed-in person's second sign-in steps. */
export function MfaSection() {
  const { me } = useSession();
  const { data: mfa } = useSuspenseQuery(mfaQuery());
  return (
    <section aria-labelledby="mfa-heading" className="flex flex-col gap-4">
      <h2 id="mfa-heading" className="text-lg font-semibold">
        Second sign-in step
      </h2>
      {me.demo ? <ReadOnlyMethods mfa={mfa} /> : <Methods mfa={mfa} />}
    </section>
  );
}

function ReadOnlyMethods({ mfa }: { mfa: MfaStatus }) {
  return (
    <>
      <Banner.Info>Demo accounts are shared, so their second step can't be changed.</Banner.Info>
      <p>The authenticator app is {mfa.authenticator ? 'on' : 'off'}.</p>
      <p>
        {mfa.passkeys.length === 0
          ? 'No passkeys.'
          : `Passkeys: ${mfa.passkeys.map(({ name }) => name).join(', ')}.`}
      </p>
    </>
  );
}

const alreadyOn = 'An authenticator app is already on. Turn it off before setting up another one.';

function Methods({ mfa }: { mfa: MfaStatus }) {
  const queryClient = useQueryClient();
  const { run, busy, message } = useMfaWrite();
  const [toSave, setToSave] = useState<{ codes: string[]; done: string }>();
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');
  // The setup form shows its own refusals, but goes away with them when an app turns out to be on.
  const [setupRefused, setSetupRefused] = useState(false);
  const refusal = message ?? (mfa.authenticator && setupRefused ? alreadyOn : undefined);
  const refusalRef = useRef<HTMLDivElement>(null);
  const isOn = mfa.authenticator || mfa.passkeys.length > 0;

  useEffect(() => {
    // Reading the methods again can remove the button that was just used, and focus with it.
    if (refusal && document.activeElement === document.body) {
      refusalRef.current?.focus();
    }
  }, [mfa, refusal]);

  function announce(done: string) {
    setAnnouncement(done);
    status.current?.focus();
  }

  async function changed(done: string) {
    setSetupRefused(false);
    announce(done);
    await queryClient.invalidateQueries({ queryKey: mfaQuery().queryKey });
  }

  /** Says what happened once any new recovery codes are saved. */
  async function added(codes: string[], done: string) {
    if (codes.length > 0) {
      setToSave({ codes, done });
    }

    await changed(codes.length > 0 ? '' : done);
  }

  async function turnOffAuthenticator() {
    const off = await run(
      () => backoffice.DELETE('/api/auth/mfa/authenticator'),
      "Couldn't turn the authenticator app off. Try again.",
    );
    if (off) {
      await changed('The authenticator app is off.');
    }
  }

  async function removePasskey({ id, name }: MfaStatus['passkeys'][number]) {
    const removed = await run(
      () => backoffice.DELETE('/api/auth/mfa/passkeys/{id}', { params: { path: { id } } }),
      "Couldn't remove the passkey. Try again.",
    );
    if (removed) {
      await changed(`Removed ${name}.`);
    }
  }

  async function replaceCodes() {
    const replaced = await run(
      () => backoffice.POST('/api/auth/mfa/recovery-codes'),
      "Couldn't get new recovery codes. Try again.",
    );
    if (replaced?.data) {
      await added(replaced.data.recoveryCodes, 'You have new recovery codes.');
    }
  }

  const statusLine = (
    <p ref={status} tabIndex={-1} role="status" className="outline-none">
      {announcement}
    </p>
  );

  if (toSave) {
    return (
      <>
        {statusLine}
        <RecoveryCodes
          codes={toSave.codes}
          onSaved={() => {
            setToSave(undefined);
            announce(toSave.done);
          }}
        />
      </>
    );
  }

  return (
    <>
      {statusLine}
      <p>
        {isOn
          ? 'You are asked for one of these after your password.'
          : 'Your account is protected by your password only.'}
        {mfa.requiredByTenant ? ' This restaurant requires a second step.' : ''}
      </p>
      {refusal ? (
        <div ref={refusalRef} tabIndex={-1} className="outline-none">
          <Banner.Danger>{refusal}</Banner.Danger>
        </div>
      ) : null}
      <h3 className="font-medium">Authenticator app</h3>
      {mfa.authenticator ? (
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p>On</p>
          <ConfirmButton
            title="Turn the authenticator app off?"
            description="Its codes stop working. If you have no passkey, your recovery codes stop working too. Your other devices are signed out within 5 minutes; use Sign out everywhere else to end their sessions here at once."
            onConfirm={() => void turnOffAuthenticator()}
            disabled={busy}
          >
            Turn off the authenticator app
          </ConfirmButton>
        </div>
      ) : (
        <AuthenticatorSetup
          onAdded={(codes) => void added(codes, 'The authenticator app is on.')}
          onRefused={() => setSetupRefused(true)}
        />
      )}
      <h3 className="font-medium">Passkeys</h3>
      {mfa.passkeys.length > 0 ? (
        <ul className="divide-border flex flex-col divide-y">
          {mfa.passkeys.map((passkey) => (
            <li key={passkey.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
              <p>
                {passkey.name}, added {shortDate(passkey.createdAt)}
              </p>
              <ConfirmButton
                title={`Remove ${passkey.name}?`}
                description="You can't sign in with it any more. If it is your only method, your recovery codes stop working too. Your other devices are signed out within 5 minutes; use Sign out everywhere else to end their sessions here at once."
                onConfirm={() => void removePasskey(passkey)}
                disabled={busy}
                aria-label={`Remove passkey ${passkey.name}`}
              >
                Remove
              </ConfirmButton>
            </li>
          ))}
        </ul>
      ) : null}
      <PasskeySetup onAdded={(codes) => void added(codes, 'Passkey added.')} />
      {isOn ? (
        <>
          <h3 className="font-medium">Recovery codes</h3>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p>{mfa.recoveryCodesLeft} left</p>
            <ConfirmButton
              title="Get new recovery codes?"
              description="Your old recovery codes stop working."
              onConfirm={() => void replaceCodes()}
              disabled={busy}
            >
              Get new recovery codes
            </ConfirmButton>
          </div>
        </>
      ) : null}
    </>
  );
}
