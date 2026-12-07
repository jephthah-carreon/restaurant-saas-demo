import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { App } from './App';
import { createAppRouter } from './router';

test('the hello page under /manage/ names the app and the host it is served on', async () => {
  const queryClient = new QueryClient();
  const history = createMemoryHistory({ initialEntries: ['/manage/'] });

  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);

  expect(await screen.findByRole('heading', { level: 1, name: 'Back office' })).toBeVisible();
  expect(screen.getByText(`Hello from ${window.location.host}`)).toBeVisible();
});
