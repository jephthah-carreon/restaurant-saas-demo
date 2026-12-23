import {
  HttpTransportType,
  HubConnectionBuilder,
  LogLevel,
  type IHttpConnectionOptions,
} from '@microsoft/signalr';

export interface LiveConnection {
  isOpen: () => boolean;
  /** Asks the server something. It fails when the connection is closed or the server refuses. */
  call: <T>(method: string, ...args: unknown[]) => Promise<T>;
  /** Closes it, to be opened anew like any that closed. */
  restart: () => void;
  /** Ends it for good. */
  stop: () => void;
}

export interface LiveConnectionOptions {
  transport?: IHttpConnectionOptions;
  /** What the server says, by its name. */
  messages: Record<string, (message: never) => void>;
  /** It is open, for the first time or again. When what this asks fails, the connection starts over. */
  onOpen: (connection: LiveConnection) => Promise<void>;
  onClose?: () => void;
  /** Waited for before a closed connection is opened again. */
  whenWanted?: (stopped: AbortSignal) => Promise<void>;
}

/** Straight to a web socket: no request before it, and no other way when a network refuses it. */
export const webSocketOnly: IHttpConnectionOptions = {
  skipNegotiation: true,
  transport: HttpTransportType.WebSockets,
};

/** Waits before the next try, the last one from then on. */
const waits = [500, 2_000, 10_000, 30_000];
/** Open for this long, it counts as working: the next wait is the first one again. */
const steadyAfter = 30_000;

/** Keeps a connection to a hub open until it is stopped (D11.1). Whatever changed while it was closed isn't sent later. */
export function stayConnected(
  url: string,
  { transport = {}, messages, onOpen, onClose, whenWanted }: LiveConnectionOptions,
): LiveConnection {
  const hub = new HubConnectionBuilder()
    .withUrl(url, transport)
    // A lost connection is expected and handled here, and isn't an error on the page.
    .configureLogging(LogLevel.None)
    .build();
  const stopped = new AbortController();
  const isStopped = () => stopped.signal.aborted;
  let openedAt: number | undefined;
  let failures = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const connection: LiveConnection = {
    isOpen: () => openedAt !== undefined,
    call: (method, ...args) => hub.invoke(method, ...args),
    restart: () => void hub.stop(),
    stop: () => {
      stopped.abort();
      clearTimeout(timer);
      void hub.stop();
    },
  };

  for (const [name, handle] of Object.entries(messages)) {
    hub.on(name, (message: never) => {
      if (!isStopped()) {
        handle(message);
      }
    });
  }

  hub.onclose(() => {
    if (openedAt !== undefined && Date.now() - openedAt >= steadyAfter) {
      failures = 0;
    }

    openedAt = undefined;
    if (!isStopped()) {
      onClose?.();
      void retry();
    }
  });

  async function retry() {
    await whenWanted?.(stopped.signal);
    if (isStopped()) {
      return;
    }

    const wait = waits[Math.min(failures, waits.length - 1)] ?? 0;
    failures += 1;
    // Spread out, so that a restarted server isn't met by every page at once.
    timer = setTimeout(() => void open(), wait * (0.75 + Math.random() / 4));
  }

  async function open() {
    try {
      await hub.start();
    } catch {
      if (!isStopped()) {
        void retry();
      }

      return;
    }

    if (isStopped()) {
      return;
    }

    openedAt = Date.now();
    try {
      await onOpen(connection);
    } catch {
      // It closed in between, which is handled where it closes, or the server refused: then starting over is all there is.
      await hub.stop();
    }
  }

  void open();
  return connection;
}
