import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useState, type FormEvent } from 'react';
import { backoffice } from '../../shared/api';
import { createPasskey, passkeysSupported } from '../../shared/passkey';
import { useMfaWrite } from './mfa-query';

/** Adds a passkey from this device, or says that this browser can't make one. */
export function PasskeySetup({ onAdded }: { onAdded: (recoveryCodes: string[]) => void }) {
  const [name, setName] = useState('');
  const [adding, setAdding] = useState(false);
  const { run, message, setMessage } = useMfaWrite();
  if (!passkeysSupported()) {
    return <p>This browser can't use passkeys.</p>;
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (adding) {
      return;
    }

    setAdding(true);
    try {
      await add();
    } finally {
      setAdding(false);
    }
  }

  async function add() {
    const fallback = "Couldn't add the passkey. Try again.";
    const options = await run(() => backoffice.POST('/api/auth/mfa/passkeys/options'), fallback);
    if (!options) {
      return;
    }

    const created = await createPasskey(options.data);
    if ('problem' in created) {
      setMessage(created.problem);
      return;
    }

    const added = await run(
      () =>
        backoffice.POST('/api/auth/mfa/passkeys', {
          body: { credential: created.credential, name: name.trim() || null },
        }),
      fallback,
    );
    if (added?.data) {
      setName('');
      onAdded(added.data.recoveryCodes);
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="flex flex-col gap-3">
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <Field.Root>
        <Field.Label>Passkey name</Field.Label>
        <Field.Control
          value={name}
          maxLength={64}
          onChange={(event) => setName(event.target.value)}
        />
        <Field.Hint>Such as "Work laptop", so you can tell your passkeys apart.</Field.Hint>
      </Field.Root>
      <Button
        type="submit"
        variant="secondary"
        disabled={adding}
        focusableWhenDisabled
        className="self-start"
      >
        {adding ? 'Waiting for your passkey…' : 'Add a passkey'}
      </Button>
    </form>
  );
}
