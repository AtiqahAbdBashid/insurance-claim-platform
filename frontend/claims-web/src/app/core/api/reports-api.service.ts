import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { DashboardReport, ExposureReport, PerformanceReport, WorkloadReport } from '../models';

/** /api/reports (§8.3). All figures come from the backend: the frontend performs no financial arithmetic. */
@Injectable({ providedIn: 'root' })
export class ReportsApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/api/reports`;

  dashboard(market?: string) { return this.http.get<DashboardReport>(`${this.base}/dashboard`, { params: p({ market }) }); }
  exposure(market?: string) { return this.http.get<ExposureReport>(`${this.base}/exposure`, { params: p({ market }) }); }
  workload(market?: string) { return this.http.get<WorkloadReport>(`${this.base}/workload`, { params: p({ market }) }); }
  performance(market?: string, from?: string, to?: string) {
    return this.http.get<PerformanceReport>(`${this.base}/performance`, { params: p({ market, from, to }) });
  }
}

function p(values: Record<string, string | undefined>): HttpParams {
  let params = new HttpParams();
  for (const [k, v] of Object.entries(values)) if (v) params = params.set(k, v);
  return params;
}
