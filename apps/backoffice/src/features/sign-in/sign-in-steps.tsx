import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useState } from 'react';
import { PasskeyButton } from './passkey-button';
import { PasswordStep, type PasswordOutcome } from './password-step';
import { SecondFactorStep } from './second-factor-step';

/** Every way to sign in, for the sign-in page and for a dialog that needs a fresh sign-in. */
export function SignInSteps({ onSignedIn }: { onSignedIn: () => void }) {
  const [methods, setMethods] = useState<PasswordOutcome['methods']>();
  const [passkeyProblem, setPasskeyProblem] = useState<string>();

  const clearPasskeyProblem = () => setPasskeyProblem(undefined);

  // Asking for a passkey ends a password sign-in that waits for its second step, so that starts over.
  function passkeyFailed(problem: string) {
    setPasskeyProblem(problem);
    setMethods(undefined);
  }

  return (
    <>
      {passkeyProblem ? <Banner.Danger>{passkeyProblem}</Banner.Danger> : null}
      {methods ? (
        <>
          <SecondFactorStep methods={methods} onDone={onSignedIn} />
          <Button variant="ghost" onClick={() => setMethods(undefined)}>
            Start again
          </Button>
        </>
      ) : (
        <PasswordStep
          onStart={clearPasskeyProblem}
          onDone={(outcome) => {
            if (outcome.methods) {
              setMethods(outcome.methods);
            } else {
              onSignedIn();
            }
          }}
        />
      )}
      <PasskeyButton onStart={clearPasskeyProblem} onDone={onSignedIn} onProblem={passkeyFailed} />
    </>
  );
}
