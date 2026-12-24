import type { Order, OrderStatus, Payment, Refund } from './orders-query';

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

export const paymentNames: Record<Order['paymentStatus'], string> = {
  unpaid: 'Not paid',
  paid: 'Paid',
  partiallyRefunded: 'Partly refunded',
  refunded: 'Refunded',
};

/** What became of a payment that took money or still can; one that ended without any isn't worth a line. */
export const paymentStates: Partial<Record<Payment['state'], string>> = {
  processing: 'Being checked by the bank',
  succeeded: 'Paid',
  mismatched: 'For another amount than the order',
  unused: 'Came too late, so it goes back by itself',
};

export const refundStates: Record<Refund['status'], string> = {
  pending: 'On its way',
  succeeded: 'Given back',
  failed: 'Failed',
};

/** The reasons staff choose from. */
export const refundReasons = {
  wrongItem: 'Wrong item',
  quality: 'Quality',
  late: 'Late',
  soldOut: 'Sold out',
  customerRequest: 'Customer asked',
  other: 'Other',
} as const satisfies Partial<Record<Refund['reason'], string>>;

export const reasonNames: Record<Refund['reason'], string> = {
  ...refundReasons,
  unusedPayment: 'Payment that came too late',
};
