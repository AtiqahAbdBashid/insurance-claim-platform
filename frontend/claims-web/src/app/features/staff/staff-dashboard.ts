import { Component, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { ALL_STATUSES, Claim, DashboardReport, ExposureReport, OfficerWorkload, STATUS_LABELS } from '../../core/models';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { MarketFilter } from '../../shared/market-filter';
import { StatusBadge } from '../../shared/status-badge';

/** Managers: /reports/dashboard (all figures from the backend). Officers: own queue + home-market workload (D36). */
@Component({
  selector: 'app-staff-dashboard',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, MarketFilter, StatusBadge],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">{{ auth.isManager() ? 'Manager overview' : 'Officer overview' }}</p>
        <h1>Dashboard</h1>
        <p class="muted">{{ auth.isManager() ? 'Outstanding claims and indicative liability exposure across your authorised markets.' : 'Your assigned claims and the incoming queue for your market.' }}</p>
      </div>
      @if (auth.isManager()) { <app-market-filter [markets]="auth.user()?.authorisedMarkets ?? []" [(value)]="market" /> }
    </header>

    @if (error(); as e) { <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span><button class="btn btn-secondary btn-sm alert-cta" (click)="load()">Retry</button></div> }

    @if (auth.isManager()) {
      @if (report(); as r) {
        <section class="stats">
          <div class="stat"><span class="stat-label">Outstanding claims</span><span class="stat-value">{{ r.outstandingClaims }}</span><span class="stat-sub">of {{ r.totalClaims }} total</span></div>
          <a class="stat stat-link" routerLink="/staff/queue" [queryParams]="{ assignedTo: 'unassigned' }"><span class="stat-label">Awaiting assignment</span><span class="stat-value">{{ r.unassignedClaims }}</span><span class="stat-sub">Open the queue →</span></a>
          <div class="stat"><span class="stat-label">Waiting on claimant</span><span class="stat-value">{{ r.statusDistribution.PendingInformation }}</span><span class="stat-sub">Information requested</span></div>
          <div class="stat"><span class="stat-label">Approved, awaiting settlement</span><span class="stat-value">{{ r.statusDistribution.Approved }}</span><span class="stat-sub">Approved unpaid</span></div>
        </section>

        <div class="dash-grid">
          <section class="card">
            <div class="card-header"><h2>Status distribution</h2><span class="muted small">{{ r.totalClaims }} claims</span></div>
            <div class="dist-bar">
              @for (s of statuses; track s) { @if (r.statusDistribution[s]) { <span [attr.data-status]="s" [style.flex-grow]="r.statusDistribution[s]" [title]="labels[s] + ': ' + r.statusDistribution[s]"></span> } }
            </div>
            <ul class="dist-legend">
              @for (s of statuses; track s) { <li><span class="swatch" [attr.data-status]="s"></span>{{ labels[s] }}<strong>{{ r.statusDistribution[s] }}</strong></li> }
            </ul>
          </section>

          <section class="card">
            <div class="card-header"><h2><app-icon name="coins" />Liability exposure</h2><span class="muted small">By market and currency</span></div>
            <div class="table-wrap">
              <table class="table">
                <thead><tr><th>Market</th><th class="num">Open claimed exposure</th><th class="num">Approved unpaid liability</th><th class="num">Combined indicative</th></tr></thead>
                <tbody>
                  @for (e of exposure()?.exposure ?? r.exposure; track e.market) {
                    <tr>
                      <td><span class="market-chip">{{ e.market }}</span> {{ e.currencyCode }}</td>
                      <td class="num">{{ e.openClaimedExposure | amount }}<br /><small class="muted">{{ e.openClaimCount }} claims</small></td>
                      <td class="num">{{ e.approvedUnpaidLiability | amount }}<br /><small class="muted">{{ e.approvedUnpaidClaimCount }} claims</small></td>
                      <td class="num"><strong>{{ e.combinedIndicativeOutstandingExposure | amount }}</strong></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            @if (exposure(); as x) { <p class="footnote"><app-icon name="info" [size]="14" />{{ x.disclaimer }}</p> }
          </section>
        </div>
      } @else if (!error()) {
        <div class="card empty">Loading dashboard…</div>
      }
    } @else {
      <section class="stats">
        <div class="stat"><span class="stat-label">Assigned to me</span><span class="stat-value">{{ mine()?.activeTotal ?? '–' }}</span><span class="stat-sub">Active claims</span></div>
        <div class="stat"><span class="stat-label">Under review</span><span class="stat-value">{{ mine()?.underReview ?? '–' }}</span></div>
        <div class="stat"><span class="stat-label">Waiting on claimant</span><span class="stat-value">{{ mine()?.pendingInformation ?? '–' }}</span></div>
        <a class="stat stat-link" routerLink="/staff/queue" [queryParams]="{ assignedTo: 'unassigned' }"><span class="stat-label">Awaiting assignment</span><span class="stat-value">{{ unassigned() ?? '–' }}</span><span class="stat-sub">Pick up from the queue →</span></a>
      </section>
      <section class="card">
        <div class="card-header"><h2>My open claims</h2><a class="link small" routerLink="/staff/queue" [queryParams]="{ assignedTo: 'me' }">View all</a></div>
        <div class="claim-list compact">
          @for (c of myClaims(); track c.id) {
            <a class="claim-row" [routerLink]="['/staff/claims', c.id]">
              <span class="claim-main"><strong>{{ c.claimNumber }}</strong><small class="muted">{{ c.claimant?.fullName }} · {{ c.claimType }} · {{ c.submittedAt | date: 'd MMM' }}</small></span>
              <span class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</span>
              <app-status-badge [status]="c.status" />
            </a>
          } @empty { <div class="empty">No open claims assigned to you.</div> }
        </div>
      </section>
    }

    <section class="card">
      <div class="card-header"><h2>Recently submitted</h2><a class="link small" routerLink="/staff/queue">All claims →</a></div>
      <div class="claim-list compact">
        @for (c of recent(); track c.id) {
          <a class="claim-row" [routerLink]="['/staff/claims', c.id]">
            <span class="claim-main"><strong>{{ c.claimNumber }}</strong><small class="muted">{{ c.claimant?.fullName }} · {{ c.claimType }}</small></span>
            <span class="claim-meta"><span class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</span><small class="muted">{{ c.submittedAt | date: 'd MMM y' }}</small></span>
            <app-status-badge [status]="c.status" />
          </a>
        } @empty { <div class="empty">No claims yet.</div> }
      </div>
    </section>`,
})
export class StaffDashboard {
  protected readonly auth = inject(AuthState);
  private readonly reports = inject(ReportsApi);
  private readonly claims = inject(ClaimsApi);

  protected readonly statuses = ALL_STATUSES;
  protected readonly labels = STATUS_LABELS;
  protected readonly market = signal('');
  protected readonly report = signal<DashboardReport | null>(null);
  protected readonly exposure = signal<ExposureReport | null>(null);
  protected readonly recent = signal<Claim[]>([]);
  protected readonly myClaims = signal<Claim[]>([]);
  protected readonly workloadRow = signal<OfficerWorkload | null>(null);
  protected readonly unassigned = signal<number | null>(null);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly mine = computed(() => this.workloadRow());

  constructor() { effect(() => { this.market(); this.load(); }); }

  load() {
    this.error.set(null);
    const market = this.market() || undefined;
    const fail = (e: unknown) => this.error.set(toApiError(e));
    this.claims.list({ market, pageSize: 5 }).subscribe({ next: (r) => this.recent.set(r.items), error: fail });
    if (this.auth.isManager()) {
      forkJoin({ dashboard: this.reports.dashboard(market), exposure: this.reports.exposure(market) })
        .subscribe({ next: (r) => { this.report.set(r.dashboard); this.exposure.set(r.exposure); }, error: fail });
    } else {
      forkJoin({
        workload: this.reports.workload(),
        mine: this.claims.list({ assignedTo: 'me', pageSize: 10 }),
      }).subscribe({
        next: (r) => {
          this.workloadRow.set(r.workload.officers.find((o) => o.officer.id === this.auth.user()?.id) ?? null);
          this.unassigned.set(r.workload.unassigned.reduce((n, u) => n + u.count, 0)); // integer claim counts, not money
          this.myClaims.set(r.mine.items.filter((c) => !['Settled', 'Rejected', 'Withdrawn'].includes(c.status)));
        },
        error: fail,
      });
    }
  }
}
