import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router';
import { render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { owner, problem } from '../test/serve';
import { read, SessionEndedError } from './api';
import { RouteError } from './route-error';
import { requirePermission } from './session';

beforeEach(() => vi.spyOn(console, 'error').mockImplementation(() => {}));
afterEach(() => vi.restoreAllMocks());

/** A one-page app whose page needs `permission` and loads its data with `load`. */
function openPage(permission: string, load: () => unknown = () => null) {
  const queryClient = new QueryClient();
  const root = createRootRoute({
    beforeLoad: () => ({ me: owner, queryClient }),
  });
  const page = createRoute({
    getParentRoute: () => root,
    path: '/',
    beforeLoad: requirePermission(permission),
    loader: load,
    component: () => <h1>Audit log</h1>,
  });
  const router = createRouter({
    routeTree: root.addChildren([page]),
    history: createMemoryHistory(),
    defaultErrorComponent: RouteError,
  });
  render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router as never} />
    </QueryClientProvider>,
  );
}

const refuse = (response: Response) => async () =>
  read<object>({ response, error: await response.clone().json() });

test('a page opens for a role with its permission', async () => {
  openPage('audit.read');

  expect(await screen.findByRole('heading', { name: 'Audit log' })).toBeVisible();
});

test('without the permission the page names it and loads nothing', async () => {
  const load = vi.fn();
  openPage('menus.write', load);

  expect(
    await screen.findByRole('heading', { name: "You don't have access to this page" }),
  ).toBeVisible();
  expect(screen.getByText('menus.write')).toBeVisible();
  expect(load).not.toHaveBeenCalled();
});

test('a refusal by the API shows the same page', async () => {
  openPage('audit.read', refuse(problem(403, 'permission.denied', { permission: 'audit.read' })));

  expect(
    await screen.findByRole('heading', { name: "You don't have access to this page" }),
  ).toBeVisible();
  expect(screen.getByText('audit.read')).toBeVisible();
});

test('a record the API can’t find shows the not-found page', async () => {
  openPage('audit.read', refuse(problem(404, 'resource.not_found')));

  expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
});

test('a read answered 401 is an ended session, whatever its body', () => {
  expect(() => read({ response: new Response(null, { status: 401 }) })).toThrow(SessionEndedError);
});
