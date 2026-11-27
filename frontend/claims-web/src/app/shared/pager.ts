import { Component, computed, input, output } from '@angular/core';

@Component({
  selector: 'app-pager',
  template: `
    @if (total() > pageSize()) {
      <nav class="pager" aria-label="Pagination">
        <button class="btn btn-secondary btn-sm" [disabled]="page() <= 1" (click)="pageChange.emit(page() - 1)">Previous</button>
        <span class="muted small">Page {{ page() }} of {{ pages() }} · {{ total() }} claims</span>
        <button class="btn btn-secondary btn-sm" [disabled]="page() >= pages()" (click)="pageChange.emit(page() + 1)">Next</button>
      </nav>
    } @else if (total() > 0) {
      <p class="footnote">{{ total() }} {{ total() === 1 ? 'claim' : 'claims' }}</p>
    }`,
})
export class Pager {
  readonly page = input.required<number>();
  readonly pageSize = input.required<number>();
  readonly total = input.required<number>();
  readonly pageChange = output<number>();
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
}
