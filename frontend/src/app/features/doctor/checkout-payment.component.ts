import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../core/models/order.model';
import { PaymentMethod, PaymentOutcome, PaymentResponseDto } from '../../core/models/payment.model';
import { OrderService } from '../../core/services/order.service';
import { PaymentService } from '../../core/services/payment.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-checkout-payment',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Checkout & Payment Simulation</h1>
        <p class="page-subtitle">Complete, retry, or cancel your current pending order</p>
      </div>
      <a routerLink="/doctor/orders" class="btn btn-secondary">Order History</a>
    </div>

    @if (loading()) {
      <div class="card loading-state">Checking pending order...</div>
    } @else if (!pendingOrder()) {
      <div class="card empty-state">
        <p>You have no pending order awaiting payment.</p>
        <div style="display: flex; gap: 0.75rem; justify-content: center; margin-top: 1rem;">
          <a routerLink="/doctor/cart" class="btn btn-primary">Go to Cart</a>
          <a routerLink="/doctor/medicines" class="btn btn-secondary">Browse Medicines</a>
        </div>
      </div>
    } @else {
      <div class="checkout-grid">
        <div class="card">
          <div class="card-header">
            <h2 class="card-title">Order #{{ pendingOrder()!.orderId }}</h2>
            <div style="display: flex; gap: 0.4rem;">
              <app-status-badge [status]="pendingOrder()!.orderStatus" />
              <app-status-badge [status]="pendingOrder()!.paymentStatus" />
            </div>
          </div>

          <p class="text-muted" style="margin-top: 0;">
            Placed on {{ pendingOrder()!.orderDate | date:'medium' }}
          </p>

          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Medicine</th>
                  <th>Qty</th>
                  <th>Unit Price</th>
                  <th>Subtotal</th>
                </tr>
              </thead>
              <tbody>
                @for (item of pendingOrder()!.orderItems; track item.orderItemId) {
                  <tr>
                    <td>{{ item.drugName }}</td>
                    <td>{{ item.quantity }}</td>
                    <td>{{ item.unitPrice | currency:'INR' }}</td>
                    <td><strong>{{ item.subTotal | currency:'INR' }}</strong></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          <div class="order-total-row">
            <span>Total Payable</span>
            <span class="order-total-amount">{{ pendingOrder()!.totalAmount | currency:'INR' }}</span>
          </div>
        </div>

        <div class="card">
          <h2 class="card-title mb-2">Simulate Payment</h2>

          @if (lastPayment(); as pay) {
            <div class="alert" [class.alert-success]="pay.paymentStatus === 'Successful'" [class.alert-error]="pay.paymentStatus === 'Failed'">
              Last attempt (#{{ pay.paymentId }} via {{ pay.paymentMethod }}):
              <strong>{{ pay.paymentStatus }}</strong>.
              @if (pay.paymentStatus === 'Failed') {
                <span> You can retry payment below or cancel the order.</span>
              }
            </div>
          }

          @if (errorMsg()) {
            <div class="alert alert-error">{{ errorMsg() }}</div>
          }

          <form [formGroup]="form" (ngSubmit)="simulatePayment()">
            <div class="form-group">
              <label class="form-label" for="paymentMethod">Payment Method</label>
              <select id="paymentMethod" class="form-control" formControlName="paymentMethod">
                <option value="UPI">UPI</option>
                <option value="Card">Card</option>
                <option value="Net Banking">Net Banking</option>
                <option value="Cash">Cash</option>
              </select>
            </div>

            <div class="form-group">
              <label class="form-label" for="outcome">Simulation Outcome</label>
              <select id="outcome" class="form-control" formControlName="outcome">
                <option value="Success">Success (Verify Order)</option>
                <option value="Failure">Failure (Test Retry Flow)</option>
              </select>
            </div>

            <div style="display: flex; flex-direction: column; gap: 0.65rem; margin-top: 1.25rem;">
              <button type="submit" class="btn btn-primary" [disabled]="processing()">
                {{ processing() ? 'Processing Payment...' : (pendingOrder()!.paymentStatus === 'Failed' ? 'Retry Payment' : 'Pay Now') }}
              </button>

              <button type="button" class="btn btn-danger" [disabled]="processing()" (click)="cancelOrder()">
                Cancel Pending Order
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
  styles: [`
    .checkout-grid {
      display: grid;
      grid-template-columns: 1.4fr 1fr;
      gap: 1.25rem;
      align-items: start;
    }
    .order-total-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-top: 1rem;
      padding-top: 1rem;
      border-top: 1px solid var(--slate-200);
      font-weight: 700;
    }
    .order-total-amount {
      font-size: 1.35rem;
      color: var(--primary);
    }
    @media (max-width: 900px) {
      .checkout-grid {
        grid-template-columns: 1fr;
      }
    }
  `],
})
export class CheckoutPaymentComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly orderService = inject(OrderService);
  private readonly paymentService = inject(PaymentService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly loading = signal(true);
  readonly processing = signal(false);
  readonly errorMsg = signal<string | null>(null);
  readonly pendingOrder = signal<OrderResponseDto | null>(null);
  readonly lastPayment = signal<PaymentResponseDto | null>(null);

  readonly form = this.fb.nonNullable.group({
    paymentMethod: ['UPI' as PaymentMethod, Validators.required],
    outcome: ['Success' as PaymentOutcome, Validators.required],
  });

  ngOnInit(): void {
    this.loadPendingOrder();
  }

  loadPendingOrder(): void {
    this.loading.set(true);
    this.orderService.getCurrentPendingOrder().subscribe({
      next: (order) => {
        this.pendingOrder.set(order);
        this.loading.set(false);
      },
      error: () => {
        this.pendingOrder.set(null);
        this.loading.set(false);
      },
    });
  }

  simulatePayment(): void {
    this.processing.set(true);
    this.errorMsg.set(null);

    this.paymentService.simulatePayment(this.form.getRawValue()).subscribe({
      next: (res) => {
        this.processing.set(false);
        this.lastPayment.set(res);
        if (res.paymentStatus === 'Successful') {
          this.toast.success(`Payment successful for Order #${res.orderId}!`);
          this.router.navigate(['/doctor/orders', res.orderId]);
        } else {
          this.toast.warning('Payment failed. You may retry or cancel the order.');
          this.loadPendingOrder();
        }
      },
      error: (err) => {
        this.processing.set(false);
        this.errorMsg.set(extractApiError(err, 'Payment simulation failed.'));
      },
    });
  }

  cancelOrder(): void {
    this.processing.set(true);
    this.errorMsg.set(null);

    this.orderService.cancelCurrentPendingOrder().subscribe({
      next: (order) => {
        this.processing.set(false);
        this.toast.info(`Order #${order.orderId} has been cancelled.`);
        this.pendingOrder.set(null);
        this.router.navigate(['/doctor/orders']);
      },
      error: (err) => {
        this.processing.set(false);
        this.errorMsg.set(extractApiError(err, 'Could not cancel order.'));
      },
    });
  }
}
