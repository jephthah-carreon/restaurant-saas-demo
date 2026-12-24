import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach } from 'vitest';

// jsdom has no scrolling; the router's scroll restoration calls it on every navigation.
window.scrollTo = () => {};

afterEach(cleanup);

// The first render of a test file is slow on a busy machine.
configure({ asyncUtilTimeout: 10_000 });
