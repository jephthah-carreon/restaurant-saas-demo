import { render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { Field } from './field';

test('the label names the control', () => {
  render(
    <Field.Root>
      <Field.Label>Email</Field.Label>
      <Field.Control type="email" name="email" />
    </Field.Root>,
  );

  const input = screen.getByRole('textbox', { name: 'Email' });
  expect(input).toHaveAttribute('name', 'email');
  expect(input).not.toHaveAttribute('aria-invalid');
  expect(input).not.toHaveAttribute('aria-describedby');
});

test('an error marks the control invalid and is read with it', () => {
  render(
    <Field.Root error="Enter an email address.">
      <Field.Label>Email</Field.Label>
      <Field.Control type="email" />
      <Field.Error />
    </Field.Root>,
  );

  const input = screen.getByRole('textbox', { name: 'Email' });
  expect(input).toHaveAttribute('aria-invalid', 'true');
  expect(input).toHaveAccessibleDescription('Enter an email address.');
});

test('without an error the error slot renders nothing', () => {
  const { container } = render(
    <Field.Root>
      <Field.Label>Email</Field.Label>
      <Field.Control />
      <Field.Error />
    </Field.Root>,
  );

  expect(container.querySelector('[data-field-error]')).toBeNull();
});

test('a hint describes the control too', () => {
  render(
    <Field.Root error="Too short.">
      <Field.Label>Code</Field.Label>
      <Field.Control />
      <Field.Hint>Six digits from your app.</Field.Hint>
      <Field.Error />
    </Field.Root>,
  );

  expect(screen.getByRole('textbox', { name: 'Code' })).toHaveAccessibleDescription(
    'Six digits from your app. Too short.',
  );
});
