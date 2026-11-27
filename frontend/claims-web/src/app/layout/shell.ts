import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { DemoSessionService, Persona } from '../core/demo-session.service';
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
        <a class="brand" routerLink="/login" title="Back to sign-in">
          <span class="brand-mark">CP</span>
          <span class="brand-text"><strong>Claims Platform</strong><small>{{ portal() === 'claimant' ? 'Customer portal' : 'Staff portal' }}</small></span>
        </a>
        <nav class="nav">
          @for (item of nav(); track item.path) {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: item.exact }" (click)="navOpen.set(false)">
              <app-icon [name]="item.icon" />{{ item.label }}
            </a>
          }
        </nav>
        <div class="sidebar-foot">
          <a routerLink="/login" class="nav-link-muted"><app-icon name="logout" />Sign out</a>
          <p>UI prototype · fictional data</p>
        </div>
      </aside>

      <div class="main">
        <header class="topbar">
          <button class="icon-btn menu-btn" (click)="navOpen.update((v) => !v)" aria-label="Toggle navigation"><app-icon name="menu" /></button>
          <span class="pill pill-proto">Prototype</span>
          <div class="topbar-spacer"></div>
          <label class="persona-switch">
            <span>View as</span>
            <select (change)="switchPersona($any($event.target).value)">
              @for (p of session.personas; track p.key) {
                <option [value]="p.key" [selected]="p.key === session.persona().key">{{ p.label }}</option>
              }
            </select>
          </label>
          <div class="user-chip">
            <span class="avatar">{{ initials() }}</span>
            <span class="user-meta"><strong>{{ session.user().fullName }}</strong><small>{{ roleLabel() }} · {{ session.user().authorisedMarkets.join(', ') }}</small></span>
          </div>
        </header>
        <main class="content"><router-outlet /></main>
      </div>
      <div class="scrim" (click)="navOpen.set(false)"></div>
    </div>
    <app-toast-host />`,
})
export class Shell {
  protected readonly session = inject(DemoSessionService);
  protected readonly portal = signal<'claimant' | 'staff'>(inject(ActivatedRoute).snapshot.data['portal']);
  protected readonly navOpen = signal(false);

  constructor() {
    // Deep links keep the persona consistent with the portal being viewed (demo convenience only).
    const role = this.session.user().role;
    if (this.portal() === 'claimant' && role !== 'Claimant') this.session.switchTo('claimant', false);
    if (this.portal() === 'staff' && role === 'Claimant') this.session.switchTo('officer', false);
  }

  protected readonly nav = computed<NavItem[]>(() => {
    if (this.portal() === 'claimant') {
      return [
        { label: 'My claims', path: '/claimant', icon: 'dashboard', exact: true },
        { label: 'Submit a claim', path: '/claimant/claims/new', icon: 'plus', exact: true },
      ];
    }
    const items: NavItem[] = [
      { label: 'Dashboard', path: '/staff', icon: 'dashboard', exact: true },
      { label: 'Claims queue', path: '/staff/queue', icon: 'queue', exact: false },
    ];
    if (this.session.isManager()) items.push({ label: 'Workload & assignment', path: '/staff/workload', icon: 'users', exact: true });
    return items;
  });

  protected readonly initials = computed(() => this.session.user().fullName.split(' ').map((p) => p[0]).slice(0, 2).join(''));
  protected readonly roleLabel = computed(() => ROLE_LABELS[this.session.user().role]);

  protected switchPersona(key: Persona['key']): void {
    this.session.switchTo(key);
    this.portal.set(key === 'claimant' ? 'claimant' : 'staff');
  }
}
