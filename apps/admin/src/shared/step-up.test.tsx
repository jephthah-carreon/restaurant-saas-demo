import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useEffect, useState, type ReactNode } from 'react';
import { afterEach, expect, test, vi } from 'vitest';
import { problem, serve } from '../test/serve';
import { platform } from './api';
import { platformSessionKey } from './session';
import { StepUpProvider, useStepUp } from './step-up';

afterEach(() => vi.unstubAllGlobals());

function Harness() {
  const stepUp = useStepUp();
  const [outcome, setOutcome] = useState('');
  return (
    <>
      <button
        type="button"
        onClick={() =>
          void stepUp(() => platform.POST('/api/platform/auth/sign-out')).then(({ response }) =>
            setOutcome(String(response.status)),
          )
        }
      >
        Write
      </button>
      <output>{outcome}</output>
    </>
  );
}

function TwoWrites() {
  const stepUp = useStepUp();
  const [outcome, setOutcome] = useState('');
  const write = () => stepUp(() => platform.POST('/api/platform/auth/sign-out'));
  return (
    <>
      <button
        type="button"
        onClick={() =>
          void Promise.all([write(), write()]).then((results) =>
            setOutcome(results.map(({ response }) => response.status).join(',')),
          )
        }
      >
        Write twice
      </button>
      <output>{outcome}</output>
    </>
  );
}

function renderInProviders(children: ReactNode) {
  const queryClient = new QueryClient();
  render(
    <QueryClientProvider client={queryClient}>
      <StepUpProvider>{children}</StepUpProvider>
    </QueryClientProvider>,
  );
  return queryClient;
}

const renderHarness = () => renderInProviders(<Harness />);

const stepUpRequired = () => problem(403, 'auth.step_up_required');

test('a write that needs a fresh MFA check asks for a code, then is sent once more', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'POST /api/platform/auth/sign-out': [stepUpRequired(), new Response(null, { status: 204 })],
    'POST /api/platform/auth/step-up': [
      problem(400, 'mfa.code_invalid', { detail: 'The code is incorrect or has expired.' }),
      new Response(null, { status: 204 }),
    ],
  });
  renderHarness();

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.type(await screen.findByLabelText('Code'), '000000');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'The code is incorrect or has expired.',
  );

  await user.clear(screen.getByLabelText('Code'));
  await user.type(screen.getByLabelText('Code'), '123456');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('204'));
  expect(sent.map((request) => request.path)).toEqual([
    '/api/platform/auth/sign-out',
    '/api/platform/auth/step-up',
    '/api/platform/auth/step-up',
    '/api/platform/auth/sign-out',
  ]);
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('cancelling returns the refusal and sends nothing more', async () => {
  const user = userEvent.setup();
  const sent = serve({ 'POST /api/platform/auth/sign-out': stepUpRequired() });
  renderHarness();

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.click(await screen.findByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('403'));
  expect(sent).toHaveLength(1);
});

test('other refusals pass straight through', async () => {
  const user = userEvent.setup();
  serve({ 'POST /api/platform/auth/sign-out': problem(403, 'permission.denied') });
  renderHarness();

  await user.click(screen.getByRole('button', { name: 'Write' }));

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('403'));
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('two writes refused at once share one prompt and both finish', async () => {
  const user = userEvent.setup();
  serve({
    'POST /api/platform/auth/sign-out': [
      stepUpRequired(),
      stepUpRequired(),
      new Response(null, { status: 204 }),
    ],
    'POST /api/platform/auth/step-up': new Response(null, { status: 204 }),
  });
  renderInProviders(<TwoWrites />);

  await user.click(screen.getByRole('button', { name: 'Write twice' }));
  expect(await screen.findAllByRole('dialog')).toHaveLength(1);
  await user.type(screen.getByLabelText('Code'), '123456');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));

  await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('204,204'));
});

test('a lost connection while confirming says so', async () => {
  const user = userEvent.setup();
  serve({
    'POST /api/platform/auth/sign-out': stepUpRequired(),
    'POST /api/platform/auth/step-up': () => {
      throw new TypeError('Failed to fetch');
    },
  });
  renderHarness();

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.type(await screen.findByLabelText('Code'), '123456');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));

  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't reach the server.");
});

test('a session that ended meanwhile closes the prompt and is forgotten', async () => {
  const user = userEvent.setup();
  serve({
    'POST /api/platform/auth/sign-out': stepUpRequired(),
    'POST /api/platform/auth/step-up': new Response(null, { status: 401 }),
  });
  const queryClient = renderHarness();
  queryClient.setQueryData(platformSessionKey, { displayName: 'Blake' });

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.type(await screen.findByLabelText('Code'), '123456');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(screen.getByRole('status')).toHaveTextContent('403');
  expect(queryClient.getQueryData(platformSessionKey)).toBeNull();
});

const trigger = { remove: () => {} };

function WriteFromAClosedDialog() {
  const stepUp = useStepUp();
  const [shown, setShown] = useState(true);
  useEffect(() => {
    trigger.remove = () => setShown(false);
  }, []);
  return (
    <main>
      <h1>Tenant</h1>
      {shown ? (
        <button
          type="button"
          onClick={() => void stepUp(() => platform.POST('/api/platform/auth/sign-out'))}
        >
          Suspend
        </button>
      ) : null}
    </main>
  );
}

test('cancelling a prompt whose write came from a closed dialog puts focus on the page heading', async () => {
  const user = userEvent.setup();
  serve({ 'POST /api/platform/auth/sign-out': stepUpRequired() });
  renderInProviders(<WriteFromAClosedDialog />);

  await user.click(screen.getByRole('button', { name: 'Suspend' }));
  const cancel = await screen.findByRole('button', { name: 'Cancel' });
  act(() => trigger.remove());
  await user.click(cancel);

  await waitFor(() => expect(screen.getByRole('heading', { name: 'Tenant' })).toHaveFocus());
});

test('cancelling a prompt whose button is still there puts focus back on that button', async () => {
  const user = userEvent.setup();
  serve({ 'POST /api/platform/auth/sign-out': stepUpRequired() });
  renderInProviders(
    <main>
      <h1>Tenant</h1>
      <Harness />
    </main>,
  );

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.click(await screen.findByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.getByRole('button', { name: 'Write' })).toHaveFocus());
});

test('a recovery code works when the authenticator app is out of reach', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'POST /api/platform/auth/sign-out': [stepUpRequired(), new Response(null, { status: 204 })],
    'POST /api/platform/auth/step-up': new Response(null, { status: 204 }),
  });
  renderHarness();

  await user.click(screen.getByRole('button', { name: 'Write' }));
  await user.type(await screen.findByLabelText('Code'), '1234567');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));
  expect(await screen.findByText('Enter the 6 digits the app shows.')).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Use a recovery code' }));
  await user.type(screen.getByLabelText('Recovery code'), 'aaaa-bbbb');
  await user.click(screen.getByRole('button', { name: 'Confirm' }));

  expect(await screen.findByText('204')).toBeInTheDocument();
  expect(sent.filter(({ path }) => path.endsWith('/step-up')).map(({ body }) => body)).toEqual([
    { recoveryCode: 'aaaa-bbbb' },
  ]);
});
