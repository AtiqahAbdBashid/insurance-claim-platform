import { Component, computed, inject, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { ClaimStatus } from '../../core/models';
import { MockDataService } from '../../core/mock/mock-data.service';
import { ActivityTimeline } from '../../shared/activity-timeline';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { StatusBadge } from '../../shared/status-badge';
import { ToastService } from '../../shared/toast';

const STEPS = ['Submitted', 'Under review', 'Decision', 'Settled'];
const STEP_INDEX: Record<ClaimStatus, number> = {
  Submitted: 0, UnderReview: 1, PendingInformation: 1, Approved: 2, Rejected: 2, Settled: 3, Withdrawn: 0,
};

@Component({
  selector: 'app-claimant-claim-detail',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge, ActivityTimeline],
  template: `
    <a class="back-link" routerLink="/claimant"><app-icon name="arrow-left" />My claims</a>
    @if (claim(); as c) {
      <header class="page-header">
        <div>
          <p class="eyebrow">{{ c.claimType }} claim</p>
          <h1>{{ c.claimNumber }}</h1>
          <p class="muted">Policy {{ c.policyNumber }} · Submitted {{ c.submittedAt | date: 'd MMM y' }}</p>
        </div>
        <app-status-badge [status]="c.status" />
      </header>

      @if (c.status !== 'Withdrawn') {
        <ol class="stepper">
          @for (s of steps; track s; let i = $index) {
            <li [class.done]="i < stepIndex()" [class.current]="i === stepIndex()" [class.rejected]="c.status === 'Rejected' && i === 2">
              <span class="step-dot">@if (i < stepIndex()) { <app-icon name="check" [size]="14" /> } @else { {{ i + 1 }} }</span>
              <span>{{ c.status === 'Rejected' && i === 2 ? 'Rejected' : s }}</span>
            </li>
          }
        </ol>
      }

      <div class="detail-grid">
        <div class="stack">
          @if (c.status === 'PendingInformation') {
            <section class="card card-accent">
              <div class="card-header"><h2><app-icon name="info" />Information requested</h2></div>
              <blockquote class="request">{{ lastRequest() }}</blockquote>
              <label class="field"><span>Your response</span><textarea class="input" rows="4" maxlength="2000" placeholder="Type your response (text only, up to 2,000 characters)."></textarea></label>
              <div class="form-actions"><button class="btn btn-primary" (click)="respond()"><app-icon name="send" />Send response</button></div>
            </section>
          }

          @if (c.decisionExplanation) {
            <section class="card decision" [attr.data-outcome]="c.status === 'Rejected' ? 'rejected' : 'approved'">
              <div class="card-header"><h2><app-icon [name]="c.status === 'Rejected' ? 'x' : 'check'" />{{ c.status === 'Rejected' ? 'Claim not approved' : 'Claim approved' }}</h2>
                @if (c.status === 'Settled') { <span class="tag tag-success">Paid</span> }</div>
              @if (c.approvedAmount) {
                <div class="decision-amount"><span class="muted small">Approved amount</span><strong>{{ c.approvedAmount | amount: c.currencyCode }}</strong></div>
              }
              <p>{{ c.decisionExplanation }}</p>
            </section>
          }

          <section class="card">
            <div class="card-header"><h2>Timeline</h2></div>
            <app-activity-timeline [activities]="timeline()" />
          </section>
        </div>

        <aside class="card summary">
          <h2>Claim summary</h2>
          <dl class="kv">
            <dt>Amount claimed</dt><dd class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</dd>
            <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
            <dt>Market</dt><dd>{{ marketName() }}</dd>
            <dt>Type</dt><dd>{{ c.claimType }}</dd>
          </dl>
          <h3>Description</h3>
          <p class="muted">{{ c.description }}</p>
          @if (canWithdraw()) {
            <button class="btn btn-ghost btn-danger-text btn-block" (click)="withdraw()">Withdraw claim</button>
          }
        </aside>
      </div>
    } @else {
      <div class="card empty-state"><h2>Claim not found</h2><p class="muted">This claim doesn’t exist or isn’t available to you.</p><a class="btn btn-secondary" routerLink="/claimant">Back to my claims</a></div>
    }`,
})
export class ClaimantClaimDetail {
  readonly id = input.required<string>();
  private readonly data = inject(MockDataService);
  private readonly session = inject(DemoSessionService);
  private readonly toast = inject(ToastService);

  protected readonly steps = STEPS;
  protected readonly claim = computed(() => this.data.claimForClaimant(this.id(), this.session.user().id));
  protected readonly timeline = computed(() => (this.claim() ? this.data.publicActivities(this.claim()!) : []));
  protected readonly stepIndex = computed(() => STEP_INDEX[this.claim()?.status ?? 'Submitted']);
  protected readonly marketName = computed(() => this.data.market(this.claim()?.marketCode ?? '')?.name);
  protected readonly lastRequest = computed(() => [...(this.claim()?.activities ?? [])].reverse().find((a) => a.action === 'InformationRequested')?.notes);
  protected readonly canWithdraw = computed(() => ['Submitted', 'UnderReview', 'PendingInformation'].includes(this.claim()?.status ?? ''));

  protected respond(): void { this.toast.show('Your response would be sent to the claims team.'); }
  protected withdraw(): void { this.toast.show('Withdrawal is not saved in the UI prototype.'); }
}
