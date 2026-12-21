import { render, screen } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { Can, PermissionsProvider } from './permissions';

function auditLog(permissions: string[]) {
  return (
    <PermissionsProvider permissions={permissions}>
      <Can permission="audit.read" fallback="No access">
        Audit log
      </Can>
    </PermissionsProvider>
  );
}

test('Can shows its children to a holder and the fallback to anyone else', () => {
  const { rerender } = render(auditLog(['audit.read']));
  expect(screen.getByText('Audit log')).toBeVisible();

  rerender(auditLog(['audit.read.more']));
  expect(screen.queryByText('Audit log')).not.toBeInTheDocument();
  expect(screen.getByText('No access')).toBeVisible();
});

test('Can outside a provider is a mistake in the app, not a missing permission', () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  expect(() => render(<Can permission="audit.read">Audit log</Can>)).toThrow(/PermissionsProvider/);
  vi.restoreAllMocks();
});
