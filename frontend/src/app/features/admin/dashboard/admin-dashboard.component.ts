import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { OrderResponseDto } from '../../../core/models/order.model';
import { SalesReportSummaryDto } from '../../../core/models/report.model';
import { DrugService } from '../../../core/services/drug.service';
import { OrderService } from '../../../core/services/order.service';
import { ReportService } from '../../../core/services/report.service';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-admin-dashboard',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './admin-dashboard.component.html',
})
export class AdminDashboardComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  private readonly orderService = inject(OrderService);
  private readonly reportService = inject(ReportService);

  readonly loading = signal(true);
  readonly totalDrugs = signal(0);
  readonly alertCount = signal(0);
  readonly verifiedOrdersCount = signal(0);
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly report = signal<SalesReportSummaryDto | null>(null);

  ngOnInit(): void {
    forkJoin({
      drugs: this.drugService.getAll(),
      lowStock: this.drugService.getLowStock(),
      expired: this.drugService.getExpired(),
      orders: this.orderService.getAllOrders(),
    }).subscribe({
      next: ({ drugs, lowStock, expired, orders }) => {
        this.totalDrugs.set(drugs.length);
        const ids = new Set([...lowStock.map((d) => d.drugId), ...expired.map((d) => d.drugId)]);
        this.alertCount.set(ids.size);
        this.orders.set(orders);
        this.verifiedOrdersCount.set(orders.filter((o) => o.orderStatus === 'Verified').length);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });

    this.reportService.getSalesReport().subscribe({
      next: (r) => this.report.set(r),
      error: () => {},
    });
  }
}
