import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { OrderResponseDto } from '../../core/models/order.model';
import { SalesReportSummaryDto } from '../../core/models/report.model';
import { DrugService } from '../../core/services/drug.service';
import { OrderService } from '../../core/services/order.service';
import { ReportService } from '../../core/services/report.service';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-admin-dashboard',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Admin Dashboard</h1>
        <p class="page-subtitle">Pharmacy operations, inventory alerts, orders, and revenue overview</p>
      </div>
      <div style="display: flex; gap: 0.5rem; flex-wrap: wrap;">
        <a routerLink="/admin/inventory" class="btn btn-primary">+ Stock Inward</a>
        <a routerLink="/admin/reports" class="btn btn-secondary">Sales Reports</a>
      </div>
    </div>

    <div class="kpi-grid">
      <div class="kpi-card">
        <span class="kpi-label">Total Drugs</span>
        <span class="kpi-value">{{ totalDrugs() }}</span>
        <a routerLink="/admin/drugs" class="kpi-meta">Manage catalog →</a>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Low Stock / Expired</span>
        <span class="kpi-value">{{ alertCount() }}</span>
        <a routerLink="/admin/alerts" class="kpi-meta">View alerts →</a>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Ready for Pickup</span>
        <span class="kpi-value">{{ verifiedOrdersCount() }}</span>
        <a routerLink="/admin/orders" class="kpi-meta">Verify &amp; pickup →</a>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Total Revenue</span>
        <span class="kpi-value">{{ (report()?.totalRevenue ?? 0) | currency:'INR' }}</span>
        <span class="kpi-meta">Profit: {{ (report()?.totalProfit ?? 0) | currency:'INR' }}</span>
      </div>
    </div>

    <div class="card">
      <div class="card-header">
        <h2 class="card-title">Recent Orders</h2>
        <a routerLink="/admin/orders" class="btn btn-secondary btn-sm">Manage Orders</a>
      </div>

      @if (loading()) {
        <div class="loading-state">Loading dashboard...</div>
      } @else if (orders().length === 0) {
        <div class="empty-state">No orders recorded yet.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Order #</th>
                <th>Doctor ID</th>
                <th>Date</th>
                <th>Total</th>
                <th>Order Status</th>
                <th>Payment</th>
              </tr>
            </thead>
            <tbody>
              @for (o of orders().slice(0, 6); track o.orderId) {
                <tr>
                  <td><strong>#{{ o.orderId }}</strong></td>
                  <td>#{{ o.doctorID }}</td>
                  <td>{{ o.orderDate | date:'medium' }}</td>
                  <td>{{ o.totalAmount | currency:'INR' }}</td>
                  <td><app-status-badge [status]="o.orderStatus" /></td>
                  <td><app-status-badge [status]="o.paymentStatus" /></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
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
