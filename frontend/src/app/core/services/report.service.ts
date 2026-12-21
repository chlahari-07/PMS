import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { SalesReportSummaryDto, TopSellingDrugDto } from '../models/report.model';

@Injectable({ providedIn: 'root' })
export class ReportService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/salereports';

  getSalesReport(fromDate?: string, toDate?: string): Observable<SalesReportSummaryDto> {
    let params = new HttpParams();
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<SalesReportSummaryDto>(this.baseUrl, { params });
  }

  getTopSellingDrugs(top = 5): Observable<TopSellingDrugDto[]> {
    const params = new HttpParams().set('top', top);
    return this.http.get<TopSellingDrugDto[]>(`${this.baseUrl}/top-selling-drugs`, { params });
  }

  downloadReport(format: 'csv' | 'pdf' | 'xls' = 'csv'): Observable<HttpResponse<Blob>> {
    const params = new HttpParams().set('format', format);
    return this.http.get(`${this.baseUrl}/download`, {
      params,
      responseType: 'blob',
      observe: 'response',
    });
  }
}
