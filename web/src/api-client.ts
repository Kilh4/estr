import createClient from 'openapi-fetch';
import type { components, paths } from './api/schema';
import type { ScreenDefinition, Values } from './screen-engine/field-rules';
import { apiBase, isNative } from './platform.ts';
import { defaultTokenStore } from './device-token.ts';
import type { TokenStore } from './device-token.ts';

// The session itself is the HttpOnly cookie the API sets; script never sees it. The CSRF token the API returns at sign-in
// is kept for this tab only (sessionStorage, never localStorage), so it survives a reload but not another tab or a closed
// browser: a new tab that finds a live cookie but no token asks the user to sign in again (P0-4, owner rule: no token in
// localStorage).
export const csrfKey = 'estr.web.csrf';
interface BrowserSession { id: string; csrf: string }
export interface User { displayName: string; sessionId: string }
type PingView = components['schemas']['PingView'];
export type PingResult = { ping: PingView; replayed: boolean };
export interface Summary {
  id: string; documentRef: string; documentTypeName: string; statusName: string;
  amount: string; currency: string; currencyName: string; requestedAt: string; pendingStep: number | null; pendingStepName: string | null;
}
export interface Detail {
  request: Summary; youCanDecide: boolean; approvedAmount: string | null;
  steps: { no: number; name: string; roleName: string; statusName: string; comment: string }[];
  notes: { seq: number; kindName: string; text: string }[];
}

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  constructor(status: number, code: string, message: string) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

function apiError(status: number, problem: unknown): ApiError {
  const details = problem && typeof problem === 'object' ? problem : {};
  const code = 'code' in details && typeof details.code === 'string' ? details.code : '';
  const message = 'detail' in details && typeof details.detail === 'string'
    ? details.detail : 'تعذّر إتمام الطلب. حدّث الصفحة وأعد المحاولة.';
  return new ApiError(status, code, message);
}

/** Tabs of this origin tell each other about sign-in and sign-out. Only the event name travels, never a token or an id. */
export type SessionEvent = 'signed-in' | 'signed-out';
const channelName = 'estr.web.session-events';
function announce(event: SessionEvent) {
  if (typeof BroadcastChannel === 'undefined') return;
  const channel = new BroadcastChannel(channelName);
  channel.postMessage(event);
  channel.close();
}
export function onSessionEvent(handler: (event: SessionEvent) => void): () => void {
  if (typeof BroadcastChannel === 'undefined') return () => undefined;
  const channel = new BroadcastChannel(channelName);
  channel.onmessage = (message: MessageEvent) => {
    if (message.data === 'signed-in' || message.data === 'signed-out') handler(message.data);
  };
  return () => channel.close();
}

export interface ClientOptions {
  /** Inside the Android app (Capacitor): device session with a bearer token. Default: detected (platform.ts). */
  native?: boolean;
  /** Where the native device token is kept between launches. Default: the Android Keystore when available (device-token.ts). */
  tokens?: TokenStore;
  /** For tests. */
  fetch?: typeof fetch;
  baseUrl?: string;
}

/** This tab's {session id, CSRF token}, or null; a malformed record is removed (P0-14 #10). */
function readTabSession(): BrowserSession | null {
  const saved = sessionStorage.getItem(csrfKey);
  if (!saved) return null;
  try {
    const value: unknown = JSON.parse(saved);
    if (value && typeof value === 'object' && 'id' in value && typeof value.id === 'string' && 'csrf' in value && typeof value.csrf === 'string') {
      return { id: value.id, csrf: value.csrf };
    }
  } catch { /* fall through */ }
  sessionStorage.removeItem(csrfKey);
  return null;
}

export class WorkflowClient {
  private readonly native: boolean;
  private readonly base: string;
  private readonly tokens: TokenStore;
  private readonly send: typeof fetch;
  private readonly api;
  private session: BrowserSession | null = null;
  /** Native app only: the bearer token of the device session. In memory while running, and in the Keystore between launches. */
  private deviceToken: string | null = null;

  constructor(options: ClientOptions = {}) {
    this.native = options.native ?? isNative;
    this.base = options.baseUrl ?? (this.native ? apiBase : '');
    this.tokens = options.tokens ?? defaultTokenStore();
    this.send = options.fetch ?? ((input, init) => fetch(input, init));
    this.api = createClient<paths>({
      baseUrl: this.base,
      credentials: this.native ? 'omit' : 'same-origin',
      cache: 'no-store',
      headers: { Accept: 'application/json' },
      fetch: this.send
    });
  }
  private pending: { fingerprint: string; key: string } | null = null;
  private lastPing: { message: string; key: string } | null = null;

