import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, shareReplay } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Market, Officer } from '../models';

@Injectable({ providedIn: 'root' })
export class ReferenceApi {
  private readonly http = inject(HttpClient);
  private markets$?: Observable<Market[]>;

  /** Active markets from backend configuration; cached for the session. */
  markets(): Observable<Market[]> {
    return (this.markets$ ??= this.http.get<Market[]>(`${environment.apiBaseUrl}/api/markets`).pipe(shareReplay(1)));
  }
  clearCache() { this.markets$ = undefined; }

  /** Manager only: active officers in authorised markets. */
  officers(market?: string) {
    const params = market ? new HttpParams().set('market', market) : undefined;
    return this.http.get<Officer[]>(`${environment.apiBaseUrl}/api/users/officers`, { params });
  }
}
