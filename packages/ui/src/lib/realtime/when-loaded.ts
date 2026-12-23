/**
 * Starts something whose code is loaded first, and returns what stops it, before or after it started. A page works
 * without live changes, so code that can't be loaded is no error.
 */
export function whenLoaded(start: () => Promise<() => void>): () => void {
  let stopped = false;
  let stop = () => {};
  start().then(
    (started) => {
      if (stopped) {
        started();
      } else {
        stop = started;
      }
    },
    () => {},
  );
  return () => {
    stopped = true;
    stop();
  };
}
