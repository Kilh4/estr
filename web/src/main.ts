import { Component, HostListener, OnDestroy, OnInit, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { ApiError, WorkflowClient, onSessionEvent } from './api-client';
import type { Detail, PingResult, Summary, User } from './api-client';
import type { ScreenDefinition, Values } from './screen-engine/field-rules';
import { ScreenRenderer } from './screen-engine/screen-renderer';

const logoutUnconfirmed = 'خرجت من هذه الشاشة، لكن تعذّر إبلاغ الخادم، فقد تبقى الجلسة حية في هذا المتصفح. إن كان الجهاز مشتركًا فادخل من جديد حين يعود الاتصال: الدخول يُنهي الجلسة السابقة.';
const sessionEnded = 'انتهت جلستك أو سُجّل خروجك من تبويب آخر. سجّل الدخول من جديد.';

@Component({
  selector: 'estr-app',
  imports: [ScreenRenderer],
  templateUrl: './app.html'
})
class App implements OnInit, OnDestroy {
  protected readonly user = signal<User | null>(null);
  protected readonly busy = signal(true);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly requests = signal<Summary[] | null>(null);
  protected readonly detail = signal<Detail | null>(null);
  protected readonly definition = signal<ScreenDefinition | null>(null);
  protected readonly screen = signal<'inbox' | 'ping'>('inbox');
  protected readonly pingDefinition = signal<ScreenDefinition | null>(null);
  protected readonly pingResult = signal<PingResult | null>(null);
  private readonly client = new WorkflowClient();
  private readonly stopListening = onSessionEvent(() => void this.recheck());

  ngOnInit() {
    void this.run(async live => {
      const user = await this.client.restore();
      if (!live()) return;
      this.user.set(user);
      if (user) await this.refresh();
    }, true);
  }

  ngOnDestroy() { this.stopListening(); }

  // The session cookie is shared by every tab: another tab may sign out or sign in as someone else. Check again whenever this
  // tab comes back to the front, and at once when another tab announces it; never leave a tab working on a dead session.
  @HostListener('window:focus')
  @HostListener('document:visibilitychange')
  onFront() {
    if (document.visibilityState === 'visible') void this.recheck();
  }

  private async recheck() {
    const user = this.user();
    if (!user) return;
    try {
      const state = await this.client.verify();
      if (state === 'live' || this.user() !== user) return;   // a check started for an earlier user never touches a newer sign-in
      void this.client.forget();
      this.abandonRun();
      this.clear();
      this.error.set(state === 'ended'
        ? sessionEnded
        : 'دخل مستخدم آخر من تبويب آخر في هذا المتصفح. سجّل الدخول من جديد في هذا التبويب.');
    } catch {
      // No answer (network): leave the screen as it is; the next action reports the connection problem.
    }
  }

  protected login(event: Event, username: HTMLInputElement, password: HTMLInputElement) {
    event.preventDefault();
    void this.run(async live => {
      const user = await this.client.login(username.value.trim(), password.value);
      password.value = '';
      if (!live()) return;
      this.user.set(user);
      await this.refresh();
    });
  }

  protected reloadInbox() { void this.run(() => this.refresh()); }

  protected openInbox() {
    this.screen.set('inbox');
    this.error.set('');
    this.notice.set('');
  }

  protected openPing() {
    const user = this.user();
    if (!user) return;
    void this.run(async () => {
      this.screen.set('ping');
      if (this.pingDefinition()) return;
      const definition = await this.client.pingScreen();
      if (this.user() === user) this.pingDefinition.set(definition);
    });
  }

  protected submitPing(values: Values) {
    const user = this.user();
    const message = values['message'];
    if (!user || message === undefined) return;
    void this.run(async () => {
      this.pingResult.set(null);
      const result = await this.client.ping(message);
      if (this.user() === user) this.pingResult.set(result);
    });
  }

  // P0-14 #6: the screen is cleared whether or not the server heard the sign-out. The token is already forgotten on this device;
  // if the server was not reached, the browser cookie may still be live, so the message says to sign out again when online.
  protected logout() {
    void this.run(async live => {
      try {
        await this.client.logout();
      } catch (error) {
        if (!live()) return;   // abandoned (the session ended meanwhile): a newer sign-in keeps its screen
        this.clear();
        // Set here, not thrown: run() drops errors of a user who is no longer signed in, and this one must be read.
        if (!(error instanceof ApiError && error.status === 401)) this.error.set(logoutUnconfirmed);   // 401: already ended on the server
        return;
      }
      if (live()) this.clear();
    });
  }

  protected open(id: string) {
    const user = this.user();
    void this.run(async () => {
      this.detail.set(null);
      const detail = await this.client.detail(id);
      if (this.user() !== user) return;
      if (detail.youCanDecide && !this.definition()) {
        const screen = await this.client.screen();
        if (screen.id !== 'workflow.decision' || screen.version !== 1) {
          throw new Error('حدّث تطبيق إستر لفتح إصدار شاشة الاعتماد.');
        }
        if (this.user() !== user) return;
        this.definition.set(screen);
      }
      if (this.user() === user) this.detail.set(detail);
    });
  }

  protected submit(values: Values) {
    const detail = this.detail();
    if (!detail?.youCanDecide || detail.request.pendingStep == null) return;
    const step = detail.request.pendingStep;
    const user = this.user();
    void this.run(async () => {
      const decided = await this.client.decide(detail.request.id, step, values);
      if (this.user() !== user) return;
      this.detail.set(decided);
      this.notice.set('سُجّل قرارك.');
      const inbox = await this.client.inbox();
      if (this.user() === user) this.requests.set(inbox.requests);
    });
  }

  protected date(value: string) {
    return new Intl.DateTimeFormat('ar-SA-u-ca-gregory', { dateStyle: 'medium', timeZone: 'Asia/Riyadh' }).format(new Date(value));
  }

  // P0-14 #7: every answer is written only if the tab is still signed in as the user who asked. Another tab (recheck on focus or
  // on its announcement) may end the session while a request is in flight; its late answer must not reappear after sign-out.
  private async refresh() {
    const user = this.user();
    this.detail.set(null);
    this.requests.set(null);
    const inbox = await this.client.inbox();
    if (user && this.user() === user) this.requests.set(inbox.requests);
  }

  private clear() {
    this.user.set(null);
    this.detail.set(null);
    this.definition.set(null);
    this.requests.set(null);
    this.screen.set('inbox');
    this.pingDefinition.set(null);
    this.pingResult.set(null);
    this.notice.set('');
  }

  /** The session ended under a run still waiting for the server: free the screen for a new sign-in; the run's late answer is dropped. */
  private abandonRun() {
    this.currentRun++;
    this.busy.set(false);
  }

  private currentRun = 0;

  /** `live()` is false once the run is abandoned: a step after an await checks it before writing to the screen. */
  private async run(action: (live: () => boolean) => Promise<void>, initializing = false) {
    if (this.busy() && !initializing) return;
    const user = this.user();
    const id = ++this.currentRun;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try {
      await action(() => this.currentRun === id);
    } catch (error) {
      if (this.currentRun !== id || (user && this.user() !== user)) return;   // an abandoned run's error is not the new user's
      if (error instanceof ApiError && error.status === 401) {
        const signedIn = this.user() !== null;
        void this.client.forget();
        this.clear();
        if (initializing) return;
        if (signedIn) {
          this.error.set(error.code === 'session.replaced' ? error.message : sessionEnded);
          return;
        }
      }
      this.error.set(error instanceof TypeError ? 'تعذّر الاتصال بالخادم. تحقق من الاتصال وأعد المحاولة.'
        : error instanceof Error ? error.message : 'تعذّر تحميل البيانات. أعد المحاولة.');
    } finally {
      if (this.currentRun === id) this.busy.set(false);   // an abandoned run does not end a newer one's busy state
    }
  }
}

bootstrapApplication(App).catch(() => {
  document.body.textContent = 'تعذّر فتح إستر. حدّث الصفحة وأعد المحاولة.';
});
