import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, Observable } from 'rxjs';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { ReferenceApi } from '../../core/api/reference-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { Claim, ClaimActivity, Officer } from '../../core/models';
import { ActivityTimeline } from '../../shared/activity-timeline';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { StatusBadge } from '../../shared/status-badge';
import { ToastService } from '../../shared/toast';

type Panel = 'approve' | 'reject' | 'request';

/**
 * Action panels are shown from role, assignment and status as a usability hint only.
 * The backend decides; every outcome (success, 400, 403, 409) is shown and the claim is reloaded.
 */
@Component({
  selector: 'app-claim-assessment',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge, ActivityTimeline, FormsModule],
  template: `
    <a class="back-link" routerLink="/staff/queue"><app-icon name="arrow-left" />Claims queue</a>
    @if (loading() && !claim()) {
      <div class="card empty">Loading claim…</div>
    } @else if (notFound()) {
      <div class="card empty-state"><h2>Claim not found</h2><p class="muted">This claim doesn’t exist or is outside your authorised markets.</p><a class="btn btn-secondary" routerLink="/staff/queue">Back to queue</a></div>
    } @else if (claim(); as c) {
      <header class="page-header">
        <div>
          <p class="eyebrow">{{ c.claimType }} claim · {{ c.market.name }}</p>
          <h1 class="mono">{{ c.claimNumber }}</h1>
          <p class="muted">{{ c.claimant?.fullName }} · Policy {{ c.policyNumber }} · Submitted {{ c.submittedAt | date: 'd MMM y, HH:mm' }}</p>
        </div>
        <app-status-badge [status]="c.status" />
      </header>

      @if (error(); as e) {
        <div class="alert" [class.alert-warn]="e.conflict" [class.alert-error]="!e.conflict" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span></div>
      }

      <div class="detail-grid detail-grid-wide">
        <div class="stack">
          <section class="card">
            <div class="card-header"><h2>Claim details</h2><span class="muted small">Version {{ c.version }}</span></div>
            <dl class="kv kv-grid">
              <dt>Amount claimed</dt><dd class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</dd>
              <dt>Approved amount</dt><dd class="amount">{{ c.approvedAmount | amount: c.currencyCode }}</dd>
              <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
              <dt>Assigned officer</dt><dd>{{ c.assignedOfficer?.fullName ?? 'Unassigned' }}</dd>
            </dl>
            <h3>Description</h3>
            <p>{{ c.description }}</p>
          </section>
          <section class="card">
            <div class="card-header"><h2>Activity & audit trail</h2><span class="muted small">Includes internal entries</span></div>
            <app-activity-timeline [activities]="activities()" />
          </section>
        </div>

        <aside class="stack">
          @if (auth.isManager() && isOpen(c)) {
            <section class="card">
              <div class="card-header"><h2><app-icon name="users" />{{ c.assignedOfficer ? 'Reassign' : 'Assign officer' }}</h2></div>
              <label class="field"><span>Officer ({{ c.market.code }})</span>
                <select class="select" [(ngModel)]="selectedOfficer" name="officer">
                  <option value="" disabled>Select an officer</option>
                  @for (o of officers(); track o.id) { <option [value]="o.id" [disabled]="o.id === c.assignedOfficer?.id">{{ o.fullName }}{{ o.id === c.assignedOfficer?.id ? ' (current)' : '' }}</option> }
                </select>
              </label>
              <button class="btn btn-secondary btn-block" [disabled]="busy() || !selectedOfficer" (click)="assign(c, selectedOfficer)">{{ c.assignedOfficer ? 'Reassign claim' : 'Assign claim' }}</button>
            </section>
          }

          @if (auth.isOfficer() && c.status === 'Submitted') {
            <section class="card">
              <div class="card-header"><h2>Unassigned claim</h2></div>
              <p class="muted">Take ownership to start the assessment.</p>
              <button class="btn btn-primary btn-block" [disabled]="busy()" (click)="assign(c, auth.user()!.id)">Assign to me</button>
            </section>
          }

          @if (isAssignee() && c.status === 'UnderReview') {
            <section class="card">
              <div class="card-header"><h2>Assessment decision</h2></div>
              <div class="segmented segmented-block">
                <button [class.active]="panel() === 'approve'" (click)="panel.set('approve')">Approve</button>
                <button [class.active]="panel() === 'reject'" (click)="panel.set('reject')">Reject</button>
                <button [class.active]="panel() === 'request'" (click)="panel.set('request')">Request info</button>
              </div>
              @switch (panel()) {
                @case ('approve') {
                  <label class="field"><span>Approved amount</span>
                    <span class="input-group"><span class="input-addon">{{ c.currencyCode }}</span><input class="input" inputmode="decimal" [(ngModel)]="approvedAmount" name="approvedAmount" /></span>
                    @if (fieldError('approvedAmount'); as m) { <small class="field-error">{{ m }}</small> } @else { <small class="hint">Up to {{ c.claimedAmount | amount: c.currencyCode }}.</small> }</label>
                  <label class="field"><span>Explanation to claimant <span class="tag">Visible to claimant</span></span><textarea class="input" rows="3" maxlength="2000" [(ngModel)]="explanation" name="explanation" placeholder="Shown to the claimant with the decision."></textarea></label>
                  <label class="field field-internal"><span><app-icon name="lock" [size]="14" />Internal notes <span class="tag tag-internal">Staff only</span></span><textarea class="input" rows="3" maxlength="2000" [(ngModel)]="internalNotes" name="internalNotes" placeholder="Never shown to the claimant."></textarea></label>
                  <button class="btn btn-success btn-block" [disabled]="busy() || !approvedAmount.trim()" (click)="approve(c)"><app-icon name="check" />Approve claim</button>
                }
                @case ('reject') {
                  <label class="field"><span>Explanation to claimant <span class="tag">Required · visible</span></span><textarea class="input" rows="3" maxlength="2000" [(ngModel)]="explanation" name="rejectExplanation" placeholder="Reason shown to the claimant."></textarea>
                    @if (fieldError('decisionExplanation'); as m) { <small class="field-error">{{ m }}</small> }</label>
                  <label class="field field-internal"><span><app-icon name="lock" [size]="14" />Internal notes <span class="tag tag-internal">Staff only</span></span><textarea class="input" rows="3" maxlength="2000" [(ngModel)]="internalNotes" name="rejectNotes"></textarea></label>
                  <button class="btn btn-danger btn-block" [disabled]="busy() || !explanation.trim()" (click)="reject(c)"><app-icon name="x" />Reject claim</button>
                }
                @case ('request') {
                  <label class="field"><span>Question for the claimant</span><textarea class="input" rows="4" maxlength="2000" [(ngModel)]="question" name="question" placeholder="What information do you need?"></textarea></label>
                  <button class="btn btn-secondary btn-block" [disabled]="busy() || !question.trim()" (click)="requestInfo(c)"><app-icon name="send" />Send request</button>
                }
              }
            </section>
          }

          @if (c.status === 'PendingInformation') {
            <section class="card card-muted"><div class="card-header"><h2><app-icon name="clock" />Waiting on claimant</h2></div><p class="muted">The claim returns to review when the claimant responds.</p></section>
          }

          @if (c.status === 'Approved' && (isAssignee() || auth.isManager())) {
            <section class="card">
              <div class="card-header"><h2><app-icon name="coins" />Settlement</h2></div>
              <div class="decision-amount"><span class="muted small">Approved unpaid liability</span><strong>{{ c.approvedAmount | amount: c.currencyCode }}</strong></div>
              <button class="btn btn-primary btn-block" [disabled]="busy()" (click)="settle(c)">Mark as settled</button>
            </section>
          }

          @if (auth.isOfficer() && !isAssignee() && c.assignedOfficer && isOpen(c)) {
            <section class="card card-muted"><p class="muted">Assigned to {{ c.assignedOfficer.fullName }}. Only the assigned officer can act on this claim.</p></section>
          }

          @if (c.status === 'Settled' || c.status === 'Rejected' || c.status === 'Withdrawn') {
            <section class="card card-muted"><div class="card-header"><h2>Closed</h2></div><p class="muted">This claim is in a final state. No further actions are available.</p>
              @if (c.decisionExplanation) { <h3>Explanation given to claimant</h3><p>{{ c.decisionExplanation }}</p> }</section>
          }
        </aside>
      </div>
    } @else if (error(); as e) {
      <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span><button class="btn btn-secondary btn-sm alert-cta" (click)="load()">Retry</button></div>
    }`,
})
export class ClaimAssessment {
  readonly id = input.required<string>();
  protected readonly auth = inject(AuthState);
  private readonly api = inject(ClaimsApi);
  private readonly reference = inject(ReferenceApi);
  private readonly toast = inject(ToastService);

