// FICTIONAL demo data for the UI prototype only (Milestone 0.5).
// Consistent with docs/ARCHITECTURE.md §4.2 (markets), §6.1 (reference format) and §12 (seed users).
// All people, policies and claims are invented. No real data, no credentials.

import { Claim, ClaimActivity, ClaimStatus, ClaimType, ExposureRow, Market, Role, User } from '../models';

export const MARKETS: Market[] = [
  { code: 'SG', name: 'Singapore', currencyCode: 'SGD', currencyDecimals: 2 },
  { code: 'MY', name: 'Malaysia', currencyCode: 'MYR', currencyDecimals: 2 },
  { code: 'HK', name: 'Hong Kong', currencyCode: 'HKD', currencyDecimals: 2 },
  { code: 'AU', name: 'Australia', currencyCode: 'AUD', currencyDecimals: 2 },
  { code: 'TH', name: 'Thailand', currencyCode: 'THB', currencyDecimals: 2 },
  { code: 'ID', name: 'Indonesia', currencyCode: 'IDR', currencyDecimals: 2 },
];

const u = (id: string, fullName: string, role: Role, marketCode: string, extra: string[] = []): User => ({
  id,
  email: `${id}@demo.local`,
  fullName,
  role,
  marketCode,
  authorisedMarkets: [marketCode, ...extra],
});

export const USERS: User[] = [
  u('claimant.sg', 'Aisha Rahman', 'Claimant', 'SG'),
  u('claimant2.sg', 'Daniel Tan', 'Claimant', 'SG'),
  u('claimant.my', 'Hafiz Ismail', 'Claimant', 'MY'),
  u('claimant.hk', 'Grace Wong', 'Claimant', 'HK'),
  u('claimant.au', "Liam O'Connor", 'Claimant', 'AU'),
  u('claimant.th', 'Ploy Chaiyaporn', 'Claimant', 'TH'),
  u('claimant.id', 'Dewi Lestari', 'Claimant', 'ID'),
  u('officer.sg', 'Priya Nair', 'ClaimsOfficer', 'SG'),
  u('officer2.sg', 'Marcus Lim', 'ClaimsOfficer', 'SG'),
  u('officer.my', 'Farah Aziz', 'ClaimsOfficer', 'MY'),
  u('officer.hk', 'Kelvin Cheung', 'ClaimsOfficer', 'HK'),
  u('officer.au', 'Olivia Bennett', 'ClaimsOfficer', 'AU'),
  u('officer.th', 'Nattapong Srisuk', 'ClaimsOfficer', 'TH'),
  u('officer.id', 'Rizky Pratama', 'ClaimsOfficer', 'ID'),
  u('manager.sea', 'Sarah Koh', 'Manager', 'SG', ['MY', 'TH', 'ID']),
  u('manager.north', 'James Lau', 'Manager', 'HK', ['AU']),
];

interface ClaimSeed {
  ref: string;
  market: string;
  claimant: string;
  type: ClaimType;
  policy: string;
  incident: string;
  submitted: string;
  description: string;
  claimed: string;
  status: ClaimStatus;
  officer?: string;
  reassignedFrom?: string;
  approved?: string;
  explanation?: string;
  question?: string;
  response?: string;
  internalNote?: string;
}

