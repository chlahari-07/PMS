import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../../core/models/order.model';
import { PaymentStatusDto } from '../../../core/models/payment.model';
import { OrderService } from '../../../core/services/order.service';
import { PaymentService } from '../../../core/services/payment.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-doctor-order-detail',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './doctor-order-detail.component.html',
  styleUrl: './doctor-order-detail.component.css',
})
export class DoctorOrderDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly orderService = inject(OrderService);
  private readonly paymentService = inject(PaymentService);

  readonly loading = signal(true);
  readonly errorMsg = signal<string | null>(null);
  readonly order = signal<OrderResponseDto | null>(null);
  readonly paymentStatus = signal<PaymentStatusDto | null>(null);

  ngOnInit(): void {
    const orderId = Number(this.route.snapshot.paramMap.get('id'));
    if (!orderId) {
      this.errorMsg.set('Invalid order ID.');
      this.loading.set(false);
      return;
    }

    this.orderService.getOrderById(orderId).subscribe({
      next: (o) => {
        this.order.set(o);
        this.loading.set(false);
      },
      error: (err) => {
        this.errorMsg.set(extractApiError(err, 'Order not found.'));
        this.loading.set(false);
      },
    });

    this.paymentService.getPaymentStatus(orderId).subscribe({
      next: (ps) => this.paymentStatus.set(ps),
      error: () => {},
    });
  }
}
