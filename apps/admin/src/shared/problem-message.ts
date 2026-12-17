export const unreachableMessage = "Couldn't reach the server. Check your connection and try again.";

/** The sentence to show for a refused request: wait on 429, else the server's own detail, else `fallback`. */
export function problemMessage(response: Response, body: unknown, fallback: string): string {
  if (response.status === 429) {
    return 'Too many attempts. Try again in a minute.';
  }

  if (
    typeof body === 'object' &&
    body !== null &&
    'detail' in body &&
    typeof body.detail === 'string'
  ) {
    return body.detail;
  }

  return fallback;
}
