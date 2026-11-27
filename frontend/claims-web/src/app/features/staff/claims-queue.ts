import { Component, WritableSignal, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { ALL_STATUSES, Claim, STATUS_LABELS } from '../../core/models';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { MarketFilter } from '../../shared/market-filter';
import { Pager } from '../../shared/pager';
import { StatusBadge } from '../../shared/status-badge';

const PAGE_SIZE = 20;

@Component({
  selector: 'app-claims-queue',
  imports: [RouterLink, DatePipe, AmountPipe, MarketFilter, StatusBadge, Pager, Icon],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">Claims</p>
        <h1>Claims queue</h1>
        <p class="muted">Incoming and in-progress claims in your authorised markets.</p>
      </div>
    </header>

    <section class="card">
      <div class="toolbar">
        <app-market-filter [markets]="auth.user()?.authorisedMarkets ?? []" [(value)]="market" />
        <label class="filter"><span>Status</span>
          <select class="select" (change)="set(status, $any($event.target).value)">
            <option value="">All statuses</option>
            @for (s of statuses; track s) { <option [value]="s" [selected]="status() === s">{{ labels[s] }}</option> }
          </select>
        </label>
        <label class="filter"><span>Assignment</span>
          <select class="select" (change)="set(assignedTo, $any($event.target).value)">
            <option value="" [selected]="assignedTo() === ''">Anyone</option>
            <option value="unassigned" [selected]="assignedTo() === 'unassigned'">Unassigned</option>
            @if (auth.isOfficer()) { <option value="me" [selected]="assignedTo() === 'me'">Assigned to me</option> }
          </select>
        </label>
        <label class="filter grow"><span>Search</span><input class="input" placeholder="Claim reference or claimant name" [value]="search()" (change)="set(search, $any($event.target).value)" (keyup.enter)="set(search, $any($event.target).value)" /></label>
      </div>

      @if (error(); as e) { <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span><button class="btn btn-secondary btn-sm alert-cta" (click)="load()">Retry</button></div> }

      <div class="table-wrap">
        <table class="table table-hover">
          <thead><tr><th>Reference</th><th>Claimant</th><th class="hide-sm">Type</th><th class="hide-sm">Market</th><th class="num">Claimed</th><th>Status</th><th class="hide-md">Assigned to</th><th class="hide-md">Submitted</th></tr></thead>
          <tbody>
            @if (loading()) {
              <tr><td colspan="8" class="empty">Loading claims…</td></tr>
            } @else {
              @for (c of rows(); track c.id) {
                <tr [routerLink]="['/staff/claims', c.id]" tabindex="0">
                  <td><strong class="mono">{{ c.claimNumber }}</strong></td>
                  <td>{{ c.claimant?.fullName }}</td>
                  <td class="hide-sm">{{ c.claimType }}</td>
                  <td class="hide-sm"><span class="market-chip">{{ c.market.code }}</span></td>
                  <td class="num">{{ c.claimedAmount | amount: c.currencyCode }}</td>
                  <td><app-status-badge [status]="c.status" /></td>
                  <td class="hide-md">@if (c.assignedOfficer) { {{ c.assignedOfficer.fullName }} } @else { <span class="tag tag-warn">Unassigned</span> }</td>
                  <td class="hide-md muted">{{ c.submittedAt | date: 'd MMM y' }}</td>
                </tr>
              } @empty {
                <tr><td colspan="8" class="empty">No claims match these filters.</td></tr>
              }
            }
          </tbody>
        </table>
      </div>
      <app-pager [page]="page()" [pageSize]="pageSize" [total]="total()" (pageChange)="page.set($event)" />
    </section>`,
})
export class ClaimsQueue {
  protected readonly auth = inject(AuthState);
  private readonly api = inject(ClaimsApi);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly statuses = ALL_STATUSES;
  protected readonly labels = STATUS_LABELS;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly market = signal('');
  protected readonly status = signal(this.params.get('status') ?? '');
  protected readonly assignedTo = signal(this.params.get('assignedTo') ?? '');
  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly rows = signal<Claim[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<ApiError | null>(null);

  constructor() {
    effect(() => {
      this.market(); this.status(); this.assignedTo(); this.search(); this.page();
      this.load();
    });
  }

  /** Changing a filter returns to page 1. Filtering and scoping are done by the backend. */
  protected set(target: WritableSignal<string>, value: string) { target.set(value.trim()); this.page.set(1); }

  load() {
    this.loading.set(true);
    this.error.set(null);
    this.api.list({
      market: this.market() || undefined, status: this.status() || undefined, assignedTo: this.assignedTo() || undefined,
      search: this.search() || undefined, page: this.page(), pageSize: PAGE_SIZE,
    }).subscribe({
      next: (r) => { this.rows.set(r.items); this.total.set(r.totalCount); this.loading.set(false); },
      error: (e) => { this.error.set(toApiError(e)); this.loading.set(false); },
    });
  }
}
