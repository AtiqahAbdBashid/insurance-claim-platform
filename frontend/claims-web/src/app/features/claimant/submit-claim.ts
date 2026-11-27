import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { DemoSessionService } from '../../core/demo-session.service';
import { ClaimType } from '../../core/models';
import { MockDataService } from '../../core/mock/mock-data.service';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast';

@Component({
  selector: 'app-submit-claim',
  imports: [RouterLink, Icon],
  template: `
    <a class="back-link" routerLink="/claimant"><app-icon name="arrow-left" />My claims</a>
    <header class="page-header">
      <div>
        <p class="eyebrow">New claim</p>
        <h1>Submit a claim</h1>
        <p class="muted">Tell us what happened. You can track progress from your dashboard.</p>
      </div>
    </header>

    <form class="card form-card" (submit)="$event.preventDefault(); submit()">
      <fieldset class="field">
        <legend>Claim type</legend>
        <div class="segmented">
          @for (t of types; track t) {
            <button type="button" [class.active]="type() === t" (click)="type.set(t)">{{ t }}</button>
          }
        </div>
      </fieldset>

      <div class="form-grid">
        <label class="field"><span>Policy number</span><input class="input" placeholder="{{ type() === 'Motor' ? 'MOT' : 'PRP' }}-{{ market()?.code }}-000000" /></label>
        <label class="field"><span>Date of incident</span><input class="input" type="date" [max]="today" /><small class="hint">Cannot be in the future.</small></label>
        <label class="field">
          <span>Amount claimed</span>
          <span class="input-group"><span class="input-addon">{{ market()?.currencyCode }}</span><input class="input" inputmode="decimal" placeholder="0.00" /></span>
          <small class="hint">Currency is set by your market ({{ market()?.name }}). Up to {{ market()?.currencyDecimals }} decimal places.</small>
        </label>
        <label class="field"><span>Market</span><input class="input" [value]="market()?.name" disabled /><small class="hint">Claims are submitted in your registered market.</small></label>
      </div>

      <label class="field"><span>What happened?</span><textarea class="input" rows="5" maxlength="2000" placeholder="Describe the incident, location and damage."></textarea><small class="hint">Up to 2,000 characters. Document uploads are not available yet.</small></label>

      <div class="form-actions">
        <a class="btn btn-ghost" routerLink="/claimant">Cancel</a>
        <button class="btn btn-primary" type="submit"><app-icon name="send" />Submit claim</button>
      </div>
    </form>`,
})
export class SubmitClaim {
  private readonly session = inject(DemoSessionService);
  private readonly data = inject(MockDataService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  protected readonly types: ClaimType[] = ['Motor', 'Property'];
  protected readonly type = signal<ClaimType>('Motor');
  protected readonly market = computed(() => this.data.market(this.session.user().marketCode));
  protected readonly today = new Date().toISOString().slice(0, 10);

  protected submit(): void {
    this.toast.show('Claim submission is not saved in the UI prototype.');
    void this.router.navigateByUrl('/claimant');
  }
}
