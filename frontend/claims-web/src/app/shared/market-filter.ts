import { Component, computed, inject, input, model } from '@angular/core';
import { MockDataService } from '../core/mock/mock-data.service';

/** Market selector limited to the caller's authorised markets (ARCHITECTURE.md §4.5). '' = all authorised. */
@Component({
  selector: 'app-market-filter',
  template: `
    <label class="filter">
      <span>Market</span>
      <select class="select" (change)="value.set($any($event.target).value)" [disabled]="markets().length < 2">
        @if (markets().length > 1) { <option value="" [selected]="value() === ''">All authorised markets</option> }
        @for (m of options(); track m.code) {
          <option [value]="m.code" [selected]="value() === m.code">{{ m.name }} ({{ m.code }})</option>
        }
      </select>
    </label>`,
})
export class MarketFilter {
  private readonly data = inject(MockDataService);
  readonly markets = input.required<string[]>();
  readonly value = model('');
  protected readonly options = computed(() => this.data.markets.filter((m) => this.markets().includes(m.code)));
}
