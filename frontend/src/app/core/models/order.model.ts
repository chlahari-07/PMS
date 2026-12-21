export interface AddToCartDto {
  drugId: number;
  quantity: number;
}

export interface UpdateCartItemDto {
  quantity: number;
}

export interface CartItemResponseDto {
  cartItemId: number;
  cartId: number;
  drugId: number;
  drugName: string;
  quantity: number;
  unitPrice: number;
  subTotal: number;
}

export interface CartResponseDto {
  cartId: number;
  doctorId: number;
  updatedAt: string;
  totalAmount: number;
  items: CartItemResponseDto[];
}

export interface OrderItemResponseDto {
  orderItemId: number;
  orderId: number;
  drugId: number;
  drugName: string;
  quantity: number;
  unitPrice: number;
  unitCost?: number | null;
  totalCost?: number | null;
  subTotal: number;
}

export interface OrderResponseDto {
  orderId: number;
  doctorID: number;
  orderDate: string;
  totalAmount: number;
  orderStatus: string;
  paymentStatus: string;
  orderItems: OrderItemResponseDto[];
}

export interface ValidateOrderResultDto {
  orderId: number;
  isValid: boolean;
  currentStatus: string;
  paymentStatus: string;
  totalAmount: number;
  itemCount: number;
  message: string;
}
