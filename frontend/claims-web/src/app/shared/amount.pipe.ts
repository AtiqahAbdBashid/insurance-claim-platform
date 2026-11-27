import { Pipe, PipeTransform } from '@angular/core';

/**
 * Display-only formatting of a backend decimal string ("4200.50" -> "SGD 4,200.50").
 * Adds thousands separators to the integer part and keeps the fraction exactly as the backend sent it (the backend
 * already applies currency precision). Pure string handling: amounts are never converted to JavaScript numbers.
 */
@Pipe({ name: 'amount' })
export class AmountPipe implements PipeTransform {
  transform(amount: string | null | undefined, currencyCode?: string): string {
    if (amount == null || amount === '') return '—';
    const [intPart, fracPart] = amount.split('.');
    const grouped = intPart.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    return `${currencyCode ? currencyCode + ' ' : ''}${grouped}${fracPart !== undefined ? '.' + fracPart : ''}`;
  }
}
