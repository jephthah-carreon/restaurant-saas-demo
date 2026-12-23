/** The server ends a customer's connection after this long without a question, to free its place (D11.1 (7)). */
const idleAfter = 15 * 60_000;

let lastUsed = Date.now();
const waiting = new Set<() => void>();

function noteUse() {
  lastUsed = Date.now();
  waiting.forEach((resume) => resume());
  waiting.clear();
}

for (const event of ['pointerdown', 'keydown', 'scroll', 'focus']) {
  window.addEventListener(event, noteUse, { capture: true, passive: true });
}

document.addEventListener('visibilitychange', () => {
  if (document.visibilityState === 'visible') {
    noteUse();
  }
});

/** Resolves once somebody uses the page: at once when they just did, or when it is stopped. */
export function whenUsed(stopped: AbortSignal): Promise<void> {
  if (Date.now() - lastUsed < idleAfter) {
    return Promise.resolve();
  }

  return new Promise((resolve) => {
    waiting.add(resolve);
    stopped.addEventListener(
      'abort',
      () => {
        waiting.delete(resolve);
        resolve();
      },
      { once: true },
    );
  });
}
