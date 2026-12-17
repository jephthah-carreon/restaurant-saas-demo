import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { afterEach, expect, test, vi } from 'vitest';
import { problem, serve } from '../test/serve';
import { platform } from './api';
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

function renderHarness() {
  render(
    <StepUpProvider>
      <Harness />
    </StepUpProvider>,
  );
}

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