  async restore(): Promise<User | null> {
    if (this.native) return this.restoreDevice();
    const candidate = readTabSession();
    let me: User;
    try {
      me = await this.request<User>('/v1/identity/me');
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {   // no live cookie: sign in
        sessionStorage.removeItem(csrfKey);
        return null;
      }
      throw error;
    }
    if (candidate && candidate.id === me.sessionId) {
      this.session = candidate;
      return me;
    }
    // SEC-1: the browser has a live session (the shared cookie) but this tab has no token for it, or a token of an older session:
    // opened on its own, or another tab signed in since. Ask the server for this session's token instead of sending the user to sign-in.
    await this.renewCsrf();
    return me;
  }

  /**
   * A new CSRF token for the cookie's session (POST /v1/identity/sessions/current/csrf, which needs no token). With `expected`, the
   * token is kept only if the cookie still holds that session: another tab may have signed in as someone else since (WEB-1 F-2).
   */
  private async renewCsrf(expected?: string): Promise<void> {
    const { data, error, response } = await this.api.POST('/v1/identity/sessions/current/csrf', {});
    if (!data) throw apiError(response.status, error);
    // Checked after the wait: the cookie may hold another session now, or this tab may have forgotten or replaced it meanwhile (N-3).
    if (expected !== undefined && (data.sessionId !== expected || this.session?.id !== expected)) {
      throw new ApiError(401, 'session.replaced', 'دخل مستخدم آخر من تبويب آخر في هذا المتصفح. سجّل الدخول من جديد في هذا التبويب.');
    }
    this.session = { id: data.sessionId, csrf: data.csrfToken };
    sessionStorage.setItem(csrfKey, JSON.stringify(this.session));
  }

  /**
   * Browser: a write refused with 403 identity.csrf (another tab renewed the token of this same session) renews it once and sends the
   * same request again. Never for another session: a request of this tab's user is not replayed as whoever signed in since.
   */
  private async withCsrfRetry<T>(attempt: () => Promise<T>): Promise<T> {
    const expected = this.session?.id;
    try {
      return await attempt();
    } catch (error) {
      if (this.native || !(error instanceof ApiError) || error.status !== 403 || error.code !== 'identity.csrf') throw error;
      if (expected === undefined) throw error;
      await this.renewCsrf(expected);
      return attempt();
    }
  }

  async login(username: string, password: string): Promise<User> {
    try {
      return await this.signIn(username, password);
    } catch (error) {
      if (this.native || !(error instanceof ApiError) || error.status !== 403 || error.code !== 'identity.csrf') throw error;
      // WEB-1 F-1: the cookie still holds a session this tab has no token for (a sign-out the server did not hear, or a session of
      // another tab). Sign in with that session's token, so the password is checked before anything ends (N-1); only then end the
      // old session, best effort: the server ends only the user's own sessions, and the cookie already points to the new one.
      await this.renewCsrf();
      const old = this.session?.id;
      let user: User;
      try {
        user = await this.signIn(username, password);
      } catch (failure) {
        await this.forget();   // the tab stays signed out; the other session is left as it was
        throw failure;
      }
      if (old && old !== user.sessionId) {   // not awaited: the new sign-in reaches the screen at once (N-5)
        void this.send1('/v1/identity/sessions/' + encodeURIComponent(old), 'DELETE').catch(() => undefined);
      }
      return user;
    }
  }

  private async signIn(username: string, password: string): Promise<User> {
    const { data, error, response } = await this.api.POST('/v1/identity/sessions', {
      headers: this.csrfHeaders(),
      body: { username, password, client: this.native ? 'device' : 'browser' }
    });
    if (!data) throw apiError(response.status, error);
    this.session = { id: data.sessionId, csrf: data.csrfToken };
    if (this.native) {
      if (!data.deviceToken) throw new Error('لم يُرجع الخادم رمز الجهاز. حدّث تطبيق إستر.');
      this.deviceToken = data.deviceToken;
      await this.tokens.write(data.deviceToken);   // the device-session token only: never the password
    } else {
      sessionStorage.setItem(csrfKey, JSON.stringify(this.session));
    }
    announce('signed-in');
    return { displayName: data.user.displayName, sessionId: data.sessionId };
  }

  async logout(): Promise<void> {
    const id = this.session?.id;
    try {
      await this.request('/v1/identity/sessions/current', 'DELETE');
    } catch (error) {
      if (!(error instanceof ApiError && error.status === 401)) {   // 401: already ended on the server, a sign-out all the same
        await this.forgetIf(id);
        throw error;
      }
    }
    await this.forgetIf(id);
    announce('signed-out');
  }

  /** The token is gone from this device even if the server could not be told, unless a newer sign-in replaced it meanwhile. */
  private async forgetIf(id: string | undefined): Promise<void> {
    if (this.session?.id === id) await this.forget();
  }

