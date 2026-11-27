import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { Claim } from '../../core/models';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { Pager } from '../../shared/pager';
import { StatusBadge } from '../../shared/status-badge';

const PAGE_SIZE = 10;

@Component({
  selector: 'app-claimant-dashboard',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge, Pager],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">Customer portal</p>
        <h1>Welcome back, {{ firstName() }}</h1>
        <p class="muted">Track your claims and respond to requests from our claims team.</p>
      </div>
      <a class="btn btn-primary" routerLink="/claimant/claims/new"><app-icon name="plus" />Submit a claim</a>
    </header>

    @if (error(); as e) { <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span><button class="btn btn-secondary btn-sm alert-cta" (click)="load()">Retry</button></div> }

    @for (c of actionRequired(); track c.id) {
      <a class="alert alert-warn alert-action" [routerLink]="['/claimant/claims', c.id]">
        <app-icon name="alert" />
        <span><strong>Action required on {{ c.claimNumber }}.</strong> Our claims team has requested more information.</span>
        <span class="alert-cta">Respond →</span>
      </a>
    }

    <section class="stats">
      <div class="stat"><span class="stat-label">All claims</span><span class="stat-value">{{ stats()?.total ?? '–' }}</span></div>
      <div class="stat"><span class="stat-label">Awaiting your response</span><span class="stat-value">{{ stats()?.pending ?? '–' }}</span></div>
      <div class="stat"><span class="stat-label">Decided</span><span class="stat-value">{{ stats()?.decided ?? '–' }}</span><span class="stat-sub">Approved, settled or not approved</span></div>
    </section>

    <section class="card">
      <div class="card-header"><h2>Your claims</h2></div>
      @if (loading()) {
        <div class="empty">Loading your claims…</div>
      } @else {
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
            @if (!error()) { <div class="empty">You have no claims yet. <a class="link" routerLink="/claimant/claims/new">Submit your first claim</a>.</div> }
          }
        </div>
        <app-pager [page]="page()" [pageSize]="pageSize" [total]="total()" (pageChange)="goTo($event)" />
      }
    </section>`,
})
export class ClaimantDashboard {
  private readonly api = inject(ClaimsApi);
  private readonly auth = inject(AuthState);

  protected readonly pageSize = PAGE_SIZE;
  protected readonly page = signal(1);
  protected readonly claims = signal<Claim[]>([]);
  protected readonly total = signal(0);
  protected readonly actionRequired = signal<Claim[]>([]);
  protected readonly stats = signal<{ total: number; pending: number; decided: number } | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly firstName = () => (this.auth.user()?.fullName ?? '').split(' ')[0];

  constructor() { this.load(); }

  protected goTo(page: number) { this.page.set(page); this.loadPage(); }

  protected load() {
    this.error.set(null);
    // Counts come from the backend's paged totals (scoped to this claimant); nothing is recomputed locally.
    forkJoin({
      all: this.api.list({ pageSize: 1 }),
      pending: this.api.list({ status: 'PendingInformation', pageSize: 100 }),
      approved: this.api.list({ status: 'Approved', pageSize: 1 }),
      settled: this.api.list({ status: 'Settled', pageSize: 1 }),
      rejected: this.api.list({ status: 'Rejected', pageSize: 1 }),
    }).subscribe({
      next: (r) => {
        this.actionRequired.set(r.pending.items);
        this.stats.set({ total: r.all.totalCount, pending: r.pending.totalCount, decided: r.approved.totalCount + r.settled.totalCount + r.rejected.totalCount });
      },
      error: (e) => this.error.set(toApiError(e)),
    });
    this.loadPage();
  }

  private loadPage() {
    this.loading.set(true);
    this.api.list({ page: this.page(), pageSize: PAGE_SIZE }).subscribe({
      next: (r) => { this.claims.set(r.items); this.total.set(r.totalCount); this.loading.set(false); },
      error: (e) => { this.error.set(toApiError(e)); this.loading.set(false); },
    });
  }
}
