import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { DrugDto } from '../../core/models/drug.model';
import { DrugService } from '../../core/services/drug.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-admin-alerts',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Low Stock &amp; Expired Medicines</h1>
        <p class="page-subtitle">Monitor medicines that need restocking or have expired</p>
      </div>
      <a routerLink="/admin/inventory" class="btn btn-primary">+ Record Stock Inward</a>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading inventory alerts...</div>
    } @else {
      <div class="card mb-2">
        <div class="card-header">
          <h2 class="card-title">Low Stock Medicines ({{ lowStock().length }})</h2>
          <app-status-badge status="Low Stock" />
        </div>
        @if (lowStock().length === 0) {
          <div class="empty-state">All medicines are above minimum stock levels.</div>
        } @else {
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>ID</th>
                  <th>Drug Name</th>
                  <th>Current Stock</th>
                  <th>Minimum Required</th>
                  <th>Price</th>
                  <th>Expiry</th>
                </tr>
              </thead>
              <tbody>
                @for (d of lowStock(); track d.drugId) {
                  <tr>
                    <td>#{{ d.drugId }}</td>
                    <td><strong>{{ d.drugName }}</strong></td>
                    <td><strong style="color: var(--danger);">{{ d.quantity }}</strong></td>
                    <td>{{ d.minimumStockQuantity }}</td>
                    <td>{{ d.price | currency:'INR' }}</td>
                    <td>{{ d.expiryDate | date:'mediumDate' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>

      <div class="card">
        <div class="card-header">
          <h2 class="card-title">Expired Medicines ({{ expired().length }})</h2>
          <app-status-badge status="Expired" />
        </div>
        @if (expired().length === 0) {
          <div class="empty-state">No expired medicines found.</div>
        } @else {
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>ID</th>
                  <th>Drug Name</th>
                  <th>Remaining Stock</th>
                  <th>Expiry Date</th>
                  <th>Price</th>
                </tr>
              </thead>
              <tbody>
                @for (d of expired(); track d.drugId) {
                  <tr>
                    <td>#{{ d.drugId }}</td>
                    <td><strong>{{ d.drugName }}</strong></td>
                    <td>{{ d.quantity }}</td>
                    <td><strong style="color: var(--danger);">{{ d.expiryDate | date:'mediumDate' }}</strong></td>
                    <td>{{ d.price | currency:'INR' }}</td>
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
export class AdminAlertsComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly lowStock = signal<DrugDto[]>([]);
  readonly expired = signal<DrugDto[]>([]);

  ngOnInit(): void {
    forkJoin({
      lowStock: this.drugService.getLowStock(),
      expired: this.drugService.getExpired(),
    }).subscribe({
      next: ({ lowStock, expired }) => {
        this.lowStock.set(lowStock);
        this.expired.set(expired);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load alerts.'));
      },
    });
  }
}
