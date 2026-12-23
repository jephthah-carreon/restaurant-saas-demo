import type { Order, OrderStatus } from './orders-query';

export const typeNames: Record<Order['type'], string> = {
  dineIn: 'Dine in',
  pickup: 'Pickup',
  delivery: 'Delivery',
};

/** A status inside a sentence: "It is now ready." */
export const statusNames: Record<OrderStatus, string> = {
  awaitingPayment: 'waiting for payment',
  paid: 'new',
  preparing: 'being prepared',
  ready: 'ready',
  outForDelivery: 'out for delivery',
  completed: 'completed',
  delivered: 'delivered',
  cancelled: 'cancelled',
  expired: 'expired',
};
