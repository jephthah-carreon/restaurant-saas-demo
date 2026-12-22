import type { Page } from '@playwright/test';

/** Collects console errors, uncaught exceptions and failed responses from the moment it is called. */
export function trackConsoleErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on('console', (message) => {
    if (message.type() === 'error') {
      errors.push(message.text());
    }
  });
  page.on('pageerror', (error) => errors.push(error.message));
  page.on('response', (response) => {
    if (response.status() >= 400) {
      errors.push(`${response.status()} ${response.url()}`);
    }
  });
  return errors;
}

/**
 * Drops the one refusal a signed-out page expects: its session check answered 401 (the response, and the browser's
 * own log line for it). Any other 401, or a 401 to another path, stays an error.
 */
export function withoutSignedOutCheck(errors: string[], sessionPath: string): string[] {
  return errors.filter(
    (error) =>
      !(error.startsWith('401 https://') && new URL(error.slice(4)).pathname === sessionPath) &&
      !error.startsWith('Failed to load resource: the server responded with a status of 401'),
  );
}