const SEEDS: ClaimSeed[] = [
  { ref: 'SG-2026-7K3M9QXD', market: 'SG', claimant: 'claimant.sg', type: 'Motor', policy: 'MOT-SG-448120', incident: '2026-11-14', submitted: '2026-11-16T02:14:00Z', description: 'Rear-end collision at a junction on Bukit Timah Road. Rear bumper and tail lights damaged.', claimed: '4200.50', status: 'UnderReview', officer: 'officer.sg' },
  { ref: 'SG-2026-4HQ2W8ZN', market: 'SG', claimant: 'claimant.sg', type: 'Property', policy: 'PRP-SG-210587', incident: '2026-10-30', submitted: '2026-11-02T08:40:00Z', description: 'Water leak from the unit above damaged the kitchen ceiling and built-in cabinets.', claimed: '18750.00', status: 'PendingInformation', officer: 'officer.sg', question: 'Please provide the contractor’s itemised repair quotation and the management office incident report.' },
  { ref: 'SG-2026-9TXB3R6P', market: 'SG', claimant: 'claimant2.sg', type: 'Motor', policy: 'MOT-SG-503377', incident: '2026-11-22', submitted: '2026-11-24T05:05:00Z', description: 'Side mirror and front door scratched by a passing vehicle in a car park.', claimed: '2380.00', status: 'Submitted' },
  { ref: 'SG-2026-M5V8K2JD', market: 'SG', claimant: 'claimant2.sg', type: 'Property', policy: 'PRP-SG-339046', incident: '2026-10-08', submitted: '2026-10-10T03:22:00Z', description: 'Electrical fire in the study room. Furniture, flooring and a laptop destroyed.', claimed: '62000.00', status: 'Approved', officer: 'officer.sg', approved: '58500.00', explanation: 'Approved for the assessed replacement value. Depreciation applied to the laptop and furniture per policy schedule.', internalNote: 'Fire brigade report consistent with claim. Loss adjuster valuation SGD 58,500.00.' },
  { ref: 'SG-2026-B7N4C9GE', market: 'SG', claimant: 'claimant.sg', type: 'Motor', policy: 'MOT-SG-448120', incident: '2026-10-03', submitted: '2026-10-05T01:10:00Z', description: 'Windscreen cracked by debris on the expressway.', claimed: '1150.00', status: 'Settled', officer: 'officer.sg', approved: '1150.00', explanation: 'Windscreen replacement approved in full.' },
  { ref: 'SG-2026-R2F6Y8HA', market: 'SG', claimant: 'claimant2.sg', type: 'Motor', policy: 'MOT-SG-503377', incident: '2026-10-19', submitted: '2026-10-21T09:45:00Z', description: 'Engine damage after driving through a flooded road.', claimed: '7900.00', status: 'Rejected', officer: 'officer2.sg', explanation: 'Flood damage to the engine is excluded under section 4.2 of your motor policy.', internalNote: 'Policy excludes flood-related mechanical damage. Workshop report confirms water ingress.' },
  { ref: 'SG-2026-E3W9P5KT', market: 'SG', claimant: 'claimant.sg', type: 'Property', policy: 'PRP-SG-210587', incident: '2026-10-12', submitted: '2026-10-14T06:30:00Z', description: 'Broken window from a fallen branch.', claimed: '3200.00', status: 'Withdrawn' },
  { ref: 'SG-2026-Z8D1M4QS', market: 'SG', claimant: 'claimant2.sg', type: 'Motor', policy: 'MOT-SG-503377', incident: '2026-11-09', submitted: '2026-11-11T04:18:00Z', description: 'Low-speed collision with a bollard. Front bumper and headlamp replacement.', claimed: '5640.25', status: 'UnderReview', officer: 'officer2.sg', reassignedFrom: 'officer.sg', question: 'Please upload photos of the damage and the workshop estimate as text details.', response: 'Workshop estimate from a fictional garage: bumper SGD 3,100.00, headlamp SGD 2,540.25. Photos available on request.' },
  { ref: 'SG-2026-H6J3T7VC', market: 'SG', claimant: 'claimant.sg', type: 'Property', policy: 'PRP-SG-210587', incident: '2026-11-20', submitted: '2026-11-25T07:50:00Z', description: 'Burst pipe in the bathroom damaged the flooring.', claimed: '9800.00', status: 'Submitted' },
  { ref: 'MY-2026-5PK8N2WX', market: 'MY', claimant: 'claimant.my', type: 'Motor', policy: 'MOT-MY-118204', incident: '2026-11-05', submitted: '2026-11-07T02:00:00Z', description: 'Collision on the Federal Highway. Front-end damage.', claimed: '12400.00', status: 'UnderReview', officer: 'officer.my' },
  { ref: 'MY-2026-Q4A7G3MR', market: 'MY', claimant: 'claimant.my', type: 'Property', policy: 'PRP-MY-772910', incident: '2026-10-15', submitted: '2026-10-17T03:30:00Z', description: 'Roof damage after a severe storm.', claimed: '86500.00', status: 'Approved', officer: 'officer.my', approved: '80000.00', explanation: 'Approved up to the policy sum insured for roof structures.' },
  { ref: 'MY-2026-T9C2E6YB', market: 'MY', claimant: 'claimant.my', type: 'Motor', policy: 'MOT-MY-118204', incident: '2026-11-21', submitted: '2026-11-23T01:15:00Z', description: 'Vehicle broken into; window and audio system damaged.', claimed: '3150.00', status: 'Submitted' },
  { ref: 'HK-2026-W3R8D5NF', market: 'HK', claimant: 'claimant.hk', type: 'Property', policy: 'PRP-HK-650318', incident: '2026-10-28', submitted: '2026-10-31T06:00:00Z', description: 'Typhoon damage to balcony glass and interior fittings.', claimed: '145000.00', status: 'PendingInformation', officer: 'officer.hk', question: 'Please confirm whether the building management has lodged a separate claim for the balcony structure.' },
  { ref: 'HK-2026-G7M2X9KA', market: 'HK', claimant: 'claimant.hk', type: 'Motor', policy: 'MOT-HK-209971', incident: '2026-10-01', submitted: '2026-10-03T02:45:00Z', description: 'Third-party collision in Kowloon Bay.', claimed: '22800.00', status: 'Settled', officer: 'officer.hk', approved: '21500.00', explanation: 'Approved for the agreed repair cost.' },
  { ref: 'AU-2026-N6B4V1TQ', market: 'AU', claimant: 'claimant.au', type: 'Motor', policy: 'MOT-AU-930142', incident: '2026-11-12', submitted: '2026-11-13T23:20:00Z', description: 'Hail damage to bonnet and roof.', claimed: '8450.00', status: 'UnderReview', officer: 'officer.au' },
  { ref: 'AU-2026-C8Y3H7PE', market: 'AU', claimant: 'claimant.au', type: 'Property', policy: 'PRP-AU-415508', incident: '2026-10-09', submitted: '2026-10-11T00:40:00Z', description: 'Gradual water damage to bathroom tiles.', claimed: '34200.00', status: 'Rejected', officer: 'officer.au', explanation: 'Gradual deterioration is not covered under your home policy.' },
  { ref: 'TH-2026-K2Z5Q9DM', market: 'TH', claimant: 'claimant.th', type: 'Motor', policy: 'MOT-TH-307765', incident: '2026-11-18', submitted: '2026-11-20T04:10:00Z', description: 'Motorcycle collision at an intersection in Bangkok.', claimed: '68000.00', status: 'Submitted' },
  { ref: 'TH-2026-F4T8W2JH', market: 'TH', claimant: 'claimant.th', type: 'Property', policy: 'PRP-TH-582201', incident: '2026-11-02', submitted: '2026-11-04T03:00:00Z', description: 'Flooding damaged the ground floor of a shophouse.', claimed: '312500.00', status: 'UnderReview', officer: 'officer.th' },
  { ref: 'ID-2026-X7E3R5GB', market: 'ID', claimant: 'claimant.id', type: 'Motor', policy: 'MOT-ID-440690', incident: '2026-11-06', submitted: '2026-11-08T05:30:00Z', description: 'Collision on the Jakarta outer ring road.', claimed: '28500000.00', status: 'PendingInformation', officer: 'officer.id', question: 'Please provide the police report reference number.' },
  { ref: 'ID-2026-P9H6K4NC', market: 'ID', claimant: 'claimant.id', type: 'Property', policy: 'PRP-ID-118835', incident: '2026-10-11', submitted: '2026-10-13T02:20:00Z', description: 'Fire damage to a residential property in Bandung.', claimed: '145000000.00', status: 'Approved', officer: 'officer.id', approved: '132000000.00', explanation: 'Approved for the assessed rebuild cost.' },
];

