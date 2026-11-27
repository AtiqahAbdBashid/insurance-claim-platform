// UI prototype view models. Shapes mirror the API contracts in docs/ARCHITECTURE.md §8,
// including monetary amounts as decimal strings with a currency code (§6.3).

export type Role = 'Claimant' | 'ClaimsOfficer' | 'Manager';

export type ClaimStatus =
  | 'Submitted'
  | 'UnderReview'
  | 'PendingInformation'
  | 'Approved'
  | 'Rejected'
  | 'Settled'
  | 'Withdrawn';

export type ClaimType = 'Motor' | 'Property';

export type ActivityAction =
  | 'Submitted'
  | 'Assigned'
  | 'Reassigned'
  | 'InformationRequested'
  | 'InformationProvided'
  | 'Approved'
  | 'Rejected'
  | 'InternalNote'
  | 'Withdrawn'
  | 'Settled';

export interface Market {
  code: string;
  name: string;
  currencyCode: string;
  currencyDecimals: number;
}

export interface User {
  id: string;
  email: string;
  fullName: string;
  role: Role;
  marketCode: string;
  authorisedMarkets: string[];
}

export interface ClaimActivity {
  id: string;
  action: ActivityAction;
  actorRole: Role;
  actorName: string;
  occurredAt: string;
  notes?: string;
  visibility: 'Public' | 'Internal';
}

export interface Claim {
  id: string;
  claimNumber: string;
  claimType: ClaimType;
  marketCode: string;
  currencyCode: string;
  claimantId: string;
  policyNumber: string;
  incidentDate: string;
  submittedAt: string;
  description: string;
  claimedAmount: string;
  approvedAmount: string | null;
  status: ClaimStatus;
  assignedOfficerId: string | null;
  decisionExplanation: string | null;
  activities: ClaimActivity[];
}

export interface ExposureRow {
  market: string;
  currencyCode: string;
  openClaimedExposure: string;
  approvedUnpaidLiability: string;
  combinedIndicativeOutstandingExposure: string;
}

export const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  PendingInformation: 'Information requested',
  Approved: 'Approved',
  Rejected: 'Rejected',
  Settled: 'Settled',
  Withdrawn: 'Withdrawn',
};

export const ROLE_LABELS: Record<Role, string> = {
  Claimant: 'Claimant',
  ClaimsOfficer: 'Claims officer',
  Manager: 'Manager',
};

export const OUTSTANDING_STATUSES: ClaimStatus[] = ['Submitted', 'UnderReview', 'PendingInformation', 'Approved'];
