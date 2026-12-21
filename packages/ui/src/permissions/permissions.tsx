import { createContext, use, useMemo, type ReactNode } from 'react';

const PermissionsContext = createContext<ReadonlySet<string> | null>(null);

/** Supplies the signed-in person's permission keys; each app decides where they come from. */
export function PermissionsProvider({
  permissions,
  children,
}: {
  permissions: readonly string[];
  children: ReactNode;
}) {
  const held = useMemo(() => new Set(permissions), [permissions]);
  return <PermissionsContext value={held}>{children}</PermissionsContext>;
}

/** Shows its children only to someone holding the permission. Convenience only: the API decides every request. */
export function Can({
  permission,
  fallback = null,
  children,
}: {
  permission: string;
  fallback?: ReactNode;
  children: ReactNode;
}) {
  const held = use(PermissionsContext);
  if (!held) {
    throw new Error('Can must be inside PermissionsProvider.');
  }

  return held.has(permission) ? children : fallback;
}