const nameOf = (id?: string) => USERS.find((x) => x.id === id)?.fullName ?? '';
const managerFor = (market: string) => USERS.find((x) => x.role === 'Manager' && x.authorisedMarkets.includes(market));

function buildTrail(s: ClaimSeed): ClaimActivity[] {
  const out: ClaimActivity[] = [];
  let t = new Date(s.submitted).getTime();
  const at = (hours: number) => new Date((t += hours * 3_600_000)).toISOString();
  const add = (a: Omit<ClaimActivity, 'id'>) => out.push({ id: `${s.ref}-${out.length + 1}`, ...a });
  const claimant = { actorRole: 'Claimant' as Role, actorName: nameOf(s.claimant) };
  const officer = { actorRole: 'ClaimsOfficer' as Role, actorName: nameOf(s.officer) };
  const mgr = managerFor(s.market);
  const manager = { actorRole: 'Manager' as Role, actorName: mgr?.fullName ?? '' };
  const currency = MARKETS.find((m) => m.code === s.market)!.currencyCode;

  add({ action: 'Submitted', ...claimant, occurredAt: s.submitted, visibility: 'Public' });
  if (s.status === 'Withdrawn') {
    add({ action: 'Withdrawn', ...claimant, occurredAt: at(30), visibility: 'Public' });
    return out;
  }
  if (!s.officer) return out;

  if (s.reassignedFrom) {
    add({ action: 'Assigned', ...manager, occurredAt: at(4), notes: `Assigned to ${nameOf(s.reassignedFrom)}`, visibility: 'Internal' });
    add({ action: 'Reassigned', ...manager, occurredAt: at(20), notes: `Reassigned from ${nameOf(s.reassignedFrom)} to ${nameOf(s.officer)} to balance workload`, visibility: 'Internal' });
  } else {
    add({ action: 'Assigned', ...manager, occurredAt: at(5), notes: `Assigned to ${nameOf(s.officer)}`, visibility: 'Internal' });
  }
  if (s.question) add({ action: 'InformationRequested', ...officer, occurredAt: at(26), notes: s.question, visibility: 'Public' });
  if (s.response) add({ action: 'InformationProvided', ...claimant, occurredAt: at(40), notes: s.response, visibility: 'Public' });

  if (s.status === 'Approved' || s.status === 'Settled') {
    const when = at(52);
    if (s.internalNote) add({ action: 'InternalNote', ...officer, occurredAt: when, notes: s.internalNote, visibility: 'Internal' });
    add({ action: 'Approved', ...officer, occurredAt: when, notes: `Approved ${currency} ${s.approved}. ${s.explanation ?? ''}`.trim(), visibility: 'Public' });
  }
  if (s.status === 'Rejected') {
    const when = at(52);
    if (s.internalNote) add({ action: 'InternalNote', ...officer, occurredAt: when, notes: s.internalNote, visibility: 'Internal' });
    add({ action: 'Rejected', ...officer, occurredAt: when, notes: s.explanation, visibility: 'Public' });
  }
  if (s.status === 'Settled') add({ action: 'Settled', ...officer, occurredAt: at(96), visibility: 'Public' });
  return out;
}

