import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiError, toApiError } from '../../core/api/api-error';
import { ClaimsApi } from '../../core/api/claims-api.service';
import { ReferenceApi } from '../../core/api/reference-api.service';
import { AuthState } from '../../core/auth/auth-state';
import { ClaimType } from '../../core/models';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast';

@Component({
  selector: 'app-submit-claim',
  imports: [RouterLink, Icon, FormsModule],
  template: `
    <a class="back-link" routerLink="/claimant"><app-icon name="arrow-left" />My claims</a>
    <header class="page-header">
      <div>
        <p class="eyebrow">New claim</p>
        <h1>Submit a claim</h1>
        <p class="muted">Tell us what happened. You can track progress from your dashboard.</p>
      </div>
    </header>

    <form class="card form-card" (ngSubmit)="submit()">
      @if (error(); as e) { <div class="alert alert-error" role="alert"><app-icon name="alert" /><span>{{ e.message }}</span></div> }
      <fieldset class="field">
        <legend>Claim type</legend>
        <div class="segmented">
          @for (t of types; track t) {
            <button type="button" [class.active]="claimType() === t" (click)="claimType.set(t)">{{ t }}</button>
          }
        </div>
      </fieldset>

      <div class="form-grid">
        <label class="field"><span>Policy number</span><input class="input" name="policyNumber" [(ngModel)]="policyNumber" maxlength="30" required />
          @if (fieldError('policyNumber'); as m) { <small class="field-error">{{ m }}</small> }</label>
        <label class="field"><span>Date of incident</span><input class="input" type="date" name="incidentDate" [(ngModel)]="incidentDate" [max]="today" required />
          @if (fieldError('incidentDate'); as m) { <small class="field-error">{{ m }}</small> } @else { <small class="hint">Cannot be in the future.</small> }</label>
        <label class="field">
          <span>Amount claimed</span>
          <span class="input-group"><span class="input-addon">{{ market()?.currencyCode }}</span><input class="input" name="claimedAmount" [(ngModel)]="claimedAmount" inputmode="decimal" placeholder="0.00" required /></span>
          @if (fieldError('claimedAmount'); as m) { <small class="field-error">{{ m }}</small> }
          @else { <small class="hint">Currency is set by your market ({{ market()?.name }}). Up to {{ market()?.currencyDecimals }} decimal places, e.g. 1250.50.</small> }
        </label>
        <label class="field"><span>Market</span><input class="input" [value]="market()?.name ?? auth.user()?.marketCode" disabled /><small class="hint">Claims are submitted in your registered market.</small></label>
      </div>

      <label class="field"><span>What happened?</span><textarea class="input" rows="5" name="description" [(ngModel)]="description" maxlength="2000" required placeholder="Describe the incident, location and damage."></textarea>
        @if (fieldError('description'); as m) { <small class="field-error">{{ m }}</small> } @else { <small class="hint">Up to 2,000 characters. Document uploads are not available yet.</small> }</label>

      <div class="form-actions">
        <a class="btn btn-ghost" routerLink="/claimant">Cancel</a>
        <button class="btn btn-primary" type="submit" [disabled]="busy()"><app-icon name="send" />{{ busy() ? 'Submitting…' : 'Submit claim' }}</button>
      </div>
    </form>`,
})
export class SubmitClaim {
  protected readonly auth = inject(AuthState);
  private readonly api = inject(ClaimsApi);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly markets = toSignal(inject(ReferenceApi).markets(), { initialValue: [] });

  protected readonly types: ClaimType[] = ['Motor', 'Property'];
  protected readonly claimType = signal<ClaimType>('Motor');
  protected policyNumber = '';
  protected incidentDate = '';
  protected claimedAmount = '';
  protected description = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<ApiError | null>(null);
  protected readonly market = computed(() => this.markets().find((m) => m.code === this.auth.user()?.marketCode));
  protected readonly today = new Date().toISOString().slice(0, 10);

  protected fieldError(field: string): string | null { return this.error()?.fieldErrors[field]?.[0] ?? null; }

  protected submit() {
    if (this.busy()) return; // prevents duplicate submissions
    this.busy.set(true);
    this.error.set(null);
    // Identity, market and currency are derived by the backend from the signed-in account; none are sent.
    this.api.submit({
      claimType: this.claimType(), policyNumber: this.policyNumber.trim(), incidentDate: this.incidentDate || null,
      description: this.description.trim(), claimedAmount: this.claimedAmount.trim(),
    }).subscribe({
      next: (claim) => { this.toast.show(`Claim ${claim.claimNumber} submitted.`); void this.router.navigate(['/claimant/claims', claim.id]); },
      error: (e) => { this.error.set(toApiError(e)); this.busy.set(false); },
    });
  }
}
