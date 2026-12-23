import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { DrugDto } from '../../../core/models/drug.model';
import { DrugService } from '../../../core/services/drug.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-admin-alerts',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './admin-alerts.component.html',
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
