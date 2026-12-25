import { render, screen } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { SalesTrend } from './sales-trend';

vi.mock('@demo/ui/lib/charts/column-chart', () => ({
  default: () => {
    throw new Error('Failed to fetch dynamically imported module');
  },
}));

test('a chart that does not load leaves the numbers', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => undefined);
  const point = {
    start: '2026-12-24',
    hour: null,
    isPartial: true,
    netSales: { amount: 1200, currency: 'USD' },
    orders: 2,
  };

  render(<SalesTrend points={[point]} step="day" currency="USD" />);

  expect(await screen.findByText(/The chart didn.t load/)).toBeVisible();
  expect(screen.getByRole('table', { name: 'Net sales by day', hidden: true })).toHaveTextContent(
    '$12.00',
  );
  expect(screen.getByText(/A lighter bar has only a part of its day/)).toBeVisible();
});
