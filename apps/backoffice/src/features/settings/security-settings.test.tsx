import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const me = { 'GET /api/backoffice/me': Response.json(owner) };
const path = '/api/backoffice/settings/security';
const settings = { requireStaffMfa: false, canChange: true, readOnlyReason: null };
const box = () => screen.findByRole('checkbox', { name: /Require a second sign-in step/ });

test('the Owner turns the requirement on; a failed save keeps the choice', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: Response.json(settings),
    [`PUT ${path}`]: [
      problem(409, 'conflict', { detail: 'The settings changed while saving this. Try again.' }),
      Response.json({ ...settings, requireStaffMfa: true }),
    ],
  });
  open('/manage/settings/security');
  const checkbox = await box();
  expect(checkbox).not.toBeChecked();

  await user.click(checkbox);
  await user.click(screen.getByRole('button', { name: 'Save changes' }));
  expect(await screen.findByRole('alert')).toHaveTextContent('The settings changed');
  expect(checkbox).toBeChecked();
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  expect(await screen.findByText('Changes saved.')).toBeVisible();
  expect(checkbox).toBeChecked();
  expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toEqual([
    { requireStaffMfa: true },
    { requireStaffMfa: true },
  ]);
  const trail = within(screen.getByRole('navigation', { name: 'Breadcrumb' }));
  expect(trail.getByText('Security')).toHaveAttribute('aria-current', 'page');
});

test('someone who can’t change it sees the value and why', async () => {
  serve({
    ...me,
    [`GET ${path}`]: Response.json({
      requireStaffMfa: true,
      canChange: false,
      readOnlyReason: "Your role can't change security settings.",
    }),
  });
  open('/manage/settings/security');

  expect(await box()).toBeDisabled();
  expect(await box()).toBeChecked();
  expect(screen.getByText("Your role can't change security settings.")).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
});

test('opening the page after the session ended goes to sign-in', async () => {
  serve({ ...me, [`GET ${path}`]: signedOutReply() });
  const user = userEvent.setup();
  const { history } = open('/manage/');
  await user.click(await screen.findByRole('link', { name: 'Security' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(await screen.findByLabelText('Email')).toBeVisible();
});
