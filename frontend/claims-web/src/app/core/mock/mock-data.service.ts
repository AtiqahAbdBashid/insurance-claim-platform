import { Injectable } from '@angular/core';
import { CLAIMS, EXPOSURE, MARKETS, USERS } from './mock-data';
import { Claim, ClaimActivity, ExposureRow, Market, User } from '../models';

/**
 * Read-only access to fictional prototype data.
 * Stands in for the future HTTP API services; components never import mock-data.ts directly.
 */
@Injectable({ providedIn: 'root' })
export class MockDataService {
  readonly markets: Market[] = MARKETS;

  market(code: string): Market | undefined {
    return MARKETS.find((m) => m.code === code);
  }

  user(id: string | null | undefined): User | undefined {
    return USERS.find((u) => u.id === id);
  }

  officers(marketCodes: string[]): User[] {
    return USERS.filter((u) => u.role === 'ClaimsOfficer' && marketCodes.includes(u.marketCode));
  }

  claimsForClaimant(claimantId: string): Claim[] {
    return this.sorted(CLAIMS.filter((c) => c.claimantId === claimantId));
  }

  claimsInMarkets(marketCodes: string[]): Claim[] {
    return this.sorted(CLAIMS.filter((c) => marketCodes.includes(c.marketCode)));
  }

  /** Mirrors the backend's out-of-scope rule: returns undefined (rendered as "not found"). */
  claimForClaimant(id: string, claimantId: string): Claim | undefined {
    return CLAIMS.find((c) => c.id === id && c.claimantId === claimantId);
  }

  claimForStaff(id: string, marketCodes: string[]): Claim | undefined {
    return CLAIMS.find((c) => c.id === id && marketCodes.includes(c.marketCode));
  }

  /** Claimant-facing projection: Internal activities and staff identities removed (D21). */
  publicActivities(claim: Claim): ClaimActivity[] {
    return claim.activities
      .filter((a) => a.visibility === 'Public')
      .map((a) => ({ ...a, actorName: a.actorRole === 'Claimant' ? 'You' : 'Claims team' }));
  }

  exposure(marketCodes: string[]): ExposureRow[] {
    return EXPOSURE.filter((e) => marketCodes.includes(e.market));
  }

  private sorted(claims: Claim[]): Claim[] {
    return [...claims].sort((a, b) => b.submittedAt.localeCompare(a.submittedAt));
  }
}
