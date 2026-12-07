import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createRef } from 'react';
import { expect, test, vi } from 'vitest';
import { Button } from './button';

test('renders a native button that does not submit forms, primary by default', () => {
  render(<Button>Save</Button>);

  const button = screen.getByRole('button', { name: 'Save' });
  expect(button.tagName).toBe('BUTTON');
  expect(button).toHaveAttribute('type', 'button');
  expect(button).toHaveAttribute('data-variant', 'primary');
  expect(button).toHaveClass('bg-primary');
});

test.each([
  ['secondary', 'bg-secondary'],
  ['ghost', 'hover:bg-muted'],
] as const)('the %s variant gets its own classes', (variant, expectedClass) => {
  render(<Button variant={variant}>Go</Button>);

  const button = screen.getByRole('button', { name: 'Go' });
  expect(button).toHaveAttribute('data-variant', variant);
  expect(button).toHaveClass(expectedClass);
  expect(button).not.toHaveClass('bg-primary');
});

test('works by mouse and keyboard', async () => {
  const user = userEvent.setup();
  const onClick = vi.fn();
  render(<Button onClick={onClick}>Wave</Button>);

  await user.click(screen.getByRole('button', { name: 'Wave' }));
  await user.tab();
  await user.tab({ shift: true });
  expect(screen.getByRole('button', { name: 'Wave' })).toHaveFocus();
  await user.keyboard('{Enter}');
  await user.keyboard(' ');

  expect(onClick).toHaveBeenCalledTimes(3);
});

test('a disabled button ignores clicks', async () => {
  const user = userEvent.setup();
  const onClick = vi.fn();
  render(
    <Button disabled onClick={onClick}>
      Wave
    </Button>,
  );

  await user.click(screen.getByRole('button', { name: 'Wave' }));

  expect(screen.getByRole('button', { name: 'Wave' })).toBeDisabled();
  expect(onClick).not.toHaveBeenCalled();
});

test('takes a ref as a plain prop and adds the caller’s layout classes', () => {
  const ref = createRef<HTMLButtonElement>();
  render(
    <Button ref={ref} className="w-full">
      Wave
    </Button>,
  );

  expect(ref.current).toBe(screen.getByRole('button', { name: 'Wave' }));
  expect(ref.current).toHaveClass('w-full', 'bg-primary');
});
