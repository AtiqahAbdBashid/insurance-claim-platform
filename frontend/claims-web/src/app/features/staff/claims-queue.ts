import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { ClaimStatus, STATUS_LABELS } from '../../core/models';
import { MockDataService } from '../../core/mock/mock-data.service';
import { AmountPipe } from '../../shared/amount.pipe';
import { MarketFilter } from '../../shared/market-filter';
import { StatusBadge } from '../../shared/status-badge';

@Component({
  selector: 'app-claims-queue',
  imports: [RouterLink, DatePipe, AmountPipe, MarketFilter, StatusBadge],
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
        <app-market-filter [markets]="session.user().authorisedMarkets" [(value)]="market" />
        <label class="filter"><span>Status</span>
          <select class="select" (change)="status.set($any($event.target).value)">
            <option value="">All statuses</option>
            @for (s of statuses; track s) { <option [value]="s">{{ labels[s] }}</option> }
          </select>
        </label>
        <label class="filter"><span>Assignment</span>
          <select class="select" (change)="assignment.set($any($event.target).value)">
            <option value="">Anyone</option>
            <option value="unassigned">Unassigned</option>
            @if (!session.isManager()) { <option value="mine">Assigned to me</option> }
          </select>
        </label>
        <label class="filter grow"><span>Search</span><input class="input" placeholder="Claim reference or claimant" (input)="search.set($any($event.target).value)" /></label>
      </div>

      <div class="table-wrap">
        <table class="table table-hover">
          <thead><tr><th>Reference</th><th>Claimant</th><th class="hide-sm">Type</th><th class="hide-sm">Market</th><th class="num">Claimed</th><th>Status</th><th class="hide-md">Assigned to</th><th class="hide-md">Submitted</th></tr></thead>
          <tbody>
            @for (c of rows(); track c.id) {
              <tr [routerLink]="['/staff/claims', c.id]" tabindex="0">
                <td><strong class="mono">{{ c.claimNumber }}</strong></td>
                <td>{{ name(c.claimantId) }}</td>
                <td class="hide-sm">{{ c.claimType }}</td>
                <td class="hide-sm"><span class="market-chip">{{ c.marketCode }}</span></td>
                <td class="num">{{ c.claimedAmount | amount: c.currencyCode }}</td>
                <td><app-status-badge [status]="c.status" /></td>
                <td class="hide-md">@if (c.assignedOfficerId) { {{ name(c.assignedOfficerId) }} } @else { <span class="tag tag-warn">Unassigned</span> }</td>
                <td class="hide-md muted">{{ c.submittedAt | date: 'd MMM y' }}</td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="empty">No claims match these filters.</td></tr>
            }
          </tbody>
        </table>
      </div>
      <p class="footnote">{{ rows().length }} of {{ all().length }} claims</p>
    </section>`,
})
export class ClaimsQueue {
  protected readonly session = inject(DemoSessionService);
  private readonly data = inject(MockDataService);
  protected readonly labels = STATUS_LABELS;
  protected readonly statuses = Object.keys(STATUS_LABELS) as ClaimStatus[];

  protected readonly market = signal('');
  protected readonly status = signal('');
  protected readonly assignment = signal('');
  protected readonly search = signal('');

  protected readonly all = computed(() => this.data.claimsInMarkets(this.session.user().authorisedMarkets));
  protected readonly rows = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.all().filter(
      (c) =>
        (!this.market() || c.marketCode === this.market()) &&
        (!this.status() || c.status === this.status()) &&
        (this.assignment() !== 'unassigned' || !c.assignedOfficerId) &&
        (this.assignment() !== 'mine' || c.assignedOfficerId === this.session.user().id) &&
        (!q || c.claimNumber.toLowerCase().includes(q) || this.name(c.claimantId).toLowerCase().includes(q)),
    );
  });

  protected name(id: string): string { return this.data.user(id)?.fullName ?? ''; }
}
