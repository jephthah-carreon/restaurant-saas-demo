declare module '@stripe/stripe-js' {
  export function loadStripe(key: string): Promise<unknown>;
}

declare module '@microsoft/signalr' {
  export class HubConnectionBuilder {}
}

declare module '@marsidev/react-turnstile' {
  export const Turnstile: unknown;
}

declare module 'recharts' {
  export const LineChart: unknown;
}
