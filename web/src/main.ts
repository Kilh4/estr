import { Component, HostListener, OnDestroy, OnInit, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { ApiError, WorkflowClient, onSessionEvent } from './api-client';
import type { Detail, Summary, User } from './api-client';
import type { ScreenDefinition, Values } from './screen-engine/field-rules';
import { ScreenRenderer } from './screen-engine/screen-renderer';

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
  private readonly client = new WorkflowClient();
  private readonly stopListening = onSessionEvent(() => void this.recheck());

  ngOnInit() {
    void this.run(async () => {
      const user = await this.client.restore();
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
    if (!this.user()) return;
    try {
      const state = await this.client.verify();
      if (state === 'live') return;
      this.client.forget();
      this.clear();
      this.error.set(state === 'ended'
        ? 'انتهت جلستك أو سُجّل خروجك من تبويب آخر. سجّل الدخول من جديد.'
        : 'دخل مستخدم آخر من تبويب آخر في هذا المتصفح. سجّل الدخول من جديد في هذا التبويب.');
    } catch {
      // No answer (network): leave the screen as it is; the next action reports the connection problem.
    }
  }

  protected login(event: Event, username: HTMLInputElement, password: HTMLInputElement) {
    event.preventDefault();
    void this.run(async () => {
      const user = await this.client.login(username.value.trim(), password.value);
      password.value = '';
      this.user.set(user);
      await this.refresh();
    });
  }

  protected reloadInbox() { void this.run(() => this.refresh()); }
  protected logout() {
    void this.run(async () => {
      await this.client.logout();
      this.clear();
    });
  }

  protected open(id: string) {
    void this.run(async () => {
      this.detail.set(null);
      const detail = await this.client.detail(id);
      if (detail.youCanDecide && !this.definition()) {
        const screen = await this.client.screen();
        if (screen.id !== 'workflow.decision' || screen.version !== 1) {
          throw new Error('حدّث تطبيق إستر لفتح إصدار شاشة الاعتماد.');
        }
        this.definition.set(screen);
      }
      this.detail.set(detail);
    });
  }

  protected submit(values: Values) {
    const detail = this.detail();
    if (!detail?.youCanDecide || detail.request.pendingStep == null) return;
    const step = detail.request.pendingStep;
    void this.run(async () => {
      this.detail.set(await this.client.decide(detail.request.id, step, values));
      this.notice.set('سُجّل قرارك.');
      this.requests.set((await this.client.inbox()).requests);
    });
  }

  protected date(value: string) {
    return new Intl.DateTimeFormat('ar-SA-u-ca-gregory', { dateStyle: 'medium', timeZone: 'Asia/Riyadh' }).format(new Date(value));
  }

  private async refresh() {
    this.detail.set(null);
    this.requests.set(null);
    this.requests.set((await this.client.inbox()).requests);
  }

  private clear() {
    this.user.set(null);
    this.detail.set(null);
    this.definition.set(null);
    this.requests.set(null);
  }

  private async run(action: () => Promise<void>, initializing = false) {
    if (this.busy() && !initializing) return;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try {
      await action();
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        this.client.forget();
        this.clear();
        if (initializing) return;
      }
      this.error.set(error instanceof TypeError ? 'تعذّر الاتصال بالخادم. تحقق من الاتصال وأعد المحاولة.'
        : error instanceof Error ? error.message : 'تعذّر تحميل البيانات. أعد المحاولة.');
    } finally {
      this.busy.set(false);
    }
  }
}

bootstrapApplication(App).catch(() => {
  document.body.textContent = 'تعذّر فتح إستر. حدّث الصفحة وأعد المحاولة.';
});
