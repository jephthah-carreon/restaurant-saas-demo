/** Leaving the app for another site, in one place so tests can watch it. */
export const browser = {
  leave(url: string) {
    window.location.assign(url);
  },
};
