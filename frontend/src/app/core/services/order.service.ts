import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import {
  AddToCartDto,
  CartResponseDto,
  OrderResponseDto,
  UpdateCartItemDto,
  ValidateOrderResultDto,
} from '../models/order.model';

@Injectable({ providedIn: 'root' })
export class OrderService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/orders';

  readonly cartCount = signal<number>(0);

  getCart(): Observable<CartResponseDto> {
    return this.http.get<CartResponseDto>(`${this.baseUrl}/cart`).pipe(
      tap((cart) => this.updateCartCount(cart))
    );
  }

  addToCart(dto: AddToCartDto): Observable<CartResponseDto> {
    return this.http.post<CartResponseDto>(`${this.baseUrl}/cart`, dto).pipe(
      tap((cart) => this.updateCartCount(cart))
    );
  }

  updateCartItem(itemId: number, dto: UpdateCartItemDto): Observable<CartResponseDto> {
    return this.http.put<CartResponseDto>(`${this.baseUrl}/cart/${itemId}`, dto).pipe(
      tap((cart) => this.updateCartCount(cart))
    );
  }

  removeCartItem(itemId: number): Observable<CartResponseDto> {
    return this.http.delete<CartResponseDto>(`${this.baseUrl}/cart/${itemId}`).pipe(
      tap((cart) => this.updateCartCount(cart))
    );
  }

  clearCart(): Observable<CartResponseDto> {
    return this.http.delete<CartResponseDto>(`${this.baseUrl}/cart`).pipe(
      tap((cart) => this.updateCartCount(cart))
    );
  }

  checkout(): Observable<OrderResponseDto> {
    return this.http.post<OrderResponseDto>(`${this.baseUrl}/checkout`, {}).pipe(
      tap(() => this.cartCount.set(0))
    );
  }

  getCurrentPendingOrder(): Observable<OrderResponseDto> {
    return this.http.get<OrderResponseDto>(`${this.baseUrl}/current-pending`);
  }

  cancelCurrentPendingOrder(): Observable<OrderResponseDto> {
    return this.http.put<OrderResponseDto>(`${this.baseUrl}/current-pending/cancel`, {});
  }

  getMyOrders(): Observable<OrderResponseDto[]> {
    return this.http.get<OrderResponseDto[]>(`${this.baseUrl}/my-orders`);
  }

  getOrderById(orderId: number): Observable<OrderResponseDto> {
    return this.http.get<OrderResponseDto>(`${this.baseUrl}/${orderId}`);
  }

  getAllOrders(): Observable<OrderResponseDto[]> {
    return this.http.get<OrderResponseDto[]>(this.baseUrl);
  }

  validateOrder(orderId: number): Observable<ValidateOrderResultDto> {
    return this.http.get<ValidateOrderResultDto>(`${this.baseUrl}/${orderId}/validate`);
  }

  markAsPickedUp(orderId: number): Observable<OrderResponseDto> {
    return this.http.put<OrderResponseDto>(`${this.baseUrl}/${orderId}/pickup`, {});
  }

  getPickedUpOrders(): Observable<OrderResponseDto[]> {
    return this.http.get<OrderResponseDto[]>(`${this.baseUrl}/picked-up`);
  }

  private updateCartCount(cart: CartResponseDto): void {
    const count = cart?.items?.reduce((sum, item) => sum + item.quantity, 0) ?? 0;
    this.cartCount.set(count);
  }
}
