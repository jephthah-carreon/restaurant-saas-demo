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

test('a select is labelled, marked invalid and described like a control', () => {
  render(
    <Field.Root error="Choose a market.">
      <Field.Label>Market</Field.Label>
      <Field.Select defaultValue="US">
        <option value="US">US</option>
        <option value="AU">AU</option>
      </Field.Select>
      <Field.Hint>Sets how tax is shown.</Field.Hint>
      <Field.Error />
    </Field.Root>,
  );

  const select = screen.getByRole('combobox', { name: 'Market' });
  expect(select).toHaveValue('US');
  expect(select).toHaveAttribute('aria-invalid', 'true');
  expect(select).toHaveAccessibleDescription('Sets how tax is shown. Choose a market.');
});

test('a text area is labelled, marked invalid and described like a control', () => {
  render(
    <Field.Root error="Too long.">
      <Field.Label>Description</Field.Label>
      <Field.Textarea rows={3} />
      <Field.Error />
    </Field.Root>,
  );

  const area = screen.getByRole('textbox', { name: 'Description' });
  expect(area.tagName).toBe('TEXTAREA');
  expect(area).toHaveAttribute('aria-invalid', 'true');
  expect(area).toHaveAccessibleDescription('Too long.');
});
