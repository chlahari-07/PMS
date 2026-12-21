import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SalesReportSummaryDto, TopSellingDrugDto } from '../../core/models/report.model';
import { ReportService } from '../../core/services/report.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';

@Component({
  selector: 'app-admin-reports',
  standalone: true,
  imports: [FormsModule, CurrencyPipe, DecimalPipe],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Sales Reports &amp; Analytics</h1>
        <p class="page-subtitle">Revenue, profit margins, top-selling medicines, and CSV/PDF/XLS exports</p>
      </div>
      <div style="display: flex; gap: 0.5rem; flex-wrap: wrap;">
        <button type="button" class="btn btn-primary" (click)="download('csv')">Download CSV</button>
        <button type="button" class="btn btn-secondary" (click)="download('pdf')">Download PDF</button>
        <button type="button" class="btn btn-secondary" (click)="download('xls')">Download XLS</button>
      </div>
    </div>

    <div class="card mb-2">
      <div class="toolbar" style="margin-bottom: 0;">
        <div>
          <label class="form-label" style="margin-right: 0.4rem;">From:</label>
          <input type="date" class="form-control" style="display: inline-block; width: auto;" [(ngModel)]="fromDate" />
        </div>
        <div>
          <label class="form-label" style="margin-right: 0.4rem;">To:</label>
          <input type="date" class="form-control" style="display: inline-block; width: auto;" [(ngModel)]="toDate" />
        </div>
        <button type="button" class="btn btn-primary" (click)="loadReport()">Apply Filter</button>
        @if (fromDate || toDate) {
          <button type="button" class="btn btn-secondary" (click)="clearDates()">Clear</button>
        }
      </div>
    </div>

    @if (loading()) {
      <div class="card loading-state">Generating sales report...</div>
    } @else if (report(); as r) {
      @if (r.warnings.length > 0) {
        <div class="alert alert-warning">
          @for (w of r.warnings; track w) {
            <div>{{ w }}</div>
          }
        </div>
      }

      <div class="kpi-grid">
        <div class="kpi-card">
          <span class="kpi-label">Total Orders</span>
          <span class="kpi-value">{{ r.totalOrders }}</span>
          <span class="kpi-meta">{{ r.totalItemsSold }} items sold</span>
        </div>
        <div class="kpi-card">
          <span class="kpi-label">Total Revenue</span>
          <span class="kpi-value">{{ r.totalRevenue | currency:'INR' }}</span>
        </div>
        <div class="kpi-card">
          <span class="kpi-label">Purchase Cost</span>
          <span class="kpi-value">{{ r.totalPurchaseCost | currency:'INR' }}</span>
        </div>
        <div class="kpi-card">
          <span class="kpi-label">Total Profit</span>
          <span class="kpi-value">{{ r.totalProfit | currency:'INR' }}</span>
          <span class="kpi-meta">Margin: {{ r.profitMargin | number:'1.1-2' }}%</span>
        </div>
      </div>

      <div class="card mb-2">
        <div class="card-header">
          <h2 class="card-title">Top-Selling Medicines</h2>
          <div style="display: flex; align-items: center; gap: 0.5rem;">
            <span class="text-muted">Top:</span>
            <select class="form-control" style="width: 80px;" [(ngModel)]="topCount" (ngModelChange)="loadTopSelling()">
              <option [ngValue]="5">5</option>
              <option [ngValue]="10">10</option>
              <option [ngValue]="20">20</option>
            </select>
          </div>
        </div>
        @if (topDrugs().length === 0) {
          <div class="empty-state">No sales data available yet.</div>
        } @else {
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Rank</th>
                  <th>Medicine</th>
                  <th>Qty Sold</th>
                  <th>Revenue</th>
                  <th>Profit</th>
                </tr>
              </thead>
              <tbody>
                @for (t of topDrugs(); track t.drugId) {
                  <tr>
                    <td><strong>#{{ t.rank }}</strong></td>
                    <td><strong>{{ t.drugName }}</strong></td>
                    <td>{{ t.quantitySold }}</td>
                    <td>{{ t.totalRevenue | currency:'INR' }}</td>
                    <td>
                      {{ t.totalProfit | currency:'INR' }}
                      @if (t.hasMissingCostData) {
                        <span class="badge badge-warning" style="margin-left: 0.4rem;">Est.</span>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>

      <div class="card">
        <div class="card-header">
          <h2 class="card-title">Drug-Wise Sales Breakdown</h2>
        </div>
        @if (r.drugWiseSales.length === 0) {
          <div class="empty-state">No drug-wise sales in this period.</div>
        } @else {
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Medicine</th>
                  <th>Qty Sold</th>
                  <th>Selling Price</th>
                  <th>Unit Cost</th>
                  <th>Revenue</th>
                  <th>Total Cost</th>
                  <th>Profit</th>
                </tr>
              </thead>
              <tbody>
                @for (d of r.drugWiseSales; track d.drugId) {
                  <tr>
                    <td><strong>{{ d.drugName }}</strong></td>
                    <td>{{ d.quantitySold }}</td>
                    <td>{{ d.sellingPrice | currency:'INR' }}</td>
                    <td>{{ d.purchaseCostPerUnit | currency:'INR' }}</td>
                    <td>{{ d.totalRevenue | currency:'INR' }}</td>
                    <td>{{ d.totalPurchaseCost | currency:'INR' }}</td>
                    <td><strong>{{ d.totalProfit | currency:'INR' }}</strong></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    }
  `,
})
export class AdminReportsComponent implements OnInit {
  private readonly reportService = inject(ReportService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly report = signal<SalesReportSummaryDto | null>(null);
  readonly topDrugs = signal<TopSellingDrugDto[]>([]);

  fromDate = '';
  toDate = '';
  topCount = 5;

  ngOnInit(): void {
    this.loadReport();
    this.loadTopSelling();
  }

  loadReport(): void {
    this.loading.set(true);
    this.reportService
      .getSalesReport(this.fromDate || undefined, this.toDate || undefined)
      .subscribe({
        next: (r) => {
          this.report.set(r);
          this.loading.set(false);
        },
        error: (err) => {
          this.loading.set(false);
          this.toast.error(extractApiError(err, 'Failed to load sales report.'));
        },
      });
  }

  loadTopSelling(): void {
    this.reportService.getTopSellingDrugs(this.topCount).subscribe({
      next: (list) => this.topDrugs.set(list),
      error: (err) => this.toast.error(extractApiError(err, 'Failed to load top-selling drugs.')),
    });
  }

  clearDates(): void {
    this.fromDate = '';
    this.toDate = '';
    this.loadReport();
  }

  download(format: 'csv' | 'pdf' | 'xls'): void {
    this.reportService.downloadReport(format).subscribe({
      next: (res) => {
        const blob = res.body;
        if (!blob) return;
        const disposition = res.headers.get('content-disposition') || '';
        const match = disposition.match(/filename="?([^";]+)"?/i);
        const filename = match?.[1] ?? `SalesReport.${format}`;
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = filename;
        a.click();
        URL.revokeObjectURL(url);
        this.toast.success(`Downloaded ${filename}`);
      },
      error: (err) => this.toast.error(extractApiError(err, `Failed to download ${format.toUpperCase()} report.`)),
    });
  }
}
