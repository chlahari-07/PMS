import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  PaymentResponseDto,
  PaymentStatusDto,
  SimulatePaymentRequest,
} from '../models/payment.model';

@Injectable({ providedIn: 'root' })
export class PaymentService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/payments';

  simulatePayment(dto: SimulatePaymentRequest): Observable<PaymentResponseDto> {
    return this.http.post<PaymentResponseDto>(`${this.baseUrl}/simulate`, dto);
  }

  getPaymentByOrder(orderId: number): Observable<PaymentResponseDto> {
    return this.http.get<PaymentResponseDto>(`${this.baseUrl}/order/${orderId}`);
  }

  getPaymentStatus(orderId: number): Observable<PaymentStatusDto> {
    return this.http.get<PaymentStatusDto>(`${this.baseUrl}/order/${orderId}/status`);
  }

  getMyPayments(): Observable<PaymentResponseDto[]> {
    return this.http.get<PaymentResponseDto[]>(`${this.baseUrl}/my-payments`);
  }
}
