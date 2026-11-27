import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { toApiError } from '../../core/api/api-error';
import { homeFor } from '../../core/auth/auth-state';
import { AuthService } from '../../core/auth/auth.service';
import { Icon } from '../../shared/icon';

@Component({
  selector: 'app-login',
  imports: [Icon, FormsModule],
  template: `
    <div class="login">
      <section class="login-hero">
        <div class="brand brand-light"><span class="brand-mark">CP</span><span class="brand-text"><strong>Claims Platform</strong><small>Motor & property claims</small></span></div>
        <div class="hero-copy">
          <h1>Claims, handled clearly.</h1>
          <p>Submit and track motor and property claims, or assess, assign and settle them across six APAC markets, in one place.</p>
          <ul class="hero-points">
            <li><app-icon name="check" />Real-time claim status and timeline</li>
            <li><app-icon name="check" />Market-scoped access for staff</li>
            <li><app-icon name="check" />Per-currency liability reporting</li>
          </ul>
        </div>
        <p class="hero-foot">Fictional demonstration product. No real customer data.</p>
      </section>

      <section class="login-panel">
        <form class="login-card" (ngSubmit)="submit()" #f="ngForm">
          <h2>Sign in</h2>
          <p class="muted">Use your work or customer account.</p>
          @if (notice()) { <div class="alert alert-warn small"><app-icon name="clock" /><span>{{ notice() }}</span></div> }
          @if (error()) { <div class="alert alert-error small" role="alert"><app-icon name="alert" /><span>{{ error() }}</span></div> }
          <label class="field"><span>Email</span><input class="input" type="email" name="email" [(ngModel)]="email" required autocomplete="username" /></label>
          <label class="field"><span>Password</span><input class="input" type="password" name="password" [(ngModel)]="password" required autocomplete="current-password" /></label>
          <button class="btn btn-primary btn-block" type="submit" [disabled]="busy() || !email || !password">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>

          <div class="divider"><span>Demo accounts</span></div>
          <p class="muted small">Fictional accounts. Use the demo password configured for your local API (see README); it is not stored in this app.</p>
          <div class="persona-cards">
            @for (a of demoAccounts; track a.email) {
              <button type="button" class="persona-card" (click)="email = a.email">
                <span class="avatar avatar-sm">{{ a.label[0] }}</span>
                <span><strong>{{ a.label }}</strong><small>{{ a.email }}</small></span>
              </button>
            }
          </div>
        </form>
      </section>
    </div>`,
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected email = '';
  protected password = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal(
    inject(ActivatedRoute).snapshot.queryParamMap.get('reason') === 'expired' ? 'Your session ended. Please sign in again.' : null,
  );
  protected readonly demoAccounts = [
    { label: 'Claimant (SG)', email: 'claimant.sg@demo.local' },
    { label: 'Claims officer (SG)', email: 'officer.sg@demo.local' },
    { label: 'Manager (SG, MY, TH, ID)', email: 'manager.sea@demo.local' },
  ];

  protected async submit() {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      const user = await this.auth.login(this.email, this.password);
      this.password = '';
      await this.router.navigateByUrl(homeFor(user.role));
    } catch (e) {
      const err = toApiError(e);
      this.error.set(err.status === 401 ? 'Invalid email or password.' : err.message);
    } finally {
      this.busy.set(false);
    }
  }
}
