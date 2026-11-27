import { Component, computed, inject, input, model } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ReferenceApi } from '../core/api/reference-api.service';

/** Market selector limited to the signed-in user's authorised markets (§4.5). '' = all authorised markets. */
@Component({
  selector: 'app-market-filter',
  template: `
    <label class="filter">
      <span>Market</span>
      <select class="select" (change)="value.set($any($event.target).value)" [disabled]="markets().length < 2">
        @if (markets().length > 1) { <option value="" [selected]="value() === ''">All authorised markets</option> }
        @for (m of markets(); track m) {
          <option [value]="m" [selected]="value() === m">{{ names()[m] ?? m }} ({{ m }})</option>
        }
      </select>
    </label>`,
})
export class MarketFilter {
  readonly markets = input.required<string[]>();
  readonly value = model('');
  private readonly all = toSignal(inject(ReferenceApi).markets(), { initialValue: [] });
  protected readonly names = computed(() => Object.fromEntries(this.all().map((m) => [m.code, m.name])) as Record<string, string>);
}
