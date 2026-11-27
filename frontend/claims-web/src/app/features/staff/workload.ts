import { Component, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { ReferenceApi } from '../../core/api/reference-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { Claim, Officer, PerformanceReport, WorkloadReport } from '../../core/models';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { MarketFilter } from '../../shared/market-filter';
import { ToastService } from '../../shared/toast';

/** Current workload snapshot (/reports/workload) and historical performance (/reports/performance). Officers: home market (D36). */
@Component({
  selector: 'app-workload',
  imports: [RouterLink, DatePipe, AmountPipe, MarketFilter, FormsModule, Icon],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">{{ auth.isManager() ? 'Manager' : 'Team' }}</p>
        <h1>{{ auth.isManager() ? 'Workload & performance' : 'Team workload' }}</h1>
        <p class="muted">Current workload is a live snapshot by current assignee. Performance shows historical actions from the audit trail.</p>
      </div>
      <app-market-filter [markets]="auth.user()?.authorisedMarkets ?? []" [(value)]="market" />
    </header>

    @if (error(); as e) { <div class="alert" [class.alert-warn]="e.conflict" [class.alert-error]="!e.conflict" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span></div> }

    <div class="dash-grid">
      <section class="card">
        <div class="card-header"><h2>Current workload</h2><span class="muted small">Snapshot · {{ workload()?.generatedAt | date: 'd MMM, HH:mm' }}</span></div>
        <div class="table-wrap">
          <table class="table">
            <thead><tr><th>Officer</th><th>Market</th><th class="num">Under review</th><th class="num">Info requested</th><th class="num">Approved</th><th>Active total</th></tr></thead>
            <tbody>
              @for (w of workload()?.officers ?? []; track w.officer.id) {
                <tr>
                  <td><span class="avatar avatar-sm">{{ initials(w.officer.fullName) }}</span> {{ w.officer.fullName }}</td>
                  <td><span class="market-chip">{{ w.marketCode }}</span></td>
                  <td class="num">{{ w.underReview }}</td>
                  <td class="num">{{ w.pendingInformation }}</td>
                  <td class="num">{{ w.approvedAwaitingSettlement }}</td>
                  <td><div class="load"><span class="load-bar"><span [style.width.%]="w.activeTotal * 100 / maxLoad()"></span></span><strong>{{ w.activeTotal }}</strong></div>
                    @if (w.oldestActiveAgeDays !== null) { <small class="muted">oldest {{ w.oldestActiveAgeDays }}d</small> }</td>
                </tr>
              } @empty { <tr><td colspan="6" class="empty">{{ workload() ? 'No active officers in this market.' : 'Loading workload…' }}</td></tr> }
            </tbody>
          </table>
        </div>
      </section>

      <section class="card">
        <div class="card-header"><h2>Awaiting assignment</h2><span class="tag tag-warn">{{ unassignedTotal() }}</span></div>
        @if (auth.isManager()) {
          <div class="assign-list">
            @for (c of unassigned(); track c.id) {
              <div class="assign-row">
                <a [routerLink]="['/staff/claims', c.id]" class="claim-main"><strong class="mono">{{ c.claimNumber }}</strong><small class="muted">{{ c.claimType }} · {{ c.claimedAmount | amount: c.currencyCode }} · {{ c.submittedAt | date: 'd MMM' }}</small></a>
                <select class="select select-sm" #officer>
                  @for (o of officersFor(c.market.code); track o.id) { <option [value]="o.id">{{ o.fullName }}</option> }
                </select>
                <button class="btn btn-secondary btn-sm" [disabled]="busy()" (click)="assign(c, officer.value)">Assign</button>
              </div>
            } @empty { <div class="empty">All claims are assigned.</div> }
          </div>
        } @else {
          <ul class="dist-legend">
            @for (u of workload()?.unassigned ?? []; track u.market) { <li><span class="market-chip">{{ u.market }}</span> unassigned<strong>{{ u.count }}</strong></li> }
          </ul>
          <a class="link small" routerLink="/staff/queue" [queryParams]="{ assignedTo: 'unassigned' }">Pick up claims from the queue →</a>
        }
      </section>
    </div>

    <section class="card">
      <div class="card-header"><h2>Historical performance</h2><span class="muted small">Actions performed, from the audit trail</span></div>
      <div class="toolbar">
        <label class="filter"><span>From (UTC, inclusive)</span><input class="input" type="date" [(ngModel)]="from" name="from" (change)="loadPerformance()" /></label>
        <label class="filter"><span>To (UTC, exclusive)</span><input class="input" type="date" [(ngModel)]="to" name="to" (change)="loadPerformance()" /></label>
      </div>
      @if (perfError(); as e) { <div class="alert alert-error small" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span></div> }
      <div class="table-wrap">
        <table class="table">
          <thead><tr><th>Officer</th><th>Market</th><th class="num">Approvals</th><th class="num">Rejections</th><th class="num">Decisions</th><th class="num">Settlements</th><th class="num">Mean days to decision</th><th class="num">Median days</th></tr></thead>
          <tbody>
            @for (p of performance()?.officers ?? []; track p.officer.id) {
              <tr>
                <td>{{ p.officer.fullName }}</td><td><span class="market-chip">{{ p.marketCode }}</span></td>
                <td class="num">{{ p.approvals }}</td><td class="num">{{ p.rejections }}</td><td class="num"><strong>{{ p.decisions }}</strong></td><td class="num">{{ p.settlements }}</td>
                <td class="num">{{ p.meanDaysToDecision ?? '—' }}</td><td class="num">{{ p.medianDaysToDecision ?? '—' }}</td>
              </tr>
            } @empty { <tr><td colspan="8" class="empty">{{ performance() ? 'No officers in scope.' : 'Loading performance…' }}</td></tr> }
          </tbody>
        </table>
      </div>
      @if (performance()?.managerSettlements?.length) {
        <p class="small muted">Settlements by managers (not credited to officers):
          @for (m of performance()!.managerSettlements; track m.manager.id; let last = $last) { {{ m.manager.fullName }} {{ m.settlements }}{{ last ? '' : ', ' }} }</p>
      }
      @if (performance(); as p) { <p class="footnote"><app-icon name="info" [size]="14" />{{ p.notes }}</p> }
    </section>`,
})
export class Workload {
  protected readonly auth = inject(AuthState);
  private readonly reports = inject(ReportsApi);
  private readonly claims = inject(ClaimsApi);
  private readonly reference = inject(ReferenceApi);
  private readonly toast = inject(ToastService);

  protected readonly market = signal('');
  protected readonly workload = signal<WorkloadReport | null>(null);
  protected readonly performance = signal<PerformanceReport | null>(null);
  protected readonly unassigned = signal<Claim[]>([]);
  protected readonly officers = signal<Officer[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly perfError = signal<ApiError | null>(null);
  protected from = '';
  protected to = '';

  protected readonly maxLoad = computed(() => Math.max(1, ...(this.workload()?.officers ?? []).map((w) => w.activeTotal)));
  protected readonly unassignedTotal = computed(() => (this.workload()?.unassigned ?? []).reduce((n, u) => n + u.count, 0)); // claim counts
  protected officersFor(market: string) { return this.officers().filter((o) => o.marketCode === market); }
  protected initials(name: string) { return name.split(' ').map((p) => p[0]).join(''); }

  constructor() {
    if (this.auth.isManager()) this.reference.officers().subscribe({ next: (o) => this.officers.set(o), error: (e) => this.error.set(toApiError(e)) });
    effect(() => { this.market(); this.load(); });
  }

  load() {
    const market = this.market() || undefined;
    this.reports.workload(market).subscribe({ next: (w) => this.workload.set(w), error: (e) => this.error.set(toApiError(e)) });
    if (this.auth.isManager())
      this.claims.list({ market, status: 'Submitted', assignedTo: 'unassigned', pageSize: 50 })
        .subscribe({ next: (r) => this.unassigned.set(r.items), error: (e) => this.error.set(toApiError(e)) });
    this.loadPerformance();
  }

  protected loadPerformance() {
    this.perfError.set(null);
    this.reports.performance(this.market() || undefined, this.from || undefined, this.to || undefined)
      .subscribe({ next: (p) => this.performance.set(p), error: (e) => this.perfError.set(toApiError(e)) });
  }

  protected assign(c: Claim, officerId: string) {
    if (this.busy() || !officerId) return;
    this.busy.set(true);
    this.error.set(null);
    this.claims.assign(c, officerId).subscribe({
      next: (updated) => { this.toast.show(`${updated.claimNumber} assigned to ${updated.assignedOfficer?.fullName}.`); this.busy.set(false); this.load(); },
      error: (e) => { this.error.set(toApiError(e)); this.busy.set(false); this.load(); }, // 409 etc.: show and reload, never retry
    });
  }
}
