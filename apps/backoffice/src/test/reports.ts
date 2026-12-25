import type {
  CurrencySales,
  Dashboard,
  SalesFigures,
  TopProducts,
} from '../features/reports/reports-query';
import { austin, chicago } from './serve';

export const money = (amount: number) => ({ amount, currency: 'USD' });

export const figures = (net: number, orders: number): SalesFigures => ({
  orders,
  refundCount: 1,
  averageOrder: orders > 0 ? money(Math.round(net / orders)) : null,
  grossSales: money(net + 700),
  discounts: money(500),
  refunds: money(200),
  netSales: money(net),
  tax: money(825),
  tips: money(300),
  fees: money(150),
  collected: money(net + 1275),
});

export const nothing: SalesFigures = {
  ...figures(0, 0),
  refundCount: 0,
  grossSales: money(0),
  discounts: money(0),
  refunds: money(0),
  tax: money(0),
  tips: money(0),
  fees: money(0),
  collected: money(0),
};

export const sales = (changes: Partial<CurrencySales> = {}): CurrencySales => ({
  currency: 'USD',
  figures: figures(120_000, 40),
  before: figures(100_000, 50),
  trend: [
    { start: '2026-12-24', hour: 11, isPartial: false, netSales: money(90_000), orders: 30 },
    { start: '2026-12-24', hour: 12, isPartial: true, netSales: money(30_000), orders: 10 },
  ],
  bySource: [
    { source: 'web', netSales: money(90_000), orders: 30 },
    { source: 'kiosk', netSales: money(30_000), orders: 10 },
  ],
  byType: [
    { type: 'pickup', netSales: money(130_000), orders: 40 },
    { type: 'delivery', netSales: money(-10_000), orders: 0 },
  ],
  byStore: [
    { storeId: austin.id, name: 'Austin', netSales: money(120_000), orders: 40 },
    { storeId: chicago.id, name: 'Chicago', netSales: money(0), orders: 0 },
  ],
  byHour: [
    { weekday: 'thursday', hour: 11, netSales: money(90_000), orders: 30 },
    { weekday: 'friday', hour: 1, netSales: money(20_040), orders: 8 },
    { weekday: 'friday', hour: 22, netSales: money(10_000), orders: 2 },
  ],
  taxes: [{ code: 'TX_SALES', name: 'Sales tax', rate: 0.0825, tax: money(825) }],
  ...changes,
});

/** A dashboard as the API answers it: today, up to a little after noon. */
export const dashboard = (changes: Partial<Dashboard> = {}): Dashboard => ({
  from: '2026-12-24',
  to: '2026-12-24',
  trendStep: 'hour',
  changesUpTo: new Date().toISOString(),
  currencies: [sales()],
  ...changes,
});

export const topProducts = (changes: Partial<TopProducts> = {}): TopProducts => ({
  from: '2026-12-24',
  to: '2026-12-24',
  changesUpTo: new Date().toISOString(),
  products: [
    { menuItemId: 'm1', name: 'Ribeye', quantity: 12, netSales: money(48_000) },
    { menuItemId: 'm2', name: 'Fries', quantity: 40, netSales: money(20_000) },
  ],
  ...changes,
});
