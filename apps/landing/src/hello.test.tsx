import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { App } from './App';
import { createAppRouter } from './router';

function renderLanding() {
  const queryClient = new QueryClient();
  const history = createMemoryHistory({ initialEntries: [import.meta.env.BASE_URL] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
}

test('the hello page names the app and the host it is served on', async () => {
  renderLanding();

  expect(await screen.findByRole('heading', { level: 1, name: 'Landing' })).toBeVisible();
  expect(screen.getByText(`Hello from ${window.location.host}`)).toBeVisible();
});

test('the shared button counts waves', async () => {
  const user = userEvent.setup();
  renderLanding();

  const wave = await screen.findByRole('button', { name: 'Wave back' });
  expect(screen.getByRole('status')).toBeEmptyDOMElement();

  await user.click(wave);
  expect(screen.getByRole('status')).toHaveTextContent('Waved 1 time');

  await user.click(wave);
  expect(screen.getByRole('status')).toHaveTextContent('Waved 2 times');
});
