import { Routes } from '@angular/router';
import { Shell } from './layout/shell';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'login' },
  { path: 'login', title: 'Sign in · Claims Platform', loadComponent: () => import('./features/login/login').then((m) => m.Login) },
  {
    path: 'claimant',
    component: Shell,
    data: { portal: 'claimant' },
    children: [
      { path: '', title: 'My claims · Claims Platform', loadComponent: () => import('./features/claimant/claimant-dashboard').then((m) => m.ClaimantDashboard) },
      { path: 'claims/new', title: 'Submit a claim · Claims Platform', loadComponent: () => import('./features/claimant/submit-claim').then((m) => m.SubmitClaim) },
      { path: 'claims/:id', title: 'Claim details · Claims Platform', loadComponent: () => import('./features/claimant/claimant-claim-detail').then((m) => m.ClaimantClaimDetail) },
    ],
  },
  {
    path: 'staff',
    component: Shell,
    data: { portal: 'staff' },
    children: [
      { path: '', title: 'Dashboard · Claims Platform', loadComponent: () => import('./features/staff/staff-dashboard').then((m) => m.StaffDashboard) },
      { path: 'queue', title: 'Claims queue · Claims Platform', loadComponent: () => import('./features/staff/claims-queue').then((m) => m.ClaimsQueue) },
      { path: 'claims/:id', title: 'Assess claim · Claims Platform', loadComponent: () => import('./features/staff/claim-assessment').then((m) => m.ClaimAssessment) },
      { path: 'workload', title: 'Workload · Claims Platform', loadComponent: () => import('./features/staff/workload').then((m) => m.Workload) },
    ],
  },
  { path: '**', redirectTo: 'login' },
];