  /** Native launch: the token from the Keystore, if any, checked against the server; a token the server refuses is dropped. */
  private async restoreDevice(): Promise<User | null> {
    const token = await this.tokens.read();
    if (!token) return null;
    this.deviceToken = token;
    try {
      const me = await this.request<User>('/v1/identity/me');
      this.session = { id: me.sessionId, csrf: '' };
      return me;
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        await this.forget();   // revoked or expired on the server: back to sign-in, and nothing left on the device
        return null;
      }
      throw error;
    }
  }

  /**
   * Is this tab still on a live session, and is it the same one? Called when the tab regains focus or another tab announces a
   * sign-out or a new sign-in: the cookie is shared by all tabs, so another tab can end it or replace it at any moment.
   */
  async verify(): Promise<'live' | 'ended' | 'replaced'> {
    if (!this.session) return 'ended';
    try {
      const me = await this.request<User>('/v1/identity/me');
      return me.sessionId === this.session.id ? 'live' : 'replaced';
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) return 'ended';
      throw error;
    }
  }

  async forget(): Promise<void> {
    this.pending = null;
    this.lastPing = null;
    this.session = null;
    this.deviceToken = null;
    if (this.native) await this.tokens.clear();
    else sessionStorage.removeItem(csrfKey);
  }

  /** The whole inbox: every keyset page, followed through nextCursor until the server returns none. */
  async inbox(): Promise<{requests: Summary[]}> {
    const requests: Summary[] = [];
    let cursor: string | null = null;
    do {
      const path: string = '/v1/workflow/inbox' + (cursor === null ? '' : '?cursor=' + encodeURIComponent(cursor));
      const page: {requests: Summary[]; nextCursor?: string | null} = await this.request<{requests: Summary[]; nextCursor?: string | null}>(path);
      requests.push(...page.requests);
      cursor = page.nextCursor ?? null;
    } while (cursor !== null);
    return {requests};
  }
  detail(id: string) { return this.request<Detail>('/v1/workflow/requests/' + encodeURIComponent(id)); }
  screen() { return this.request<ScreenDefinition>('/v1/screens/workflow.decision'); }

  async pingScreen(): Promise<ScreenDefinition> {
    const { data, error, response } = await this.api.GET('/v1/screens/diagnostics.ping', { headers: this.native ? this.csrfHeaders() : {} });
    if (!response.ok) throw apiError(response.status, error);
    // The endpoint serves the shared, schema-validated screen JSON as a JsonElement.
    const screen = data as ScreenDefinition | null | undefined;
    if (screen?.id !== 'diagnostics.ping' || screen.version !== 1) {
      throw new Error('حدّث تطبيق إستر لفتح إصدار شاشة فحص الاتصال.');
    }
    return screen;
  }

  async ping(message: string): Promise<PingResult> {
    if (this.lastPing?.message !== message) {
      this.lastPing = { message, key: crypto.randomUUID() };
    }
    const key = this.lastPing.key;
    return this.withCsrfRetry(async () => {
      const { data, error, response } = await this.api.POST('/v1/diagnostics/pings', {
        headers: { ...this.csrfHeaders(), 'Idempotency-Key': key },
        body: { message }
      });
      if (!data) throw apiError(response.status, error);
      return { ping: data, replayed: response.headers.get('Idempotent-Replayed') === 'true' };
    });
  }

  async decide(id: string, step: number, values: Values): Promise<Detail> {
    const path = '/v1/workflow/requests/' + encodeURIComponent(id) + '/decisions';
    const body = { ...values, step };
    const fingerprint = JSON.stringify([path, body]);
    if (!this.pending || this.pending.fingerprint !== fingerprint) {
      this.pending = { fingerprint, key: crypto.randomUUID() };
    }
    const key = this.pending.key;
    const result = await this.request<Detail>(path, 'POST', body, key);
    if (this.pending?.key === key) this.pending = null;   // a late answer does not drop a newer decision's key
    return result;
  }

  /** Browser: the CSRF token for unsafe methods (the cookie carries the session). Native: the device's bearer token. */
  private csrfHeaders(): Record<string, string> {
    if (this.native) return this.deviceToken ? { Authorization: 'Bearer ' + this.deviceToken } : {};
    return this.session ? { 'X-CSRF-Token': this.session.csrf } : {};
  }

  private request<T>(path: string, method = 'GET', body?: unknown, key?: string): Promise<T> {
    return method === 'GET' ? this.send1<T>(path, method, body, key) : this.withCsrfRetry(() => this.send1<T>(path, method, body, key));
  }

  private async send1<T>(path: string, method: string, body?: unknown, key?: string): Promise<T> {
    const headers: Record<string, string> = { Accept: 'application/json', ...(method === 'GET' && !this.native ? {} : this.csrfHeaders()) };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (key) headers['Idempotency-Key'] = key;
    const response = await this.send(this.base + path, {
      method, headers, credentials: this.native ? 'omit' : 'same-origin', cache: 'no-store',
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    if (!response.ok) {
      const problem = await response.json().catch(() => ({}));
      throw new ApiError(response.status, problem.code ?? '', problem.detail ?? 'تعذّر إتمام الطلب. حدّث الصندوق وأعد المحاولة.');
    }
    return response.status === 204 ? undefined as T : response.json() as Promise<T>;
  }
}
