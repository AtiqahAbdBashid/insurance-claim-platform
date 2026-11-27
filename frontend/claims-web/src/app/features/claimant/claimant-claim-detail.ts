import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, Observable } from 'rxjs';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { Claim, ClaimActivity, ClaimStatus } from '../../core/models';
import { ActivityTimeline } from '../../shared/activity-timeline';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { StatusBadge } from '../../shared/status-badge';
import { ToastService } from '../../shared/toast';

const STEPS = ['Submitted', 'Under review', 'Decision', 'Settled'];
const STEP_INDEX: Record<ClaimStatus, number> = { Submitted: 0, UnderReview: 1, PendingInformation: 1, Approved: 2, Rejected: 2, Settled: 3, Withdrawn: 0 };

@Component({
  selector: 'app-claimant-claim-detail',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge, ActivityTimeline, FormsModule],
  template: `
    <a class="back-link" routerLink="/claimant"><app-icon name="arrow-left" />My claims</a>
    @if (loading() && !claim()) {
      <div class="card empty">Loading claim…</div>
    } @else if (notFound()) {
      <div class="card empty-state"><h2>Claim not found</h2><p class="muted">This claim doesn’t exist or isn’t available to you.</p><a class="btn btn-secondary" routerLink="/claimant">Back to my claims</a></div>
    } @else if (claim(); as c) {
      <header class="page-header">
        <div>
          <p class="eyebrow">{{ c.claimType }} claim</p>
          <h1>{{ c.claimNumber }}</h1>
          <p class="muted">Policy {{ c.policyNumber }} · Submitted {{ c.submittedAt | date: 'd MMM y' }}</p>
        </div>
        <app-status-badge [status]="c.status" />
      </header>

      @if (error(); as e) {
        <div class="alert" [class.alert-warn]="e.conflict" [class.alert-error]="!e.conflict" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span></div>
      }

      @if (c.status !== 'Withdrawn') {
        <ol class="stepper">
          @for (s of steps; track s; let i = $index) {
            <li [class.done]="i < stepIndex()" [class.current]="i === stepIndex()" [class.rejected]="c.status === 'Rejected' && i === 2">
              <span class="step-dot">@if (i < stepIndex()) { <app-icon name="check" [size]="14" /> } @else { {{ i + 1 }} }</span>
              <span>{{ c.status === 'Rejected' && i === 2 ? 'Not approved' : s }}</span>
            </li>
          }
        </ol>
      }

      <div class="detail-grid">
        <div class="stack">
          @if (c.status === 'PendingInformation') {
            <section class="card card-accent">
              <div class="card-header"><h2><app-icon name="info" />Information requested</h2></div>
              @if (lastRequest()) { <blockquote class="request">{{ lastRequest() }}</blockquote> }
              <label class="field"><span>Your response</span><textarea class="input" rows="4" maxlength="2000" [(ngModel)]="response" name="response" placeholder="Type your response (text only, up to 2,000 characters)."></textarea>
                @if (error()?.fieldErrors?.['message']?.[0]; as m) { <small class="field-error">{{ m }}</small> }</label>
              <div class="form-actions"><button class="btn btn-primary" [disabled]="busy() || !response.trim()" (click)="respond(c)"><app-icon name="send" />{{ busy() ? 'Sending…' : 'Send response' }}</button></div>
            </section>
          }

          @if (c.decisionExplanation || c.status === 'Approved' || c.status === 'Settled' || c.status === 'Rejected') {
            <section class="card decision" [attr.data-outcome]="c.status === 'Rejected' ? 'rejected' : 'approved'">
              <div class="card-header"><h2><app-icon [name]="c.status === 'Rejected' ? 'x' : 'check'" />{{ c.status === 'Rejected' ? 'Claim not approved' : 'Claim approved' }}</h2>
                @if (c.status === 'Settled') { <span class="tag tag-success">Paid {{ c.settledAt | date: 'd MMM y' }}</span> }</div>
              @if (c.approvedAmount) {
                <div class="decision-amount"><span class="muted small">Approved amount</span><strong>{{ c.approvedAmount | amount: c.currencyCode }}</strong></div>
              }
              @if (c.decisionExplanation) { <p>{{ c.decisionExplanation }}</p> }
              @if (c.decidedAt) { <p class="muted small">Decided {{ c.decidedAt | date: 'd MMM y, HH:mm' }}</p> }
            </section>
          }

          <section class="card">
            <div class="card-header"><h2>Timeline</h2></div>
            <app-activity-timeline [activities]="activities()" />
          </section>
        </div>

        <aside class="card summary">
          <h2>Claim summary</h2>
          <dl class="kv">
            <dt>Amount claimed</dt><dd class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</dd>
            <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
            <dt>Market</dt><dd>{{ c.market.name }}</dd>
            <dt>Type</dt><dd>{{ c.claimType }}</dd>
          </dl>
          <h3>Description</h3>
          <p class="muted">{{ c.description }}</p>
          @if (canWithdraw()) {
            <button class="btn btn-ghost btn-danger-text btn-block" [disabled]="busy()" (click)="withdraw(c)">Withdraw claim</button>
          }
        </aside>
      </div>
    } @else if (error(); as e) {
      <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span><button class="btn btn-secondary btn-sm alert-cta" (click)="load()">Retry</button></div>
    }`,
})
export class ClaimantClaimDetail {
  readonly id = input.required<string>();
  private readonly api = inject(ClaimsApi);
  private readonly toast = inject(ToastService);

  protected readonly steps = STEPS;
  protected readonly claim = signal<Claim | null>(null);
  protected readonly activities = signal<ClaimActivity[]>([]);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected response = '';

  protected readonly stepIndex = computed(() => STEP_INDEX[this.claim()?.status ?? 'Submitted']);
  protected readonly lastRequest = computed(() => [...this.activities()].reverse().find((a) => a.action === 'InformationRequested')?.notes);
  protected readonly canWithdraw = computed(() => ['Submitted', 'UnderReview', 'PendingInformation'].includes(this.claim()?.status ?? ''));

  constructor() { effect(() => { this.id(); this.load(); }); }

  load() {
    this.loading.set(true);
    forkJoin({ claim: this.api.get(this.id()), activities: this.api.activities(this.id()) }).subscribe({
      next: (r) => { this.claim.set(r.claim); this.activities.set(r.activities); this.notFound.set(false); this.loading.set(false); },
      error: (e) => { const err = toApiError(e); this.notFound.set(err.status === 404); if (err.status !== 404) this.error.set(err); this.loading.set(false); },
    });
  }

  protected respond(c: Claim) {
    this.run(this.api.respond(c, this.response.trim()), 'Your response has been sent to the claims team.', () => (this.response = ''));
  }

  protected withdraw(c: Claim) {
    if (!confirm(`Withdraw claim ${c.claimNumber}? This cannot be undone.`)) return;
    this.run(this.api.withdraw(c), 'Your claim has been withdrawn.');
  }

  /** One in-flight action at a time; on any outcome the latest claim and timeline are reloaded. 409 is never retried. */
  private run(action: Observable<Claim>, success: string, onSuccess?: () => void) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    action.subscribe({
      next: () => { onSuccess?.(); this.toast.show(success); this.busy.set(false); this.load(); },
      error: (e) => { const err = toApiError(e); this.error.set(err); this.busy.set(false); if (err.conflict || err.status === 404) this.load(); },
    });
  }
}
