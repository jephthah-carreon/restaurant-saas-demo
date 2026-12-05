import { loadStripe } from '@stripe/stripe-js';

export const stripe = (key: string) => loadStripe(key);
