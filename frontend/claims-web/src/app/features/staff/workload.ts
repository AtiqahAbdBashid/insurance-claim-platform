import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { MockDataService } from '../../core/mock/mock-data.service';
import { AmountPipe } from '../../shared/amount.pipe';
import { MarketFilter } from '../../shared/market-filter';
import { ToastService } from '../../shared/toast';

@Component({
  selector: 'app-workload',
  imports: [RouterLink, DatePipe, AmountPipe, MarketFilter],
  template: `
    <header class="page-header">
      <div>
        <p class="eyebrow">Manager</p>
        <h1>Workload & assignment</h1>
        <p class="muted">Balance open claims across officers in your authorised markets.</p>
      </div>
      <app-market-filter [markets]="session.user().authorisedMarkets" [(value)]="market" />
    </header>

    <div class="dash-grid">
      <section class="card">
        <div class="card-header"><h2>Officer workload</h2><span class="muted small">Open claims by status</span></div>
        <div class="table-wrap">
          <table class="table">
            <thead><tr><th>Officer</th><th>Market</th><th class="num">Under review</th><th class="num">Info requested</th><th class="num">Approved</th><th>Total open</th></tr></thead>
            <tbody>
              @for (w of workload(); track w.id) {
                <tr>
                  <td><span class="avatar avatar-sm">{{ w.initials }}</span> {{ w.name }}</td>
                  <td><span class="market-chip">{{ w.market }}</span></td>
                  <td class="num">{{ w.review }}</td>
                  <td class="num">{{ w.pending }}</td>
                  <td class="num">{{ w.approved }}</td>
                  <td><div class="load"><span class="load-bar"><span [style.width.%]="w.total * 100 / maxLoad()"></span></span><strong>{{ w.total }}</strong></div></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <section class="card">
        <div class="card-header"><h2>Awaiting assignment</h2><span class="tag tag-warn">{{ unassigned().length }}</span></div>
        <div class="assign-list">
          @for (c of unassigned(); track c.id) {
            <div class="assign-row">
              <a [routerLink]="['/staff/claims', c.id]" class="claim-main"><strong class="mono">{{ c.claimNumber }}</strong><small class="muted">{{ c.claimType }} · {{ c.claimedAmount | amount: c.currencyCode }} · {{ c.submittedAt | date: 'd MMM' }}</small></a>
              <select class="select select-sm">
                @for (o of officersFor(c.marketCode); track o.id) { <option>{{ o.fullName }}</option> }
              </select>
              <button class="btn btn-secondary btn-sm" (click)="assign()">Assign</button>
            </div>
          } @empty { <div class="empty">All claims are assigned.</div> }
        </div>
      </section>
    </div>`,
})
export class Workload {
  protected readonly session = inject(DemoSessionService);
  private readonly data = inject(MockDataService);
  private readonly toast = inject(ToastService);
  protected readonly market = signal('');

  private readonly scope = computed(() => (this.market() ? [this.market()] : this.session.user().authorisedMarkets));
  private readonly claims = computed(() => this.data.claimsInMarkets(this.scope()));
  protected readonly unassigned = computed(() => this.claims().filter((c) => c.status === 'Submitted' && !c.assignedOfficerId));
  protected readonly workload = computed(() =>
    this.data.officers(this.scope()).map((o) => {
      const mine = this.claims().filter((c) => c.assignedOfficerId === o.id);
      const n = (s: string) => mine.filter((c) => c.status === s).length;
      const review = n('UnderReview'), pending = n('PendingInformation'), approved = n('Approved');
      return { id: o.id, name: o.fullName, initials: o.fullName.split(' ').map((p) => p[0]).join(''), market: o.marketCode, review, pending, approved, total: review + pending + approved };
    }),
  );
  protected readonly maxLoad = computed(() => Math.max(1, ...this.workload().map((w) => w.total)));

  protected officersFor(market: string) { return this.data.officers([market]); }
  protected assign(): void { this.toast.show('Assignment is not saved in the UI prototype.'); }
}
