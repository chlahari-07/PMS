import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { OrderResponseDto, ValidateOrderResultDto } from '../../core/models/order.model';
import { OrderService } from '../../core/services/order.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-admin-orders',
  standalone: true,
  imports: [CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Order Management &amp; Pickup</h1>
        <p class="page-subtitle">Validate paid orders and mark verified orders as picked up</p>
      </div>
      <div style="display: flex; gap: 0.5rem;">
        <button
          type="button"
          class="btn"
          [class.btn-primary]="viewMode() === 'all'"
          [class.btn-secondary]="viewMode() !== 'all'"
          (click)="switchView('all')"
        >
          All Orders
        </button>
        <button
          type="button"
          class="btn"
          [class.btn-primary]="viewMode() === 'pickedUp'"
          [class.btn-secondary]="viewMode() !== 'pickedUp'"
          (click)="switchView('pickedUp')"
        >
          Picked Up Orders
        </button>
      </div>
    </div>

    @if (validationResult(); as v) {
      <div class="alert" [class.alert-success]="v.isValid" [class.alert-warning]="!v.isValid">
        <strong>Validation for Order #{{ v.orderId }}:</strong> {{ v.message }}
        (Status: {{ v.currentStatus }}, Payment: {{ v.paymentStatus }}, Items: {{ v.itemCount }}, Total: {{ v.totalAmount | currency:'INR' }})
      </div>
    }

    <div class="card">
      @if (loading()) {
        <div class="loading-state">Loading orders...</div>
      } @else if (orders().length === 0) {
        <div class="empty-state">No orders found for this view.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Order #</th>
                <th>Doctor ID</th>
                <th>Date</th>
                <th>Items</th>
                <th>Total</th>
                <th>Order Status</th>
                <th>Payment</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (o of orders(); track o.orderId) {
                <tr>
                  <td><strong>#{{ o.orderId }}</strong></td>
                  <td>#{{ o.doctorID }}</td>
                  <td>{{ o.orderDate | date:'medium' }}</td>
                  <td>{{ o.orderItems.length }}</td>
                  <td>{{ o.totalAmount | currency:'INR' }}</td>
                  <td><app-status-badge [status]="o.orderStatus" /></td>
                  <td><app-status-badge [status]="o.paymentStatus" /></td>
                  <td>
                    <div class="actions-cell">
                      <button type="button" class="btn btn-secondary btn-sm" (click)="validateOrder(o)">
                        Validate
                      </button>
                      @if (o.orderStatus === 'Verified') {
                        <button type="button" class="btn btn-success btn-sm" (click)="markPickedUp(o)">
                          Mark Picked Up
                        </button>
                      }
                      <button type="button" class="btn btn-secondary btn-sm" (click)="selectedOrder.set(o)">
                        Items
                      </button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>

    @if (selectedOrder(); as sel) {
      <div class="modal-backdrop">
        <div class="modal-card">
          <div class="modal-header">
            <h2 class="card-title">Order #{{ sel.orderId }} Items</h2>
            <button type="button" class="btn btn-secondary btn-sm" (click)="selectedOrder.set(null)">✕</button>
          </div>
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Drug</th>
                  <th>Qty</th>
                  <th>Unit Price</th>
                  <th>Subtotal</th>
                </tr>
              </thead>
              <tbody>
                @for (item of sel.orderItems; track item.orderItemId) {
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
          <div class="modal-footer">
            <button type="button" class="btn btn-primary" (click)="selectedOrder.set(null)">Close</button>
          </div>
        </div>
      </div>
    }
  `,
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
