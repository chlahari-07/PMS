import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DrugService } from '../../../core/services/drug.service';
import { OrderService } from '../../../core/services/order.service';
import { OrderResponseDto } from '../../../core/models/order.model';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-doctor-dashboard',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './doctor-dashboard.component.html',
})
export class DoctorDashboardComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  readonly orderService = inject(OrderService);

  readonly loading = signal(true);
  readonly availableDrugsCount = signal(0);
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly pendingOrder = signal<OrderResponseDto | null>(null);

  ngOnInit(): void {
    this.drugService.getAll().subscribe({
      next: (drugs) => {
        this.availableDrugsCount.set(drugs.filter((d) => d.isAvailable && !d.isExpired && d.quantity > 0).length);
      },
    });

    this.orderService.getCart().subscribe({ error: () => {} });

    this.orderService.getCurrentPendingOrder().subscribe({
      next: (order) => this.pendingOrder.set(order),
      error: () => this.pendingOrder.set(null),
    });

    this.orderService.getMyOrders().subscribe({
      next: (list) => {
        this.orders.set(list);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
