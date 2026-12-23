import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach, vi } from 'vitest';

// jsdom has no scrolling; the router's scroll restoration calls it on every navigation.
window.scrollTo = () => {};

afterEach(cleanup);

// Every signed-in page connects for live changes. A test about those says what comes in.
vi.mock('./lib/realtime/live-updates', () => ({
  watchAccess: () => () => {},
  watchOrders: () => () => {},
}));

// The first render of a test file is slow on a busy machine.
configure({ asyncUtilTimeout: 10_000 });
