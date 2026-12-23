import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../../core/models/order.model';
import { PaymentResponseDto } from '../../../core/models/payment.model';
import { OrderService } from '../../../core/services/order.service';
import { PaymentService } from '../../../core/services/payment.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-doctor-orders',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './doctor-orders.component.html',
})
export class DoctorOrdersComponent implements OnInit {
  private readonly orderService = inject(OrderService);
  private readonly paymentService = inject(PaymentService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly payments = signal<PaymentResponseDto[]>([]);

  ngOnInit(): void {
    this.orderService.getMyOrders().subscribe({
      next: (list) => {
        this.orders.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load orders.'));
      },
    });

    this.paymentService.getMyPayments().subscribe({
      next: (list) => this.payments.set(list),
      error: () => {},
    });
  }
}
