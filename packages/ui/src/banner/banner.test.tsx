import { render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { Banner } from './banner';

test('an info or warning banner is a polite status, a danger banner an alert', () => {
  render(
    <>
      <Banner.Info>Saved.</Banner.Info>
      <Banner.Warning>Read-only.</Banner.Warning>
      <Banner.Danger>Changes allowed.</Banner.Danger>
    </>,
  );

  expect(screen.getAllByRole('status').map((banner) => banner.textContent)).toEqual([
    'Saved.',
    'Read-only.',
  ]);
  expect(screen.getByRole('alert')).toHaveTextContent('Changes allowed.');
  expect(screen.getByText('Read-only.').closest('[data-tone]')).toHaveAttribute(
    'data-tone',
    'warning',
  );
});

test('a quiet warning looks like a warning but is not a live region', () => {
  render(<Banner.QuietWarning>Someone changed this.</Banner.QuietWarning>);

  expect(screen.queryByRole('status')).toBeNull();
  expect(screen.getByText('Someone changed this.').closest('[data-tone]')).toHaveAttribute(
    'data-tone',
    'warning',
  );
});
