import { PermissionsProvider } from '@demo/ui/permissions';
import { createContext, use, useState, type ReactNode } from 'react';
import type { Me } from './session';

const storeChoiceKey = 'backoffice.store';

interface SessionContextValue {
  me: Me;
  /** The store the user is looking at, or `null` for all of theirs. */
  storeId: string | null;
  chooseStore: (storeId: string | null) => void;
}

const SessionContext = createContext<SessionContextValue | null>(null);

/** Gives the signed-in screens who the user is, what they may do and which store they are looking at. */
export function SessionProvider({ me, children }: { me: Me; children: ReactNode }) {
  const [choice, setChoice] = useState(readChoice);

  function chooseStore(storeId: string | null) {
    setChoice(storeId);
    saveChoice(storeId);
  }

  const stores = me.stores.open;
  const only = stores.length === 1 ? stores[0] : undefined;
  // Kept, so that a second store opening doesn't take away the page the member is on.
  if (only && choice !== only.id) {
    setChoice(only.id);
  }

  const storeId = (only ?? stores.find((store) => store.id === choice))?.id ?? null;

  return (
    <SessionContext value={{ me, storeId, chooseStore }}>
      <PermissionsProvider permissions={me.permissions}>{children}</PermissionsProvider>
    </SessionContext>
  );
}

export function useSession() {
  const session = use(SessionContext);
  if (!session) {
    throw new Error('useSession must be inside SessionProvider.');
  }

  return session;
}

// The browser can block storage; the choice then lasts until the page is reloaded.
function readChoice() {
  try {
    return localStorage.getItem(storeChoiceKey);
  } catch {
    return null;
  }
}

function saveChoice(storeId: string | null) {
  try {
    if (storeId === null) {
      localStorage.removeItem(storeChoiceKey);
    } else {
      localStorage.setItem(storeChoiceKey, storeId);
    }
  } catch {
    return;
  }
}
