import { useLocation } from '@tanstack/react-router';
import { useState } from 'react';

/** The token of an emailed link. It is in the fragment, which browsers never send, and is kept when the address changes. */
export function useLinkToken(): string {
  const { hash } = useLocation();
  const [token] = useState(() => new URLSearchParams(hash).get('token') ?? '');
  return token;
}
