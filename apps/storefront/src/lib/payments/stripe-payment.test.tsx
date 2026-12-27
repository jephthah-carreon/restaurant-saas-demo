import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { usePayment, type Payment } from './payment';
import { PaymentForm, PaymentProvider } from './payment-form';

const { loadStripe } = vi.hoisted(() => ({ loadStripe: vi.fn() }));
vi.mock('@stripe/stripe-js/pure', () => ({ loadStripe }));

const element = {
  on: vi.fn<(event: string, run: () => void) => void>(),
  mount: vi.fn(),
  unmount: vi.fn(),
};
const elements = {
  create: vi.fn<(type: string, options: object) => typeof element>(() => element),
  submit: vi.fn(() => Promise.resolve<{ error?: { message: string } }>({})),
  update: vi.fn(),
};
const stripe = {
  elements: vi.fn(() => elements),
  confirmPayment: vi.fn(),
  retrievePaymentIntent: vi.fn(),
};

let payment: Payment;
function Spy() {
  const current = usePayment();
  // eslint-disable-next-line react-hooks/globals -- the test calls what the page would.
  payment = current;
  return null;
}

const page = (amount: number, publicKey = 'pk_test_1', wallets = true) => (
  <PaymentProvider
    storeSlug="chicago"
    payment={{ provider: 'stripe', publicKey, wallets }}
    total={{ amount, currency: 'USD' }}
  >
    <PaymentForm />
    <Spy />
  </PaymentProvider>
);

beforeEach(() => {
  vi.clearAllMocks();
  loadStripe.mockResolvedValue(stripe);
});

test('the fields show before there is an order, for the amount on the page', async () => {
  const { rerender } = render(page(1222));
  expect(await screen.findByText(/4242 4242 4242 4242/)).toBeVisible();
  expect(loadStripe).toHaveBeenCalledWith('pk_test_1');
  expect(stripe.elements).toHaveBeenCalledWith({ mode: 'payment', amount: 1222, currency: 'usd' });
  await waitFor(() => expect(element.mount).toHaveBeenCalledOnce());

  rerender(page(1444));
  await waitFor(() => expect(elements.update).toHaveBeenLastCalledWith({ amount: 1444 }));
  rerender(page(0));
  expect(elements.update).toHaveBeenLastCalledWith({ amount: 1444 });
});

test('a store that takes no wallets offers none', async () => {
  const { unmount } = render(page(1222));
  await waitFor(() => expect(elements.create).toHaveBeenLastCalledWith('payment', {}));
  unmount();

  render(page(1222, 'pk_test_1', false));
  await waitFor(() =>
    expect(elements.create).toHaveBeenLastCalledWith('payment', {
      wallets: { applePay: 'never', googlePay: 'never', link: 'never' },
    }),
  );
});

test('a live key gives no test card', async () => {
  render(page(1222, 'pk_live_1'));
  await waitFor(() => expect(element.mount).toHaveBeenCalledOnce());

  expect(screen.queryByText(/4242/)).not.toBeInTheDocument();
});

test('what was typed is checked by Stripe', async () => {
  render(page(1222));
  await screen.findByText(/4242/);
  elements.submit.mockResolvedValueOnce({ error: { message: 'Your card number is incomplete.' } });

  expect(await payment.actions.validate()).toBe('Your card number is incomplete.');
  expect(await payment.actions.validate()).toBeNull();
});

test.each([
  ['succeeded', 'paid'],
  ['processing', 'processing'],
  ['canceled', 'cancelled'],
  ['requires_payment_method', 'open'],
])('a payment that is %s is %s', async (status, state) => {
  render(page(1222));
  await screen.findByText(/4242/);
  stripe.confirmPayment.mockResolvedValue({ paymentIntent: { status } });

  expect(await payment.actions.pay('secret')).toMatchObject({ state });
  expect(stripe.confirmPayment).toHaveBeenCalledWith({
    elements,
    clientSecret: 'secret',
    confirmParams: { return_url: 'http://localhost:3000/' },
    redirect: 'if_required',
  });
});

test('a refusal says what Stripe says, unless the payment was already made', async () => {
  render(page(1222));
  await screen.findByText(/4242/);
  const error = { message: 'Your card has insufficient funds.' };
  stripe.confirmPayment.mockResolvedValueOnce({
    error: { ...error, payment_intent: { status: 'requires_payment_method' } },
  });
  expect(await payment.actions.pay('secret')).toEqual({ state: 'open', message: error.message });

  stripe.confirmPayment.mockResolvedValue({ error });
  stripe.retrievePaymentIntent.mockResolvedValueOnce({ paymentIntent: { status: 'succeeded' } });
  expect(await payment.actions.pay('secret')).toEqual({ state: 'paid' });

  stripe.retrievePaymentIntent.mockResolvedValueOnce({ error: { message: 'No connection.' } });
  await expect(payment.actions.pay('secret')).rejects.toThrow('No connection.');
});

test('a form that didn’t load can be loaded again', async () => {
  loadStripe.mockRejectedValueOnce(new Error('Failed to load Stripe.js'));
  render(page(1222));
  await userEvent.click(await screen.findByRole('button', { name: 'Try again' }));
  await screen.findByText(/4242/);

  act(() => element.on.mock.calls.find(([event]) => event === 'loaderror')?.[1]());
  expect(await screen.findByText('The payment form didn’t load.')).toBeVisible();
});
