import { Injectable, computed, signal } from '@angular/core';
import { CurrentUser, Role } from '../models';

interface StoredSession { token: string; expiresAt: string; }
const KEY = 'claims-platform.session';

/**
 * In-memory session plus a sessionStorage copy of the access token (ARCHITECTURE.md §8.5).
 * sessionStorage survives a page reload but not closing the tab, and is not shared across tabs.
 * Trade-off: any script running on the page (XSS) can read it. This is acceptable for the local MVP and is not
 * production-grade; production would use an HttpOnly, SameSite cookie or a backend-for-frontend.
 * Only the token and its expiry are stored; the user profile is always re-fetched from /api/auth/me.
 * Deliberately has no HttpClient dependency so the HTTP interceptor can use it without a DI cycle.
 */
@Injectable({ providedIn: 'root' })
export class AuthState {
  readonly user = signal<CurrentUser | null>(null);
  readonly role = computed<Role | null>(() => this.user()?.role ?? null);
  readonly isManager = computed(() => this.role() === 'Manager');
  readonly isOfficer = computed(() => this.role() === 'ClaimsOfficer');
  readonly isStaff = computed(() => this.isManager() || this.isOfficer());

  token(): string | null {
    const s = this.read();
    return s && Date.parse(s.expiresAt) > Date.now() ? s.token : null;
  }

  expiresAt(): number | null {
    const s = this.read();
    return s ? Date.parse(s.expiresAt) : null;
  }

  store(token: string, expiresAt: string, user: CurrentUser) {
    sessionStorage.setItem(KEY, JSON.stringify({ token, expiresAt } satisfies StoredSession));
    this.user.set(user);
  }

  clear() {
    sessionStorage.removeItem(KEY);
    this.user.set(null);
  }

  private read(): StoredSession | null {
    try {
      const raw = sessionStorage.getItem(KEY);
      return raw ? (JSON.parse(raw) as StoredSession) : null;
    } catch {
      return null;
    }
  }
}

export function homeFor(role: Role | null): string {
  return role === 'Claimant' ? '/claimant' : role ? '/staff' : '/login';
}
