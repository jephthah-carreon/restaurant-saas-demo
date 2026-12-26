declare module '@stripe/stripe-js' {
  export function loadStripe(key: string): Promise<unknown>;
}

declare module '@microsoft/signalr' {
  export class HubConnectionBuilder {}
}

declare module '@microsoft/signalr/dist/esm/HubConnectionBuilder' {
  export class HubConnectionBuilder {}
}

declare module '@dnd-kit/core' {
  export const useDraggable: unknown;
}

declare module '@marsidev/react-turnstile' {
  export const Turnstile: unknown;
}

declare module 'recharts' {
  export const LineChart: unknown;
}
declare module '@microsoft/signalr-protocol-msgpack' {
  export const MessagePackHubProtocol: unknown;
}