export const CLAIMS: Claim[] = SEEDS.map((s, i) => ({
  id: `c${String(i + 1).padStart(2, '0')}`,
  claimNumber: s.ref,
  claimType: s.type,
  marketCode: s.market,
  currencyCode: MARKETS.find((m) => m.code === s.market)!.currencyCode,
  claimantId: s.claimant,
  policyNumber: s.policy,
  incidentDate: s.incident,
  submittedAt: s.submitted,
  description: s.description,
  claimedAmount: s.claimed,
  approvedAmount: s.approved ?? null,
  status: s.status,
  assignedOfficerId: s.officer ?? null,
  decisionExplanation: s.explanation && (s.status === 'Approved' || s.status === 'Rejected' || s.status === 'Settled') ? s.explanation : null,
  activities: buildTrail(s),
}));

// Pre-computed mock figures (no client-side money arithmetic). Definitions: ARCHITECTURE.md D24 / §8.3.
export const EXPOSURE: ExposureRow[] = [
  { market: 'SG', currencyCode: 'SGD', openClaimedExposure: '40770.75', approvedUnpaidLiability: '58500.00', combinedIndicativeOutstandingExposure: '99270.75' },
  { market: 'MY', currencyCode: 'MYR', openClaimedExposure: '15550.00', approvedUnpaidLiability: '80000.00', combinedIndicativeOutstandingExposure: '95550.00' },
  { market: 'HK', currencyCode: 'HKD', openClaimedExposure: '145000.00', approvedUnpaidLiability: '0.00', combinedIndicativeOutstandingExposure: '145000.00' },
  { market: 'AU', currencyCode: 'AUD', openClaimedExposure: '8450.00', approvedUnpaidLiability: '0.00', combinedIndicativeOutstandingExposure: '8450.00' },
  { market: 'TH', currencyCode: 'THB', openClaimedExposure: '380500.00', approvedUnpaidLiability: '0.00', combinedIndicativeOutstandingExposure: '380500.00' },
  { market: 'ID', currencyCode: 'IDR', openClaimedExposure: '28500000.00', approvedUnpaidLiability: '132000000.00', combinedIndicativeOutstandingExposure: '160500000.00' },
];
