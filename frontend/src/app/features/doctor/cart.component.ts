import { CurrencyPipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CartItemResponseDto, CartResponseDto } from '../../core/models/order.model';
import { OrderService } from '../../core/services/order.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';

@Component({
  selector: 'app-cart',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Shopping Cart</h1>
        <p class="page-subtitle">Review quantities before checking out</p>
      </div>
      <a routerLink="/doctor/medicines" class="btn btn-secondary">Continue Browsing</a>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading your cart...</div>
    } @else if (!cart() || cart()!.items.length === 0) {
      <div class="card empty-state">
        <p>Your shopping cart is empty.</p>
        <a routerLink="/doctor/medicines" class="btn btn-primary mt-1">Browse Medicines</a>
      </div>
    } @else {
      <div class="card">
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Medicine</th>
                <th>Unit Price</th>
                <th>Quantity</th>
                <th>Subtotal</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              @for (item of cart()!.items; track item.cartItemId) {
                <tr>
                  <td><strong>{{ item.drugName }}</strong></td>
                  <td>{{ item.unitPrice | currency:'INR' }}</td>
                  <td>
                    <div style="display: flex; gap: 0.4rem; align-items: center;">
                      <input
                        type="number"
                        class="form-control"
                        style="width: 80px;"
                        min="1"
                        max="1000"
                        [ngModel]="item.quantity"
                        (ngModelChange)="updateQuantity(item, $event)"
                      />
                    </div>
                  </td>
                  <td><strong>{{ item.subTotal | currency:'INR' }}</strong></td>
                  <td class="text-right">
                    <button type="button" class="btn btn-danger btn-sm" (click)="removeItem(item)">
                      Remove
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>

        <div class="cart-summary">
          <button type="button" class="btn btn-secondary" (click)="clearCart()" [disabled]="submitting()">
            Clear Cart
          </button>
          <div class="cart-total-box">
            <div>
              <span class="text-muted">Total Amount:</span>
              <span class="cart-total">{{ cart()!.totalAmount | currency:'INR' }}</span>
            </div>
            <button type="button" class="btn btn-primary" (click)="checkout()" [disabled]="submitting()">
              {{ submitting() ? 'Creating Order...' : 'Proceed to Checkout' }}
            </button>
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    .cart-summary {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
      margin-top: 1.5rem;
      padding-top: 1.25rem;
      border-top: 1px solid var(--slate-200);
    }
    .cart-total-box {
      display: flex;
      align-items: center;
      gap: 1.25rem;
      flex-wrap: wrap;
    }
    .cart-total {
      font-size: 1.35rem;
      font-weight: 800;
      color: var(--primary);
      margin-left: 0.5rem;
    }
  `],
})
export class CartComponent implements OnInit {
  private readonly orderService = inject(OrderService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly cart = signal<CartResponseDto | null>(null);

  ngOnInit(): void {
    this.loadCart();
  }

  loadCart(): void {
    this.loading.set(true);
    this.orderService.getCart().subscribe({
      next: (c) => {
        this.cart.set(c);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load cart.'));
      },
    });
  }

  updateQuantity(item: CartItemResponseDto, newQty: number): void {
    const qty = Number(newQty);
    if (!qty || qty < 1) return;
    this.orderService.updateCartItem(item.cartItemId, { quantity: qty }).subscribe({
      next: (updated) => {
        this.cart.set(updated);
        this.toast.success('Cart updated.');
      },
      error: (err) => {
        this.toast.error(extractApiError(err, 'Failed to update quantity.'));
        this.loadCart();
      },
    });
  }

  removeItem(item: CartItemResponseDto): void {
    this.orderService.removeCartItem(item.cartItemId).subscribe({
      next: (updated) => {
        this.cart.set(updated);
        this.toast.success(`${item.drugName} removed from cart.`);
      },
      error: (err) => this.toast.error(extractApiError(err, 'Failed to remove item.')),
    });
  }

  clearCart(): void {
    this.submitting.set(true);
    this.orderService.clearCart().subscribe({
      next: (updated) => {
        this.cart.set(updated);
        this.submitting.set(false);
        this.toast.success('Cart cleared.');
      },
      error: (err) => {
        this.submitting.set(false);
        this.toast.error(extractApiError(err, 'Failed to clear cart.'));
      },
    });
  }

  checkout(): void {
    this.submitting.set(true);
    this.orderService.checkout().subscribe({
      next: (order) => {
        this.submitting.set(false);
        this.toast.success(`Order #${order.orderId} created! Complete payment to verify.`);
        this.router.navigate(['/doctor/checkout']);
      },
      error: (err) => {
        this.submitting.set(false);
        this.toast.error(extractApiError(err, 'Checkout failed.'));
      },
    });
  }
}
