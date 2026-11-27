import { Component, Injectable, inject, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class ToastService {
  readonly message = signal<string | null>(null);
  private timer?: ReturnType<typeof setTimeout>;

  /** Prototype feedback for actions that would call the API in the real implementation. */
  show(message: string): void {
    this.message.set(message);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.message.set(null), 3500);
  }
}

@Component({
  selector: 'app-toast-host',
  template: `
    @if (toast.message(); as m) {
      <div class="toast" role="status">
        <strong>Prototype</strong><span>{{ m }}</span>
      </div>
    }`,
})
export class ToastHost {
  protected readonly toast = inject(ToastService);
}
