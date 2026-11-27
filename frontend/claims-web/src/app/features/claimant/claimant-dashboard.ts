import { Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { MockDataService } from '../../core/mock/mock-data.service';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { StatusBadge } from '../../shared/status-badge';

@Component({
  selector: 'app-claimant-dashboard',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">Customer portal</p>
        <h1>Welcome back, {{ firstName() }}</h1>
        <p class="muted">Track your claims and respond to requests from our claims team.</p>
      </div>
      <a class="btn btn-primary" routerLink="/claimant/claims/new"><app-icon name="plus" />Submit a claim</a>
    </header>

    @for (c of actionRequired(); track c.id) {
      <a class="alert alert-warn alert-action" [routerLink]="['/claimant/claims', c.id]">
        <app-icon name="alert" />
        <span><strong>Action required on {{ c.claimNumber }}.</strong> Our claims team has requested more information.</span>
        <span class="alert-cta">Respond →</span>
      </a>
    }

    <section class="stats">
      <div class="stat"><span class="stat-label">Active claims</span><span class="stat-value">{{ active().length }}</span></div>
      <div class="stat"><span class="stat-label">Awaiting your response</span><span class="stat-value">{{ actionRequired().length }}</span></div>
      <div class="stat"><span class="stat-label">Decided</span><span class="stat-value">{{ decided() }}</span></div>
    </section>

    <section class="card">
      <div class="card-header"><h2>Your claims</h2><span class="muted small">{{ claims().length }} total</span></div>
      <div class="claim-list">
        @for (c of claims(); track c.id) {
          <a class="claim-row" [routerLink]="['/claimant/claims', c.id]">
            <span class="claim-icon" [attr.data-type]="c.claimType"><app-icon [name]="c.claimType === 'Motor' ? 'file' : 'dashboard'" /></span>
            <span class="claim-main">
              <strong>{{ c.claimType }} claim · {{ c.claimNumber }}</strong>
              <small class="muted">{{ c.description }}</small>
            </span>
            <span class="claim-meta">
              <span class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</span>
              <small class="muted">Submitted {{ c.submittedAt | date: 'd MMM y' }}</small>
            </span>
            <app-status-badge [status]="c.status" />
          </a>
        } @empty {
          <div class="empty">You have no claims yet.</div>
        }
      </div>
    </section>`,
})
export class ClaimantDashboard {
  private readonly data = inject(MockDataService);
  private readonly session = inject(DemoSessionService);

  protected readonly claims = computed(() => this.data.claimsForClaimant(this.session.user().id));
  protected readonly firstName = computed(() => this.session.user().fullName.split(' ')[0]);
  protected readonly actionRequired = computed(() => this.claims().filter((c) => c.status === 'PendingInformation'));
  protected readonly active = computed(() => this.claims().filter((c) => ['Submitted', 'UnderReview', 'PendingInformation', 'Approved'].includes(c.status)));
  protected readonly decided = computed(() => this.claims().filter((c) => ['Approved', 'Rejected', 'Settled'].includes(c.status)).length);
}
