namespace QuickBite.Order;

public static class OrderDomainErrorCodes
{
    public const string OrderCannotBeNull = "Order:000001";

    public const string InvalidOrderStatus = "Order:000002";

    public const string CannotCancelCompletedOrder = "Order:000003";

    public const string CannotUpdateNonDraftOrder = "Order:000004";

    public const string CannotSubmitNonDraftOrder = "Order:000005";

    public const string CannotSubmitEmptyOrder = "Order:000006";

    public const string RefundWindowExpired = "Order:000007";

    public const string BillNotEligibleYet = "Order:000008";

    public const string BillNotIssued = "Order:000009";

    public const string BillDownloadExpired = "Order:000010";

    public const string QuickSignServiceUnavailable = "Order:000011";

    public const string OrderAlreadyConfirmedByCustomer = "Order:000012";
}
