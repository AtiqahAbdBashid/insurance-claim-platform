import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ReferenceApi } from '../api/reference-api.service';
import { CurrentUser, LoginResponse } from '../models';
import { AuthState } from './auth-state';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly state = inject(AuthState);
  private readonly router = inject(Router);
  private readonly reference = inject(ReferenceApi);
  private expiryTimer?: ReturnType<typeof setTimeout>;

  async login(email: string, password: string): Promise<CurrentUser> {
    const r = await firstValueFrom(this.http.post<LoginResponse>(`${environment.apiBaseUrl}/api/auth/login`, { email, password }));
    this.state.store(r.accessToken, r.expiresAt, r.user);
    this.scheduleExpiry();
    return r.user;
  }

  /** App start: if an unexpired token exists, re-validate it with the backend; otherwise start signed out. */
  async restore(): Promise<void> {
    if (!this.state.token()) { this.state.clear(); return; }
    try {
      const me = await firstValueFrom(this.http.get<CurrentUser>(`${environment.apiBaseUrl}/api/auth/me`));
      this.state.user.set(me);
      this.scheduleExpiry();
    } catch {
      this.state.clear(); // invalid, expired or revoked token, or API unavailable: start signed out
    }
  }

  logout(reason?: 'expired') {
    clearTimeout(this.expiryTimer);
    this.state.clear();
    this.reference.clearCache();
    void this.router.navigate(['/login'], { queryParams: reason ? { reason } : {} });
  }

  private scheduleExpiry() {
    clearTimeout(this.expiryTimer);
    const at = this.state.expiresAt();
    if (at) this.expiryTimer = setTimeout(() => this.logout('expired'), Math.max(0, at - Date.now()));
  }
}
