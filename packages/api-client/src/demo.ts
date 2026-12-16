/**
 * Where a demo sign-in may send the visitor next (D7.2 (2)): a path on this host only. Anything else, such as another
 * host (`https://…`, `//…`) or a backslash trick, gets the fallback.
 */
export function safeNextPath(next: unknown, fallback: string): string {
  const onThisHost =
    typeof next === 'string' &&
    next.startsWith('/') &&
    !next.startsWith('//') &&
    !next.includes('\\') &&
    // eslint-disable-next-line no-control-regex
    !/[\u0000-\u001f]/.test(next);
  return onThisHost ? next : fallback;
}
