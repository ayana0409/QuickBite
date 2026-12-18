/**
 * Order Service & Cart Data Types for QuickBite Customer Web
 */

export interface CartItem {
  id: string; // Unique cart item identifier (e.g., foodId-variant-toppings)
  foodItemId: string;
  name: string;
  price: number; // Base price
  unitPrice: number; // Final price per unit including variant & toppings
  imageUrl?: string;
  quantity: number;
  selectedVariant: string | null;
  selectedToppings: string[];
  totalItemPrice: number;
  note?: string;
}

export interface DeliveryAddress {
  receiverName: string;
  phoneNumber: string;
  addressLine: string;
  ward: string;
  district?: string;
  province: string;
  note?: string;
  latitude?: number | null;
  longitude?: number | null;
}

export interface CreateOrderItemPayload {
  foodItemId: string;
  quantity: number;
  selectedVariantName?: string | null;
  selectedToppings: string[];
}

export interface CreateOrderPayload {
  restaurantId: string;
  customerId: string;
  paymentMethod?: PaymentMethodType;
  deliveryAddress: DeliveryAddress;
  deliveryLatitude?: number;
  deliveryLongitude?: number;
  items: CreateOrderItemPayload[];
}

export interface OrderItemDto {
  foodItemId: string;
  foodName: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  selectedVariantName?: string | null;
  selectedToppings: string[];
}

export type OrderStatus =
  | 'Draft'
  | 'Submitted'
  | 'WaitingPayment'
  | 'Confirmed'
  | 'Preparing'
  | 'Delivering'
  | 'Delivered'
  | 'Cancelled'
  | 'Refunding'
  | 'Refunded'
  | string;

export interface OrderDto {
  id: string;
  orderCode: string;
  customerId: string;
  restaurantId: string;
  status: OrderStatus;
  totalAmount: number;
  paymentMethod?: PaymentMethodType;
  paymentTransactionId?: string;
  paymentRefundStatus?: 'NONE' | 'PENDING' | 'REFUNDED' | 'FAILED' | string;
  refundFailureReason?: string;
  deliveryAddress: DeliveryAddress;
  items: OrderItemDto[];
  creationTime: string;
  completedAt?: string | null;
  customerConfirmedAt?: string | null;
  quickSignDocumentCode?: string | null;
  billIssuedAt?: string | null;
  billDownloadExpiresAt?: string | null;
  isRefundable?: boolean;
  refundDeadline?: string | null;
  isBillEligible?: boolean;
  billEligibleAt?: string | null;
  isBillDownloadable?: boolean;
  canConfirmReceipt?: boolean;
}

export interface OrderBillDto {
  orderId: string;
  orderCode: string;
  documentId: string;
  documentCode: string;
  issuedAt: string;
  downloadExpiresAt: string;
  isDownloadable: boolean;
}

export type PaymentMethodType = 'WALLET' | 'MOCK_PAYMENT' | 'COD' | 'BANK_TRANSFER' | 'VNPAY' | string;

export interface PaymentDto {
  id: string;
  orderId: string;
  customerId?: string;
  amount: number;
  status: 'PENDING' | 'SUCCESS' | 'FAILED' | 'REFUNDED' | string;
  method?: PaymentMethodType;
  transactionId?: string;
  paymentUrl?: string;
  failureReason?: string;
  createdAt?: string;
  updatedAt?: string;
}

export type PaymentTransactionType = 'CHARGE' | 'REFUND' | string;
export type PaymentTransactionStatus = 'PENDING' | 'SUCCESS' | 'FAILED' | string;

/**
 * Payment ledger transaction record returned by /api/payments/my-transactions.
 */
export interface PaymentTransactionDto {
  id: string;
  paymentId: string;
  orderId: string;
  customerId: string;
  type: PaymentTransactionType;
  method: PaymentMethodType;
  amount: number;
  currency: string;
  status: PaymentTransactionStatus;
  externalTransactionId?: string;
  idempotencyKey?: string;
  failureReason?: string;
  retryCount?: number;
  createdAt: string;
  updatedAt?: string;
}

export interface TransactionHistoryMeta {
  page: number;
  limit: number;
  total: number;
  totalPages: number;
}

export interface TransactionHistorySummary {
  totalPaidAmount: number;
  totalRefundedAmount: number;
  successfulCount: number;
}

export interface TransactionHistoryResponse {
  items: PaymentTransactionDto[];
  meta: TransactionHistoryMeta;
  summary: TransactionHistorySummary;
}

export interface TransactionHistoryQuery {
  page?: number;
  limit?: number;
  type?: PaymentTransactionType;
  method?: PaymentMethodType;
  status?: PaymentTransactionStatus;
  search?: string;
}

