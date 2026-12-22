import { fireEvent, render } from '@testing-library/react';
import { expect, test } from 'vitest';
import { DishImage } from './dish-image';

test('an image shows, hidden from screen readers because the name is beside it', () => {
  const { container } = render(<DishImage url="https://media.test/burger.svg" />);

  const image = container.querySelector('img');
  expect(image).toHaveAttribute('src', 'https://media.test/burger.svg');
  expect(image).toHaveAttribute('alt', '');
  expect(container.querySelector('svg')).toBeNull();
});

test('no image, or one that fails to load, shows the placeholder', () => {
  const { container, rerender } = render(<DishImage url={null} />);
  expect(container.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');

  rerender(<DishImage url="https://media.test/gone.webp" />);
  fireEvent.error(container.querySelector('img')!);
  expect(container.querySelector('img')).toBeNull();
  expect(container.querySelector('svg')).not.toBeNull();

  rerender(<DishImage url="https://media.test/burger.svg" />);
  expect(container.querySelector('img')).toHaveAttribute('src', 'https://media.test/burger.svg');
});
