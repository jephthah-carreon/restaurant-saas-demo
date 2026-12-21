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
