import { CurrencyPipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CartItemResponseDto, CartResponseDto } from '../../../core/models/order.model';
import { OrderService } from '../../../core/services/order.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';

@Component({
  selector: 'app-cart',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe],
  templateUrl: './cart.component.html',
  styleUrl: './cart.component.css',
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
