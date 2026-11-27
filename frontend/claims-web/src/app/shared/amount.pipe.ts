import { Pipe, PipeTransform } from '@angular/core';

/**
 * Formats a decimal-string amount for display ("4200.5" -> "SGD 4,200.50").
 * Pure string handling: never converts money to a JavaScript number (ARCHITECTURE.md §6.3).
 */
@Pipe({ name: 'amount' })
export class AmountPipe implements PipeTransform {
  transform(amount: string | null | undefined, currencyCode?: string, decimals = 2): string {
    if (amount == null || amount === '') return '—';
    const [intPart, fracPart = ''] = amount.split('.');
    const grouped = intPart.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    const fraction = decimals > 0 ? '.' + fracPart.padEnd(decimals, '0').slice(0, decimals) : '';
    return `${currencyCode ? currencyCode + ' ' : ''}${grouped}${fraction}`;
  }
}