  protected readonly claim = signal<Claim | null>(null);
  protected readonly activities = signal<ClaimActivity[]>([]);
  protected readonly officers = signal<Officer[]>([]);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly panel = signal<Panel>('approve');
  protected selectedOfficer = '';
  protected approvedAmount = '';
  protected explanation = '';
  protected internalNotes = '';
  protected question = '';

  protected readonly isAssignee = computed(() => !!this.claim()?.assignedOfficer && this.claim()?.assignedOfficer?.id === this.auth.user()?.id);
  protected isOpen(c: Claim) { return c.status === 'Submitted' || c.status === 'UnderReview' || c.status === 'PendingInformation'; }
  protected fieldError(field: string) { return this.error()?.fieldErrors[field]?.[0] ?? null; }

  constructor() { effect(() => { this.id(); this.load(); }); }

  load() {
    this.loading.set(true);
    forkJoin({ claim: this.api.get(this.id()), activities: this.api.activities(this.id()) }).subscribe({
      next: (r) => {
        this.claim.set(r.claim); this.activities.set(r.activities); this.notFound.set(false); this.loading.set(false);
        if (!this.approvedAmount) this.approvedAmount = r.claim.claimedAmount;
        if (this.auth.isManager() && this.officers().length === 0)
          this.reference.officers(r.claim.market.code).subscribe({ next: (o) => this.officers.set(o), error: (e) => this.error.set(toApiError(e)) });
      },
      error: (e) => { const err = toApiError(e); this.notFound.set(err.status === 404); if (err.status !== 404) this.error.set(err); this.loading.set(false); },
    });
  }

