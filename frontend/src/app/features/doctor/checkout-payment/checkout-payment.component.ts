import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../../core/models/order.model';
import { PaymentMethod, PaymentOutcome, PaymentResponseDto } from '../../../core/models/payment.model';
import { OrderService } from '../../../core/services/order.service';
import { PaymentService } from '../../../core/services/payment.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-checkout-payment',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './checkout-payment.component.html',
  styleUrl: './checkout-payment.component.css',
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
