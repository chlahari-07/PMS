import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../core/models/order.model';
import { PaymentStatusDto } from '../../core/models/payment.model';
import { OrderService } from '../../core/services/order.service';
import { PaymentService } from '../../core/services/payment.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-doctor-order-detail',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Order Details</h1>
        <p class="page-subtitle">Line items and payment status</p>
      </div>
      <a routerLink="/doctor/orders" class="btn btn-secondary">← Back to Orders</a>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading order details...</div>
    } @else if (errorMsg()) {
      <div class="alert alert-error">{{ errorMsg() }}</div>
    } @else if (order(); as o) {
      <div class="card mb-2">
        <div class="card-header">
          <h2 class="card-title">Order #{{ o.orderId }}</h2>
          <div style="display: flex; gap: 0.4rem;">
            <app-status-badge [status]="o.orderStatus" />
            <app-status-badge [status]="o.paymentStatus" />
          </div>
        </div>

        <div class="summary-strip">
          <div><span class="text-muted">Order Date:</span> <strong>{{ o.orderDate | date:'medium' }}</strong></div>
          <div><span class="text-muted">Total Amount:</span> <strong>{{ o.totalAmount | currency:'INR' }}</strong></div>
          @if (paymentStatus(); as ps) {
            <div><span class="text-muted">Payment Method:</span> <strong>{{ ps.paymentMethod }}</strong></div>
          }
        </div>

        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Medicine</th>
                <th>Quantity</th>
                <th>Unit Price</th>
                <th>Subtotal</th>
              </tr>
            </thead>
            <tbody>
              @for (item of o.orderItems; track item.orderItemId) {
                <tr>
                  <td><strong>{{ item.drugName }}</strong></td>
                  <td>{{ item.quantity }}</td>
                  <td>{{ item.unitPrice | currency:'INR' }}</td>
                  <td><strong>{{ item.subTotal | currency:'INR' }}</strong></td>
                </tr>
              }
            </tbody>
          </table>
        </div>

        @if (o.orderStatus === 'Pending') {
          <div style="margin-top: 1.25rem; display: flex; justify-content: flex-end;">
            <a routerLink="/doctor/checkout" class="btn btn-primary">Complete or Cancel Payment</a>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .summary-strip {
      display: flex;
      flex-wrap: wrap;
      gap: 1.5rem;
      padding: 0.9rem 1rem;
      background: var(--slate-100);
      border-radius: var(--radius-md);
      margin-bottom: 1rem;
    }
  `],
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