  protected assign(c: Claim, officerId: string) { this.run(this.api.assign(c, officerId), 'Claim assigned.', () => (this.selectedOfficer = '')); }
  protected requestInfo(c: Claim) { this.run(this.api.requestInformation(c, this.question.trim()), 'Information request sent.', () => (this.question = '')); }
  protected approve(c: Claim) { this.run(this.api.approve(c, this.approvedAmount.trim(), this.explanation.trim(), this.internalNotes.trim()), 'Claim approved.', () => this.resetDecision()); }
  protected reject(c: Claim) { this.run(this.api.reject(c, this.explanation.trim(), this.internalNotes.trim()), 'Claim rejected.', () => this.resetDecision()); }
  protected settle(c: Claim) {
    if (!confirm(`Mark ${c.claimNumber} as settled for ${c.currencyCode} ${c.approvedAmount}?`)) return;
    this.run(this.api.settle(c), 'Claim settled.');
  }

  private resetDecision() { this.explanation = ''; this.internalNotes = ''; this.approvedAmount = ''; }

  /** One in-flight action; never retried automatically. 409 and 404 reload the latest state for the user to review. */
  private run(action: Observable<Claim>, success: string, onSuccess?: () => void) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    action.subscribe({
      next: () => { onSuccess?.(); this.toast.show(success); this.busy.set(false); this.load(); },
      error: (e) => { const err = toApiError(e); this.error.set(err); this.busy.set(false); if (err.conflict || err.status === 404 || err.status === 403) this.load(); },
    });
  }
}
