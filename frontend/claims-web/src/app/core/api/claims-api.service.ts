import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Claim, ClaimActivity, ClaimQuery, ClaimType, Paged } from '../models';

export interface SubmitClaim { claimType: ClaimType; policyNumber: string; incidentDate: string | null; description: string; claimedAmount: string; }

/** /api/claims (ARCHITECTURE.md §8.2). Every command sends the claim's current `version`; the backend enforces all rules. */
@Injectable({ providedIn: 'root' })
export class ClaimsApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/api/claims`;

  list(query: ClaimQuery): Observable<Paged<Claim>> {
    let params = new HttpParams();
    for (const [k, v] of Object.entries(query)) if (v !== undefined && v !== null && v !== '') params = params.set(k, String(v));
    return this.http.get<Paged<Claim>>(this.base, { params });
  }
  get(id: string) { return this.http.get<Claim>(`${this.base}/${id}`); }
  activities(id: string) { return this.http.get<ClaimActivity[]>(`${this.base}/${id}/activities`); }
  submit(body: SubmitClaim) { return this.http.post<Claim>(this.base, body); }

  assign(c: Claim, officerId: string) { return this.command(c, 'assign', { officerId }); }
  requestInformation(c: Claim, message: string) { return this.command(c, 'request-information', { message }); }
  respond(c: Claim, message: string) { return this.command(c, 'respond', { message }); }
  approve(c: Claim, approvedAmount: string, decisionExplanation: string, internalNotes: string) {
    return this.command(c, 'approve', { approvedAmount, decisionExplanation: decisionExplanation || null, internalNotes: internalNotes || null });
  }
  reject(c: Claim, decisionExplanation: string, internalNotes: string) {
    return this.command(c, 'reject', { decisionExplanation, internalNotes: internalNotes || null });
  }
  settle(c: Claim) { return this.command(c, 'settle', {}); }
  withdraw(c: Claim) { return this.command(c, 'withdraw', {}); }

  private command(c: Claim, action: string, body: object) {
    return this.http.post<Claim>(`${this.base}/${c.id}/${action}`, { ...body, version: c.version });
  }
}
