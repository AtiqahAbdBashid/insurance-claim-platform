// TypeScript mirrors of the backend DTOs (ARCHITECTURE.md §8). The backend contract is authoritative (D28).
// Identifiers are backend GUID strings; monetary amounts are decimal strings and are never converted to numbers.

export type Role = 'Claimant' | 'ClaimsOfficer' | 'Manager';
export type ClaimStatus = 'Submitted' | 'UnderReview' | 'PendingInformation' | 'Approved' | 'Settled' | 'Rejected' | 'Withdrawn';
export type ClaimType = 'Motor' | 'Property';
export type ActivityAction =
  | 'Submitted' | 'Assigned' | 'Reassigned' | 'InformationRequested' | 'InformationProvided'
  | 'Approved' | 'Rejected' | 'InternalNote' | 'Withdrawn' | 'Settled';

export interface CurrentUser {
  id: string; email: string; fullName: string; role: Role; marketCode: string; authorisedMarkets: string[];
}
export interface LoginResponse { accessToken: string; expiresAt: string; user: CurrentUser; }

export interface Market { code: string; name: string; currencyCode: string; currencyDecimals: number; }
export interface PersonRef { id: string; fullName: string; }
export interface Officer { id: string; fullName: string; marketCode: string; }

/** Claim view. `claimant` and `assignedOfficer` are staff-only and absent for claimants (D21, D30). */
export interface Claim {
  id: string; claimNumber: string; claimType: ClaimType; market: { code: string; name: string }; currencyCode: string;
  claimedAmount: string; approvedAmount: string | null; status: ClaimStatus; policyNumber: string; incidentDate: string;
  description: string; decisionExplanation: string | null; claimant?: PersonRef; assignedOfficer?: PersonRef;
  submittedAt: string; updatedAt: string; decidedAt: string | null; settledAt: string | null; version: number;
}
export interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number; }

/** Claimant views carry only role + displayName ("You" / "Claims team"); staff views add userId, fullName, visibility. */
export interface ClaimActivity {
  id: string; action: ActivityAction; fromStatus: ClaimStatus | null; toStatus: ClaimStatus | null; notes: string | null;
  visibility?: 'Public' | 'Internal';
  actor: { role: Role; displayName: string; userId?: string; fullName?: string };
  occurredAt: string;
}

export interface ClaimQuery {
  market?: string; status?: string; claimType?: string; assignedTo?: string; search?: string; page?: number; pageSize?: number;
}

export interface ExposureRow {
  market: string; currencyCode: string; openClaimedExposure: string; approvedUnpaidLiability: string;
  combinedIndicativeOutstandingExposure: string; openClaimCount: number; approvedUnpaidClaimCount: number;
}
export interface DashboardReport {
  generatedAt: string; markets: string[]; totalClaims: number; outstandingClaims: number; unassignedClaims: number;
  statusDistribution: Record<ClaimStatus, number>; exposure: ExposureRow[];
}
export interface ExposureReport { generatedAt: string; markets: string[]; exposure: ExposureRow[]; disclaimer: string; }
export interface OfficerWorkload {
  officer: PersonRef; marketCode: string; underReview: number; pendingInformation: number; approvedAwaitingSettlement: number;
  activeTotal: number; oldestActiveSubmittedAt: string | null; oldestActiveAgeDays: number | null;
}
export interface WorkloadReport {
  generatedAt: string; markets: string[]; officers: OfficerWorkload[];
  unassigned: { market: string; count: number; oldestSubmittedAt: string | null; oldestAgeDays: number | null }[];
}
export interface OfficerPerformance {
  officer: PersonRef; marketCode: string; approvals: number; rejections: number; settlements: number; decisions: number;
  meanDaysToDecision: number | null; medianDaysToDecision: number | null;
}
export interface PerformanceReport {
  generatedAt: string; markets: string[]; from: string | null; to: string | null; officers: OfficerPerformance[];
  managerSettlements: { manager: PersonRef; settlements: number }[]; notes: string;
}

export const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted', UnderReview: 'Under review', PendingInformation: 'Information requested',
  Approved: 'Approved', Settled: 'Settled', Rejected: 'Rejected', Withdrawn: 'Withdrawn',
};
export const ROLE_LABELS: Record<Role, string> = { Claimant: 'Claimant', ClaimsOfficer: 'Claims officer', Manager: 'Manager' };
export const ALL_STATUSES = Object.keys(STATUS_LABELS) as ClaimStatus[];
