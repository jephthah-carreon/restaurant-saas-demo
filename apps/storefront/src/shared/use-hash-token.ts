import { useLocation } from '@tanstack/react-router';
import { useState } from 'react';

/**
 * What stands under `name` after the # at `path`; empty when nothing does. The address changes before the next page is
 * there, so a page that is being left keeps its token.
 */
export function useHashToken(path: string, name: string) {
  const current = useLocation({
    select: ({ pathname, hash }) =>
      pathname === path || pathname === `${path}/`
        ? (new URLSearchParams(hash).get(name) ?? '')
        : null,
  });
  const [token, setToken] = useState(current ?? '');
  if (current !== null && current !== token) {
    setToken(current);
  }

  return token;
}
