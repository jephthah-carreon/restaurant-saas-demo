import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Button } from '@demo/ui/button';
import { useState } from 'react';
import { backoffice } from '../../shared/api';
import { askForPasskey, passkeysSupported } from '../../shared/passkey';

/** Signs in with a passkey, which needs no password and no code; absent in a browser without passkeys. */
export function PasskeyButton({
  onStart,
  onDone,
  onProblem,
}: {
  onStart: () => void;
  onDone: () => void;
  onProblem: (problem: string) => void;
}) {
  const [asking, setAsking] = useState(false);
  if (!passkeysSupported()) {
    return null;
  }

  async function start() {
    setAsking(true);
    onStart();
    const problem = await signIn().catch(() => unreachableMessage);
    setAsking(false);
    if (problem === undefined) {
      onDone();
    } else {
      onProblem(problem);
    }
  }

  return (
    <Button
      variant="secondary"
      disabled={asking}
      focusableWhenDisabled
      onClick={() => void start()}
    >
      {asking ? 'Waiting for your passkey…' : 'Sign in with a passkey'}
    </Button>
  );
}

/** What went wrong, or `undefined` once signed in. */
async function signIn(): Promise<string | undefined> {
  const options = await backoffice.POST('/api/auth/passkey/options');
  if (!options.response.ok) {
    return problemMessage(options.response, options.error, "Couldn't sign in. Try again.");
  }

  const credential = await askForPasskey(options.data);
  if (credential === null) {
    return "The passkey wasn't used. Try again, or sign in another way.";
  }

  const { error, response } = await backoffice.POST('/api/auth/passkey/sign-in', {
    body: { credential },
  });
  if (response.ok) {
    return undefined;
  }

  return response.status === 401
    ? "This passkey doesn't open an account at this restaurant."
    : problemMessage(response, error, "Couldn't sign in. Try again.");
}
