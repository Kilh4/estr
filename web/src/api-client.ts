import type { ScreenDefinition, Values } from './screen-engine/field-rules';

// The session itself is the HttpOnly cookie the API sets; script never sees it. The CSRF token the API returns at sign-in
// is kept for this tab only (sessionStorage, never localStorage), so it survives a reload but not another tab or a closed
// browser: a new tab that finds a live cookie but no token asks the user to sign in again (P0-4, owner rule: no token in
// localStorage).
export const csrfKey = 'estr.web.csrf';
interface BrowserSession { id: string; csrf: string }
export interface User { displayName: string; sessionId: string }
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

export class WorkflowClient {
  private session: BrowserSession | null = null;
  private pending: { fingerprint: string; key: string } | null = null;

  async restore(): Promise<User | null> {
    const saved = sessionStorage.getItem(csrfKey);
    if (!saved) return null;
    const candidate: unknown = JSON.parse(saved);
    if (!candidate || typeof candidate !== 'object' || !('id' in candidate) || typeof candidate.id !== 'string' ||
        !('csrf' in candidate) || typeof candidate.csrf !== 'string') {
      return null;
    }
    const me = await this.request<User>('/v1/identity/me');
    if (candidate.id !== me.sessionId) throw new Error('تغيّرت جلسة الدخول. افتح تبويب الجلسة الحالية أو أنهِ الجلسة منه.');
    this.session = { id: candidate.id, csrf: candidate.csrf };
    return me;
  }

  async login(username: string, password: string): Promise<User> {
    const response = await this.request<{sessionId: string; csrfToken: string; user: {displayName: string}}>(
      '/v1/identity/sessions', 'POST', { username, password, client: 'browser' });
    this.session = { id: response.sessionId, csrf: response.csrfToken };
    sessionStorage.setItem(csrfKey, JSON.stringify(this.session));
    announce('signed-in');
    return { displayName: response.user.displayName, sessionId: response.sessionId };
  }

  async logout(): Promise<void> {
    await this.request('/v1/identity/sessions/current', 'DELETE');
    this.forget();
    announce('signed-out');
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

  forget() {
    this.pending = null;
    this.session = null;
    sessionStorage.removeItem(csrfKey);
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

  async decide(id: string, step: number, values: Values): Promise<Detail> {
    const path = '/v1/workflow/requests/' + encodeURIComponent(id) + '/decisions';
    const body = { ...values, step };
    const fingerprint = JSON.stringify([path, body]);
    if (!this.pending || this.pending.fingerprint !== fingerprint) {
      this.pending = { fingerprint, key: crypto.randomUUID() };
    }
    const result = await this.request<Detail>(path, 'POST', body, this.pending.key);
    this.pending = null;
    return result;
  }

  private async request<T>(path: string, method = 'GET', body?: unknown, key?: string): Promise<T> {
    const headers: Record<string, string> = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (method !== 'GET' && this.session) headers['X-CSRF-Token'] = this.session.csrf;
    if (key) headers['Idempotency-Key'] = key;
    const response = await fetch(path, {
      method, headers, credentials: 'same-origin', cache: 'no-store',
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    if (!response.ok) {
      const problem = await response.json().catch(() => ({}));
      throw new ApiError(response.status, problem.code ?? '', problem.detail ?? 'تعذّر إتمام الطلب. حدّث الصندوق وأعد المحاولة.');
    }
    return response.status === 204 ? undefined as T : response.json() as Promise<T>;
  }
}
