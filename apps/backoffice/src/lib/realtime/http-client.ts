import { csrfFetch } from '@demo/api-client/csrf';
import {
  AbortError,
  HttpClient,
  HttpError,
  HttpResponse,
  TimeoutError,
  type HttpRequest,
} from '@microsoft/signalr';

/** SignalR's requests, sent the way the API client sends its own, so its posts carry the antiforgery token (D5.7). */
export class ApiHttpClient extends HttpClient {
  readonly #fetch = csrfFetch();

  override async send(request: HttpRequest): Promise<HttpResponse> {
    const { abortSignal, timeout } = request;
    if (abortSignal?.aborted) {
      throw new AbortError();
    }

    const cancel = new AbortController();
    if (abortSignal) {
      abortSignal.onabort = () => cancel.abort();
    }

    const timer = timeout ? setTimeout(() => cancel.abort(), timeout) : undefined;
    try {
      const response = await this.#fetch(
        new Request(new URL(request.url ?? '', location.origin), {
          method: request.method ?? 'GET',
          headers: request.headers ?? {},
          body: request.content || null,
          signal: cancel.signal,
        }),
      );
      const content =
        request.responseType === 'arraybuffer'
          ? await response.arrayBuffer()
          : await response.text();
      if (!response.ok) {
        throw new HttpError(response.statusText, response.status);
      }

      // The class takes text or bytes, but not a value that may be either.
      return typeof content === 'string'
        ? new HttpResponse(response.status, response.statusText, content)
        : new HttpResponse(response.status, response.statusText, content);
    } catch (error) {
      if (cancel.signal.aborted) {
        throw abortSignal?.aborted ? new AbortError() : new TimeoutError();
      }

      throw error;
    } finally {
      clearTimeout(timer);
      if (abortSignal) {
        abortSignal.onabort = null;
      }
    }
  }
}
