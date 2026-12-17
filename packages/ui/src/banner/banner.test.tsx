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
