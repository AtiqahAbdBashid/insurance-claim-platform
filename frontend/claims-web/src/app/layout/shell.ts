import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthState } from '../core/auth/auth-state';
import { AuthService } from '../core/auth/auth.service';
import { ROLE_LABELS } from '../core/models';
import { Icon, IconName } from '../shared/icon';
import { ToastHost } from '../shared/toast';

interface NavItem { label: string; path: string; icon: IconName; exact: boolean }

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, ToastHost],
  template: `
    <div class="shell" [class.nav-open]="navOpen()">
      <aside class="sidebar">
        <span class="brand">
          <span class="brand-mark">CP</span>
          <span class="brand-text"><strong>Claims Platform</strong><small>{{ auth.role() === 'Claimant' ? 'Customer portal' : 'Staff portal' }}</small></span>
        </span>
        <nav class="nav">
          @for (item of nav(); track item.path) {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: item.exact }" (click)="navOpen.set(false)">
              <app-icon [name]="item.icon" />{{ item.label }}
            </a>
          }
        </nav>
        <div class="sidebar-foot">
          <button type="button" class="nav-link-muted nav-button" (click)="logout()"><app-icon name="logout" />Sign out</button>
          <p>Demo environment · fictional data</p>
        </div>
      </aside>

      <div class="main">
        <header class="topbar">
          <button class="icon-btn menu-btn" (click)="navOpen.update((v) => !v)" aria-label="Toggle navigation"><app-icon name="menu" /></button>
          <div class="topbar-spacer"></div>
          @if (auth.user(); as u) {
            <div class="user-chip">
              <span class="avatar">{{ initials() }}</span>
              <span class="user-meta"><strong>{{ u.fullName }}</strong><small>{{ roleLabel() }} · {{ u.authorisedMarkets.join(', ') }}</small></span>
            </div>
            <button class="btn btn-ghost btn-sm" (click)="logout()"><app-icon name="logout" />Sign out</button>
          }
        </header>
        @if (denied()) {
          <div class="content content-alert"><div class="alert alert-warn small"><app-icon name="alert" /><span>That page isn't available for your role. You've been taken to your home page.</span></div></div>
        }
        <main class="content"><router-outlet /></main>
      </div>
      <div class="scrim" (click)="navOpen.set(false)"></div>
    </div>
    <app-toast-host />`,
})
export class Shell {
  protected readonly auth = inject(AuthState);
  private readonly authService = inject(AuthService);
  protected readonly navOpen = signal(false);
  protected readonly denied = signal(inject(ActivatedRoute).snapshot.queryParamMap.has('denied'));

  protected readonly nav = computed<NavItem[]>(() => {
    switch (this.auth.role()) {
      case 'Claimant':
        return [
          { label: 'My claims', path: '/claimant', icon: 'dashboard', exact: true },
          { label: 'Submit a claim', path: '/claimant/claims/new', icon: 'plus', exact: true },
        ];
      case 'Manager':
        return [
          { label: 'Dashboard', path: '/staff', icon: 'dashboard', exact: true },
          { label: 'Claims queue', path: '/staff/queue', icon: 'queue', exact: false },
          { label: 'Workload & performance', path: '/staff/team', icon: 'users', exact: true },
        ];
      case 'ClaimsOfficer':
        return [
          { label: 'Dashboard', path: '/staff', icon: 'dashboard', exact: true },
          { label: 'Claims queue', path: '/staff/queue', icon: 'queue', exact: false },
          { label: 'Team workload', path: '/staff/team', icon: 'users', exact: true },
        ];
      default:
        return [];
    }
  });

  protected readonly initials = computed(() => (this.auth.user()?.fullName ?? '').split(' ').map((p) => p[0]).slice(0, 2).join(''));
  protected readonly roleLabel = computed(() => (this.auth.role() ? ROLE_LABELS[this.auth.role()!] : ''));

  protected logout() { this.authService.logout(); }
}
