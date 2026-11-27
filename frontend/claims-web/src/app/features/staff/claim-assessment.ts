import { Component, computed, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { MockDataService } from '../../core/mock/mock-data.service';
import { ActivityTimeline } from '../../shared/activity-timeline';
import { AmountPipe } from '../../shared/amount.pipe';
import { Icon } from '../../shared/icon';
import { StatusBadge } from '../../shared/status-badge';
import { ToastService } from '../../shared/toast';

type Panel = 'approve' | 'reject' | 'request';

@Component({
  selector: 'app-claim-assessment',
  imports: [RouterLink, DatePipe, AmountPipe, Icon, StatusBadge, ActivityTimeline],
  template: `
    <a class="back-link" routerLink="/staff/queue"><app-icon name="arrow-left" />Claims queue</a>
    @if (claim(); as c) {
      <header class="page-header">
        <div>
          <p class="eyebrow">{{ c.claimType }} claim · {{ marketName() }}</p>
          <h1 class="mono">{{ c.claimNumber }}</h1>
          <p class="muted">{{ claimant()?.fullName }} · Policy {{ c.policyNumber }} · Submitted {{ c.submittedAt | date: 'd MMM y, HH:mm' }}</p>
        </div>
        <app-status-badge [status]="c.status" />
      </header>

      <div class="detail-grid detail-grid-wide">
        <div class="stack">
          <section class="card">
            <div class="card-header"><h2>Claim details</h2></div>
            <dl class="kv kv-grid">
              <dt>Amount claimed</dt><dd class="amount">{{ c.claimedAmount | amount: c.currencyCode }}</dd>
              <dt>Approved amount</dt><dd class="amount">{{ c.approvedAmount | amount: c.currencyCode }}</dd>
              <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
              <dt>Assigned officer</dt><dd>{{ officer()?.fullName ?? 'Unassigned' }}</dd>
            </dl>
            <h3>Description</h3>
            <p>{{ c.description }}</p>
          </section>
          <section class="card">
            <div class="card-header"><h2>Activity & audit trail</h2><span class="muted small">Includes internal entries</span></div>
            <app-activity-timeline [activities]="c.activities" />
          </section>
        </div>

        <aside class="stack">
          @if (session.isManager() && (c.status === 'Submitted' || c.status === 'UnderReview' || c.status === 'PendingInformation')) {
            <section class="card">
              <div class="card-header"><h2><app-icon name="users" />{{ c.assignedOfficerId ? 'Reassign' : 'Assign officer' }}</h2></div>
              <label class="field"><span>Officer ({{ c.marketCode }})</span>
                <select class="select">
                  @for (o of officers(); track o.id) { <option [selected]="o.id === c.assignedOfficerId">{{ o.fullName }}</option> }
                </select>
              </label>
              <button class="btn btn-secondary btn-block" (click)="act(c.assignedOfficerId ? 'Reassignment' : 'Assignment')">{{ c.assignedOfficerId ? 'Reassign claim' : 'Assign claim' }}</button>
            </section>
          }

          @if (!session.isManager() && c.status === 'Submitted') {
            <section class="card">
              <div class="card-header"><h2>Unassigned claim</h2></div>
              <p class="muted">Take ownership to start the assessment.</p>
              <button class="btn btn-primary btn-block" (click)="act('Self-assignment')">Assign to me</button>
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
                    <span class="input-group"><span class="input-addon">{{ c.currencyCode }}</span><input class="input" inputmode="decimal" [value]="c.claimedAmount" /></span>
                    <small class="hint">Up to {{ c.claimedAmount | amount: c.currencyCode }}.</small></label>
                  <label class="field"><span>Explanation to claimant <span class="tag">Visible to claimant</span></span><textarea class="input" rows="3" placeholder="Shown to the claimant with the decision."></textarea></label>
                  <label class="field field-internal"><span><app-icon name="lock" [size]="14" />Internal notes <span class="tag tag-internal">Staff only</span></span><textarea class="input" rows="3" placeholder="Never shown to the claimant."></textarea></label>
                  <button class="btn btn-success btn-block" (click)="act('Approval')"><app-icon name="check" />Approve claim</button>
                }
                @case ('reject') {
                  <label class="field"><span>Explanation to claimant <span class="tag">Required · visible</span></span><textarea class="input" rows="3" placeholder="Reason shown to the claimant."></textarea></label>
                  <label class="field field-internal"><span><app-icon name="lock" [size]="14" />Internal notes <span class="tag tag-internal">Staff only</span></span><textarea class="input" rows="3"></textarea></label>
                  <button class="btn btn-danger btn-block" (click)="act('Rejection')"><app-icon name="x" />Reject claim</button>
                }
                @case ('request') {
                  <label class="field"><span>Question for the claimant</span><textarea class="input" rows="4" maxlength="2000" placeholder="What information do you need?"></textarea></label>
                  <button class="btn btn-secondary btn-block" (click)="act('Information request')"><app-icon name="send" />Send request</button>
                }
              }
            </section>
          }

          @if (c.status === 'PendingInformation') {
            <section class="card card-muted"><div class="card-header"><h2><app-icon name="clock" />Waiting on claimant</h2></div><p class="muted">The claim returns to review when the claimant responds.</p></section>
          }

          @if (c.status === 'Approved' && (isAssignee() || session.isManager())) {
            <section class="card">
              <div class="card-header"><h2><app-icon name="coins" />Settlement</h2></div>
              <div class="decision-amount"><span class="muted small">Approved unpaid liability</span><strong>{{ c.approvedAmount | amount: c.currencyCode }}</strong></div>
              <button class="btn btn-primary btn-block" (click)="act('Settlement')">Mark as settled</button>
            </section>
          }

          @if (!isAssignee() && !session.isManager() && c.assignedOfficerId && c.status === 'UnderReview') {
            <section class="card card-muted"><p class="muted">Assigned to {{ officer()?.fullName }}. Only the assigned officer can decide this claim.</p></section>
          }

          @if (c.status === 'Settled' || c.status === 'Rejected' || c.status === 'Withdrawn') {
            <section class="card card-muted"><div class="card-header"><h2>Closed</h2></div><p class="muted">This claim is in a final state. No further actions are available.</p>
              @if (c.decisionExplanation) { <h3>Explanation given to claimant</h3><p>{{ c.decisionExplanation }}</p> }</section>
          }
        </aside>
      </div>
    } @else {
      <div class="card empty-state"><h2>Claim not found</h2><p class="muted">This claim doesn’t exist or is outside your authorised markets.</p><a class="btn btn-secondary" routerLink="/staff/queue">Back to queue</a></div>
    }`,
})
export class ClaimAssessment {
  readonly id = input.required<string>();
  protected readonly session = inject(DemoSessionService);
  private readonly data = inject(MockDataService);
  private readonly toast = inject(ToastService);
  protected readonly panel = signal<Panel>('approve');

  protected readonly claim = computed(() => this.data.claimForStaff(this.id(), this.session.user().authorisedMarkets));
  protected readonly claimant = computed(() => this.data.user(this.claim()?.claimantId));
  protected readonly officer = computed(() => this.data.user(this.claim()?.assignedOfficerId));
  protected readonly officers = computed(() => this.data.officers([this.claim()?.marketCode ?? '']));
  protected readonly marketName = computed(() => this.data.market(this.claim()?.marketCode ?? '')?.name);
  protected readonly isAssignee = computed(() => this.claim()?.assignedOfficerId === this.session.user().id);

  protected act(action: string): void { this.toast.show(`${action} is not saved in the UI prototype.`); }
}
