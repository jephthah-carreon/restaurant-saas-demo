export function passkeysSupported() {
  return (
    typeof PublicKeyCredential !== 'undefined' &&
    'parseRequestOptionsFromJSON' in PublicKeyCredential
  );
}

/** Asks the browser for a passkey; `null` when it gave none, such as when the person closed the prompt. */
export async function askForPasskey(options: unknown): Promise<unknown> {
  try {
    const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(
      options as PublicKeyCredentialRequestOptionsJSON,
    );
    const credential = await navigator.credentials.get({ publicKey });
    return credential === null ? null : (credential as PublicKeyCredential).toJSON();
  } catch {
    return null;
  }
}

/** Asks the browser to make a passkey, or says why there is none. */
export async function createPasskey(
  options: unknown,
): Promise<{ credential: unknown } | { problem: string }> {
  try {
    const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(
      options as PublicKeyCredentialCreationOptionsJSON,
    );
    const credential = await navigator.credentials.create({ publicKey });
    if (credential) {
      return { credential: (credential as PublicKeyCredential).toJSON() };
    }
  } catch (error) {
    if (error instanceof DOMException && error.name === 'InvalidStateError') {
      return { problem: 'This device already has a passkey for your account.' };
    }
  }

  return { problem: "The passkey wasn't added. Try again." };
}
