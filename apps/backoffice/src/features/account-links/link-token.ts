import { useLocation } from '@tanstack/react-router';
import { useState } from 'react';

/**
 * The token of an emailed link. It is in the fragment, which browsers never send. It is kept when the address loses it,
 * and a newer link opened in the same tab replaces it.
 */
export function useLinkToken(): string {
  const { hash } = useLocation();
  const inAddress = new URLSearchParams(hash).get('token') ?? '';
  const [token, setToken] = useState(inAddress);
  if (inAddress !== '' && inAddress !== token) {
    setToken(inAddress);
  }

  return inAddress || token;
}
