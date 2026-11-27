import { Component, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivityAction, ClaimActivity, ROLE_LABELS } from '../core/models';

const ACTION_LABELS: Record<ActivityAction, string> = {
  Submitted: 'Claim submitted', Assigned: 'Officer assigned', Reassigned: 'Claim reassigned',
  InformationRequested: 'Information requested', InformationProvided: 'Information provided',
  Approved: 'Claim approved', Rejected: 'Claim rejected', InternalNote: 'Internal assessment note',
  Withdrawn: 'Claim withdrawn', Settled: 'Claim settled',
};

/** Renders exactly what the backend returned. Visibility filtering and identity redaction happen on the server (D21). */
@Component({
  selector: 'app-activity-timeline',
  imports: [DatePipe],
  template: `
    <ol class="timeline">
      @for (a of activities(); track a.id) {
        <li [attr.data-action]="a.action" [class.internal]="a.visibility === 'Internal'">
          <span class="marker"></span>
          <div class="timeline-body">
            <div class="timeline-head">
              <strong>{{ labels[a.action] }}</strong>
              @if (a.visibility === 'Internal') { <span class="tag tag-internal">Internal · staff only</span> }
            </div>
            <div class="muted small">{{ a.actor.displayName }} · {{ roles[a.actor.role] }} · {{ a.occurredAt | date: 'd MMM y, HH:mm' }}</div>
            @if (a.notes) { <p class="timeline-note">{{ a.notes }}</p> }
          </div>
        </li>
      } @empty {
        <li class="muted">No activity yet.</li>
      }
    </ol>`,
})
export class ActivityTimeline {
  readonly activities = input.required<ClaimActivity[]>();
  protected readonly labels = ACTION_LABELS;
  protected readonly roles = ROLE_LABELS;
}
