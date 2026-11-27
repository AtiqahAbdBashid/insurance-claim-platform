import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { ClaimStatus, OUTSTANDING_STATUSES, STATUS_LABELS } from '../../core/models';
import { MockDataService } from '../../core/mock/mock-data.service';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { MarketFilter } from '../../shared/market-filter';
import { StatusBadge } from '../../shared/status-badge';

const ALL_STATUSES: ClaimStatus[] = ['Submitted', 'UnderReview', 'PendingInformation', 'Approved', 'Settled', 'Rejected', 'Withdrawn'];

@Component({
  selector: 'app-staff-dashboard',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, MarketFilter, StatusBadge],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">{{ session.isManager() ? 'Manager overview' : 'Officer overview' }}</p>
        <h1>Dashboard</h1>
        <p class="muted">Outstanding claims{{ session.isManager() ? ' and indicative liability exposure' : '' }} across your authorised markets.</p>
      </div>
      <app-market-filter [markets]="session.user().authorisedMarkets" [(value)]="market" />
    </header>

    <section class="stats">
      <div class="stat"><span class="stat-label">Outstanding claims</span><span class="stat-value">{{ outstanding().length }}</span><span class="stat-sub">Submitted to approved, not yet settled</span></div>
      <a class="stat stat-link" routerLink="/staff/queue"><span class="stat-label">Awaiting assignment</span><span class="stat-value">{{ count('Submitted') }}</span><span class="stat-sub">Open the queue →</span></a>
      <div class="stat"><span class="stat-label">Waiting on claimant</span><span class="stat-value">{{ count('PendingInformation') }}</span><span class="stat-sub">Information requested</span></div>
      <div class="stat"><span class="stat-label">{{ session.isManager() ? 'Approved, awaiting settlement' : 'Assigned to me' }}</span><span class="stat-value">{{ session.isManager() ? count('Approved') : mine() }}</span><span class="stat-sub">{{ session.isManager() ? 'Approved unpaid' : 'Open claims' }}</span></div>
    </section>

    <div class="dash-grid">
      <section class="card">
        <div class="card-header"><h2>Status distribution</h2><span class="muted small">{{ claims().length }} claims</span></div>
        <div class="dist-bar">
          @for (s of distribution(); track s.status) {
            @if (s.count) { <span [attr.data-status]="s.status" [style.flex-grow]="s.count" [title]="s.label + ': ' + s.count"></span> }
          }
        </div>
        <ul class="dist-legend">
          @for (s of distribution(); track s.status) {
            <li><span class="swatch" [attr.data-status]="s.status"></span>{{ s.label }}<strong>{{ s.count }}</strong></li>
          }
        </ul>
      </section>

      @if (session.isManager()) {
        <section class="card">
          <div class="card-header"><h2><app-icon name="coins" />Liability exposure</h2><span class="muted small">By market and currency</span></div>
          <div class="table-wrap">
            <table class="table">
              <thead><tr><th>Market</th><th class="num">Open claimed exposure</th><th class="num">Approved unpaid liability</th><th class="num">Combined indicative</th></tr></thead>
              <tbody>
                @for (e of exposure(); track e.market) {
                  <tr>
                    <td><span class="market-chip">{{ e.market }}</span> {{ e.currencyCode }}</td>
                    <td class="num">{{ e.openClaimedExposure | amount }}</td>
                    <td class="num">{{ e.approvedUnpaidLiability | amount }}</td>
                    <td class="num"><strong>{{ e.combinedIndicativeOutstandingExposure | amount }}</strong></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <p class="footnote"><app-icon name="info" [size]="14" />Indicative figures based on claimed and approved amounts. Not an actuarial reserve or confirmed financial obligation. Currencies are never combined.</p>
        </section>
      } @else {
        <section class="card">
          <div class="card-header"><h2>My open claims</h2><a class="link small" routerLink="/staff/queue">View queue</a></div>
          <div class="claim-list compact">
            @for (c of myClaims(); track c.id) {
              <a class="claim-row" [routerLink]="['/staff/claims', c.id]">
                <span class="claim-main"><strong>{{ c.claimNumber }}</strong><small class="muted">{{ c.claimType }} · {{ c.submittedAt | date: 'd MMM' }}</small></span>
                <span class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</span>
                <app-status-badge [status]="c.status" />
              </a>
            } @empty { <div class="empty">No open claims assigned to you.</div> }
          </div>
        </section>
      }
    </div>

    <section class="card">
      <div class="card-header"><h2>Recently submitted</h2><a class="link small" routerLink="/staff/queue">All claims →</a></div>
      <div class="claim-list compact">
        @for (c of claims().slice(0, 5); track c.id) {
          <a class="claim-row" [routerLink]="['/staff/claims', c.id]">
            <span class="claim-main"><strong>{{ c.claimNumber }}</strong><small class="muted">{{ name(c.claimantId) }} · {{ c.claimType }}</small></span>
            <span class="claim-meta"><span class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</span><small class="muted">{{ c.submittedAt | date: 'd MMM y' }}</small></span>
            <app-status-badge [status]="c.status" />
          </a>
        }
      </div>
    </section>`,
})
export class StaffDashboard {
  protected readonly session = inject(DemoSessionService);
  private readonly data = inject(MockDataService);
  protected readonly market = signal('');

  private readonly scope = computed(() => (this.market() ? [this.market()] : this.session.user().authorisedMarkets));
  protected readonly claims = computed(() => this.data.claimsInMarkets(this.scope()));
  protected readonly outstanding = computed(() => this.claims().filter((c) => OUTSTANDING_STATUSES.includes(c.status)));
  protected readonly exposure = computed(() => this.data.exposure(this.scope()));
  protected readonly myClaims = computed(() => this.outstanding().filter((c) => c.assignedOfficerId === this.session.user().id));
  protected readonly mine = computed(() => this.myClaims().length);
  protected readonly distribution = computed(() =>
    ALL_STATUSES.map((status) => ({ status, label: STATUS_LABELS[status], count: this.claims().filter((c) => c.status === status).length })),
  );

  protected count(status: ClaimStatus): number { return this.claims().filter((c) => c.status === status).length; }
  protected name(id: string): string { return this.data.user(id)?.fullName ?? ''; }
}
