import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { Dialog } from './dialog';

test('the dialog opens from its trigger, is named by its title and closes on Escape', async () => {
  const user = userEvent.setup();
  render(
    <Dialog.Root>
      <Dialog.Trigger>Step up</Dialog.Trigger>
      <Dialog.Popup>
        <Dialog.Title>Confirm it's you</Dialog.Title>
        <Dialog.Description>Enter a code.</Dialog.Description>
        <Dialog.Close>Cancel</Dialog.Close>
      </Dialog.Popup>
    </Dialog.Root>,
  );

  await user.click(screen.getByRole('button', { name: 'Step up' }));
  expect(await screen.findByRole('dialog', { name: "Confirm it's you" })).toBeVisible();

  await user.keyboard('{Escape}');
  await expect.poll(() => screen.queryByRole('dialog')).toBeNull();
});
