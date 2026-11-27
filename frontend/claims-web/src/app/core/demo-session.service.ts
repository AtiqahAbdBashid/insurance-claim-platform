import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MockDataService } from './mock/mock-data.service';
import { User } from './models';

export interface Persona {
  key: 'claimant' | 'officer' | 'manager';
  label: string;
  userId: string;
  home: string;
}

/** Demo-only persona switcher. NOT authentication: real auth is JWT-based (ARCHITECTURE.md D3/D22). */
@Injectable({ providedIn: 'root' })
export class DemoSessionService {
  private readonly data = inject(MockDataService);
  private readonly router = inject(Router);

  readonly personas: Persona[] = [
    { key: 'claimant', label: 'Claimant — Aisha Rahman (SG)', userId: 'claimant.sg', home: '/claimant' },
    { key: 'officer', label: 'Claims officer — Priya Nair (SG)', userId: 'officer.sg', home: '/staff' },
    { key: 'manager', label: 'Manager — Sarah Koh (SG, MY, TH, ID)', userId: 'manager.sea', home: '/staff' },
  ];

  readonly persona = signal<Persona>(this.personas[0]);
  readonly user = computed<User>(() => this.data.user(this.persona().userId)!);
  readonly isManager = computed(() => this.user().role === 'Manager');

  switchTo(key: Persona['key'], navigate = true): void {
    const next = this.personas.find((p) => p.key === key)!;
    this.persona.set(next);
    if (navigate) void this.router.navigateByUrl(next.home);
  }
}
