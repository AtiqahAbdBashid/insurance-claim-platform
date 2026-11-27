import { Component, inject } from '@angular/core';
import { DemoSessionService, Persona } from '../../core/demo-session.service';
import { Icon } from '../../shared/icon';

@Component({
  selector: 'app-login',
  imports: [Icon],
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
        <form class="login-card" (submit)="$event.preventDefault(); enter('claimant')">
          <h2>Sign in</h2>
          <p class="muted">Use your work or customer account.</p>
          <label class="field"><span>Email</span><input class="input" type="email" placeholder="name@demo.local" autocomplete="off" /></label>
          <label class="field"><span>Password</span><input class="input" type="password" placeholder="••••••••" autocomplete="off" /></label>
          <button class="btn btn-primary btn-block" type="submit">Sign in</button>
          <div class="alert alert-info small"><app-icon name="info" /><span>Prototype: no real authentication. Choose a demo view below.</span></div>

          <div class="divider"><span>Demo views</span></div>
          <div class="persona-cards">
            @for (p of session.personas; track p.key) {
              <button type="button" class="persona-card" (click)="enter(p.key)">
                <span class="avatar avatar-sm">{{ p.key[0].toUpperCase() }}</span>
                <span><strong>{{ p.label.split(' — ')[0] }}</strong><small>{{ p.label.split(' — ')[1] }}</small></span>
              </button>
            }
          </div>
        </form>
      </section>
    </div>`,
})
export class Login {
  protected readonly session = inject(DemoSessionService);
  protected enter(key: Persona['key']): void {
    this.session.switchTo(key);
  }
}
