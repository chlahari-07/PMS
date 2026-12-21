export type PaymentMethod = 'UPI' | 'Card' | 'Net Banking' | 'Cash';
export type PaymentOutcome = 'Success' | 'Failure';

export interface SimulatePaymentRequest {
  paymentMethod: PaymentMethod;
  outcome: PaymentOutcome;
}

export interface PaymentResponseDto {
  paymentId: number;
  orderId: number;
  amount: number;
  paymentDate: string;
  paymentMethod: string;
  paymentStatus: string;
}

export interface PaymentStatusDto {
  orderId: number;
  paymentStatus: string;
  paymentMethod: string;
  amount: number;
  paymentDate: string;
}
