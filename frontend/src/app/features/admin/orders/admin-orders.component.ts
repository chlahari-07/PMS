import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { OrderResponseDto, ValidateOrderResultDto } from '../../../core/models/order.model';
import { OrderService } from '../../../core/services/order.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-admin-orders',
  standalone: true,
  imports: [CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './admin-orders.component.html',
})
export class AdminOrdersComponent implements OnInit {
  private readonly orderService = inject(OrderService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly viewMode = signal<'all' | 'pickedUp'>('all');
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly validationResult = signal<ValidateOrderResultDto | null>(null);
  readonly selectedOrder = signal<OrderResponseDto | null>(null);

  ngOnInit(): void {
    this.loadOrders();
  }

  switchView(mode: 'all' | 'pickedUp'): void {
    this.viewMode.set(mode);
    this.validationResult.set(null);
    this.loadOrders();
  }

  loadOrders(): void {
    this.loading.set(true);
    const req$ =
      this.viewMode() === 'pickedUp'
        ? this.orderService.getPickedUpOrders()
        : this.orderService.getAllOrders();

    req$.subscribe({
      next: (list) => {
        this.orders.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load orders.'));
      },
    });
  }

  validateOrder(o: OrderResponseDto): void {
    this.orderService.validateOrder(o.orderId).subscribe({
      next: (res) => {
        this.validationResult.set(res);
      },
      error: (err) => this.toast.error(extractApiError(err, 'Validation check failed.')),
    });
  }

  markPickedUp(o: OrderResponseDto): void {
    this.orderService.markAsPickedUp(o.orderId).subscribe({
      next: () => {
        this.toast.success(`Order #${o.orderId} marked as Picked Up.`);
        this.validationResult.set(null);
        this.loadOrders();
      },
      error: (err) => this.toast.error(extractApiError(err, 'Failed to mark order as picked up.')),
    });
  }
}
