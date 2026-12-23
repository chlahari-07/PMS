import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SalesReportSummaryDto, TopSellingDrugDto } from '../../../core/models/report.model';
import { ReportService } from '../../../core/services/report.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';

@Component({
  selector: 'app-admin-reports',
  standalone: true,
  imports: [FormsModule, CurrencyPipe, DecimalPipe],
  templateUrl: './admin-reports.component.html',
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
