# Phân Tích & Thiết Kế Hệ Thống: Xuất Hóa Đơn Điện Tử Ký Số QuickSign & Khóa Hoàn Tiền Sau 24 Giờ

## 1. Tổng Quan & Quy Tắc Nghiệp Vụ (Business Rules)

Tài liệu này mô tả thiết kế tổng thể cho tính năng **xuất hóa đơn điện tử (Electronic Bill / Receipt) ký số qua QuickSign** và **khóa hoàn tiền sau 1 ngày (24 giờ)** trên hệ thống **QuickBite**.

### 1.1. Quy tắc khóa hoàn tiền sau 24 giờ
- **Điều kiện áp dụng**: Đơn hàng ở trạng thái `Completed` quá `RefundWindowHours` (mặc định **`24` giờ**, cấu hình qua `appsettings.json` / biến môi trường của `quick-bite-order`), **hoặc** khách hàng đã bấm xác nhận **"Đã nhận hàng"** (`CustomerConfirmedAt != null`).
- **Phạm vi khóa**: Chặn hoàn tiền **tuyệt đối cho mọi vai trò** (`Customer`, `Merchant`, `Admin`) khi `CustomerConfirmedAt != null` (`Order:000012`) hoặc `DateTime.UtcNow > EffectiveCompletedAt + RefundWindowHours` (`Order:000007`).
- **Xác định mốc hoàn thành (`EffectiveCompletedAt`)**:
  - Đơn hàng mới khi chuyển sang `Completed` tự động ghi nhận `CompletedAt = DateTime.UtcNow`.
  - **Fallback cho đơn cũ** (chưa có cột `CompletedAt`): Lấy `ChangedAt` mới nhất trong `OrderStatusHistories` có `ToStatus == OrderStatus.Completed`; nếu không có, fallback về `LastModificationTime ?? CreationTime`.

### 1.2. Quy tắc xác nhận "Đã nhận hàng" (`ConfirmReceipt`)
- **Mục đích**: Cho phép khách hàng xác nhận đã nhận đúng món ăn ngay sau khi đơn hoàn thành (trong vòng 24 giờ) để mở khóa xuất hóa đơn điện tử sớm mà không cần chờ hết 24 giờ.
- **Phân quyền & điều kiện**:
  - Chỉ **chủ đơn hàng** (`CurrentUser.Id == order.CustomerId`, trả `403` nếu không phải) mới có quyền gọi `POST /api/app/order/{id}/confirm-receipt`.
  - Đơn hàng phải đang ở trạng thái `Completed` (nếu khác trả `Order:000002`).
  - Gọi lại khi `CustomerConfirmedAt != null` mang tính **idempotent** (trả về `200 OK` cùng `OrderDto` hiện có mà không ghi trùng lịch sử).
  - Trên giao diện, nút **"Đã nhận hàng"** chỉ hiển thị khi `CanConfirmReceipt == true` (`Status == Completed`, chưa xác nhận, và còn trong cửa sổ `RefundWindowHours`).
- **Tác động**:
  - Giữ nguyên `Status = OrderStatus.Completed`, gán `CustomerConfirmedAt = DateTime.UtcNow`, ghi `OrderStatusHistory` với `ChangedBy = ChangedBy.Customer`.
  - **Khóa hoàn tiền ngay lập tức** (ẩn nút hoàn tiền trên UI và chặn API `POST /refund` với mã `Order:000012` — `OrderAlreadyConfirmedByCustomer`).
  - **Mở khóa xuất hóa đơn ngay lập tức** (`IsBillEligible = true`).

### 1.3. Quy tắc xuất & tải lại hóa đơn điện tử
- **Điều kiện mở khóa xuất bill**: Chỉ cho phép xuất bill khi đơn hàng ở trạng thái `Completed` **và** (`DateTime.UtcNow >= EffectiveCompletedAt + RefundWindowHours` **hoặc** `CustomerConfirmedAt != null`).
- **Cơ chế kích hoạt**: **On-demand + Idempotent**.
  - Khi `Customer`, `Merchant` (chủ nhà hàng), hoặc `Admin` yêu cầu xuất bill lần đầu: `quick-bite-order` sinh file PDF bằng `QuestPDF`, gọi API QuickSign để ký số PAdES-BES, lưu metadata vào MySQL và trả kết quả (dùng khóa theo `orderId` để chống race condition khi bấm trùng).
  - Các lần gọi `POST` xuất bill tiếp theo trả về ngay metadata bill hiện có (không sinh lại, không ký lại).
- **Chính sách lưu trữ & thời hạn tải (Không lưu file PDF trên QuickBite)**:
  - QuickBite **không lưu** file nhị phân PDF trên hệ thống của mình, chỉ lưu metadata định danh từ QuickSign: `QuickSignDocumentId` (tùy chọn), `QuickSignDocumentCode` (bắt buộc), `BillIssuedAt`, `BillDownloadExpiresAt`.
  - Thời hạn cho phép tải lại file PDF là **`2` tháng** kể từ thời điểm yêu cầu tạo bill (`BillDownloadExpiresAt = BillIssuedAt.AddMonths(BillDownloadRetentionMonths)`, mặc định `2` tháng).
  - Trong hạn 2 tháng (`DateTime.UtcNow <= BillDownloadExpiresAt`): `quick-bite-order` gọi sang QuickSign để tải lại luồng nhị phân PDF đã ký (ưu tiên `GET /api/v1/documents/{id}/download`, fallback sang `GET /api/v1/documents/code/{documentCode}/download`, có cơ chế retry khi gặp `503` kèm `Retry-After`) và stream nguyên vẹn về client.
  - Quá hạn 2 tháng (`DateTime.UtcNow > BillDownloadExpiresAt`): từ chối tải file với mã lỗi `Order:000010` (`BillDownloadExpired`), nhưng **vẫn giữ** `QuickSignDocumentCode` để tra cứu xác thực khi cần.
- **Danh tính ký số trên QuickSign**:
  - Sử dụng **1 API Key hệ thống** (`X-API-Key`, scope `sign`) của QuickBite, ký bằng chứng thư mặc định của tài khoản QuickBite (`CertificateId` optional).

---

## 2. Kiến Trúc Tổng Thể & Biểu Đồ Luồng (Sequence Diagrams)

### 2.1. Luồng khóa hoàn tiền sau 24 giờ
```mermaid
sequenceDiagram
    actor User as Customer / Merchant / Admin
    participant GW as API Gateway (NestJS)
    participant Order as QuickBite.Order (.NET)
    participant DB as MySQL (OrderDb)

    User->>GW: POST /order/api/app/order/{id}/refund
    GW->>Order: Forward request + JWT
    Order->>DB: Load Order + StatusHistories
    Order->>Order: EffectiveCompletedAt = Order.GetEffectiveCompletedAt()
    alt Status != Completed
        Order-->>GW: 400 Order:000002 (InvalidOrderStatus)
    else CustomerConfirmedAt != null
        Order-->>GW: 400 Order:000012 (OrderAlreadyConfirmedByCustomer)
    else UtcNow > EffectiveCompletedAt + RefundWindowHours
        Order-->>GW: 400 Order:000007 (RefundWindowExpired)
    else Trong hạn 24h & chưa xác nhận nhận hàng
        Order->>Order: RequestRefund() -> Status = Refunding
        Order->>DB: Save + Outbox OrderRefundRequestedEto
        Order-->>GW: 200 OK
    end
    GW-->>User: Response
```

### 2.2. Luồng yêu cầu xuất hóa đơn điện tử lần đầu (On-demand + Idempotent)
```mermaid
sequenceDiagram
    actor User as Customer / Merchant / Admin
    participant GW as API Gateway (NestJS)
    participant Order as QuickBite.Order (.NET)
    participant PDF as QuestPDF Generator
    participant QS as QuickSign API
    participant DB as MySQL (OrderDb)

    User->>GW: POST /order/api/app/order/{id}/bill
    GW->>Order: Forward request + JWT
    Order->>DB: Load Order + Items + DeliveryAddress + StatusHistories
    Order->>Order: Kiểm tra quyền & Completed && (quá 24h || CustomerConfirmedAt != null)
    alt Đã có QuickSignDocumentId hoặc QuickSignDocumentCode
        Order-->>GW: 200 OK (OrderBillDto hiện có - Idempotent)
    else Chưa có bill
        Order->>PDF: GeneratePdf(order)
        PDF-->>Order: byte[] unsignedPdf
        Order->>QS: POST /api/v1/sign/pdf (X-API-Key, multipart file)
        QS-->>Order: 200 OK (application/pdf + X-Document-Code + optional X-Document-Id)
        Order->>Order: MarkBillIssued(docId, docCode, utcNow, utcNow.AddMonths(2))
        Order->>DB: Save Order (Lock theo OrderId)
        Order-->>GW: 200 OK (OrderBillDto)
    end
    GW-->>User: Response JSON
```

### 2.3. Luồng tải lại hóa đơn PDF đã ký (trong hạn 2 tháng)
```mermaid
sequenceDiagram
    actor User as Customer / Merchant / Admin
    participant GW as API Gateway (NestJS)
    participant Order as QuickBite.Order (.NET)
    participant QS as QuickSign API
    participant DB as MySQL (OrderDb)

    User->>GW: GET /order/api/app/order/{id}/bill/download
    GW->>Order: Forward request + JWT (responseType: arraybuffer)
    Order->>DB: Load Order
    Order->>Order: Kiểm tra quyền & đã xuất bill chưa
    alt Chưa xuất bill
        Order-->>GW: 400 Order:000009 (BillNotIssued)
    else UtcNow > BillDownloadExpiresAt
        Order-->>GW: 400 Order:000010 (BillDownloadExpired)
    else Còn hạn tải (<= 2 tháng)
        Order->>QS: GET /documents/{id}/download (fallback /documents/code/{code}/download, retry 503)
        QS-->>Order: 200 OK (Binary PDF stream)
        Order-->>GW: 200 OK (application/pdf, Content-Disposition, X-Document-Code)
        GW-->>User: Binary PDF (giữ nguyên byte chữ ký PAdES)
    end
```

---

## 3. Thiết Kế Dữ Liệu & API Contract

### 3.1. Cơ sở dữ liệu MySQL (`Orders` table trong `quick-bite-order`)
Bổ sung 6 cột mới trên bảng `Orders`:
- `CompletedAt` (`datetime(6)`, nullable)
- `CustomerConfirmedAt` (`datetime(6)`, nullable)
- `QuickSignDocumentId` (`varchar(64)`, nullable)
- `QuickSignDocumentCode` (`varchar(64)`, nullable, indexed)
- `BillIssuedAt` (`datetime(6)`, nullable)
- `BillDownloadExpiresAt` (`datetime(6)`, nullable)

### 3.2. Mã lỗi Domain mới (`OrderDomainErrorCodes.cs`, đã localize `en.json` & `vi.json`)
- `Order:000007` (`RefundWindowExpired`): Đơn hàng đã hoàn thành quá 24 giờ, không thể hoàn tiền.
- `Order:000008` (`BillNotEligibleYet`): Đơn hàng chưa đủ điều kiện xuất hóa đơn điện tử.
- `Order:000009` (`BillNotIssued`): Đơn hàng chưa được xuất hóa đơn điện tử.
- `Order:000010` (`BillDownloadExpired`): Hóa đơn điện tử đã quá thời hạn tải lại (2 tháng).
- `Order:000011` (`QuickSignServiceUnavailable`): Hệ thống xuất hóa đơn điện tử đang tạm thời gián đoạn.
- `Order:000012` (`OrderAlreadyConfirmedByCustomer`): Đơn hàng đã được khách hàng xác nhận nhận hàng trước đó.

### 3.3. DTO, Endpoints & UI/UX
- **`OrderDto`**: Bổ sung `CompletedAt`, `CustomerConfirmedAt`, `CanConfirmReceipt`, `QuickSignDocumentCode`, `BillIssuedAt`, `BillDownloadExpiresAt`, `IsRefundable`, `RefundDeadline`, `IsBillEligible`, `BillEligibleAt`, `IsBillDownloadable`.
- **`OrderBillDto`**: `{ orderId, orderCode, documentId, documentCode, issuedAt, downloadExpiresAt, isDownloadable }`.
- **Endpoints mới (`quick-bite-order`)**:
  - `POST /api/app/order/{id}/confirm-receipt` (`OrderAppService.ConfirmReceiptAsync`): Khách hàng xác nhận đã nhận hàng trong hạn 24h, trả về `OrderDto`.
  - `POST /api/app/order/{id}/bill` (`OrderBillController.IssueBillAsync`): Xuất bill (idempotent), trả về `OrderBillDto`.
  - `GET /api/app/order/{id}/bill/download` (`OrderBillController.DownloadBillAsync`): Tải file PDF đã ký (`application/pdf`).
- **Mẫu PDF `QuestPDF`**: Khổ A4 Portrait thuần tiếng Việt, sử dụng font `Lato` đi kèm QuestPDF (hỗ trợ đầy đủ dấu tiếng Việt), hiển thị thương hiệu QuickBite, mã đơn, thông tin khách hàng, thông tin thanh toán (ngày đặt/hoàn thành, phương thức, mã giao dịch hiển thị trên 1 dòng), bảng món ăn (kèm phân loại/topping), dòng `Tổng cộng:` trên 1 hàng, lời cảm ơn thân thiện và chừa vùng chân trang cuối bên phải (`xRatio: 0.60, yRatio: 0.05, widthPt: 200, heightPt: 60`) cho chữ ký số + QR.
- **API Gateway (`quick-bite-api-gateway`)**: Proxy route `/bill/download` dùng `responseType: 'arraybuffer'` để không làm hỏng byte chữ ký PAdES; tăng timeout lên `60000ms` và tắt retry (`maxAttempts = 1`) cho `/bill`; expose header `Content-Disposition` & `X-Document-Code`.
- **UI/UX (Customer Web, Admin Portal, Merchant Portal)**: Sử dụng câu chữ tiếng Việt tự nhiên, không hiển thị thuật ngữ kỹ thuật nội bộ; ẩn nút hoàn tiền và nút xác nhận nhận hàng khi đơn đã quá hạn 24h hoặc đã xác nhận nhận hàng.

---

## 4. Lộ Trình Triển Khai & Cấu Hình

| Bước | Tên bước | Phạm vi chính | Trạng thái |
| :---: | :--- | :--- | :---: |
| **Bước 1** | **Domain Model, MySQL Migration & Quy tắc khóa hoàn tiền 24h** | Bổ sung cột trên `Order`, domain methods, `OrderDomainErrorCodes`, `OrderBillingOptions`, MySQL Migration & Unit Tests (`quick-bite-order`). | Hoàn thành |
| **Bước 2** | **Bộ sinh PDF tiếng Việt & QuickSign Client** | Cài `QuestPDF`, nhúng font `Lato`, xây dựng `QuestPdfOrderBillGenerator` và `QuickSignHttpClient` (`quick-bite-order`). | Hoàn thành |
| **Bước 3** | **API Xuất & Tải Hóa Đơn** | Xây dựng `OrderBillAppService` + `OrderBillController`, khóa chống double-click, localization `en.json` & `vi.json` (`quick-bite-order`). | Hoàn thành |
| **Bước 4** | **Binary PDF Proxy & Timeout** | Cập nhật `ProxyController` (`arraybuffer`, `60000ms`) và CORS exposed headers (`quick-bite-api-gateway`). | Hoàn thành |
| **Bước 5** | **Giao diện Khách hàng** | BFF routes, ẩn nút hoàn tiền khi hết hạn, card Hóa đơn điện tử & nút **"Đã nhận hàng"** (`quick-bite-customer-web`). | Hoàn thành |
| **Bước 6** | **Giao diện Admin & Merchant** | `OrderElectronicBillCard` tích hợp trên `OrderDetailDrawer` (Admin) và `OrderDetailModal` (Merchant) (`quick-bite-admin-portal`). | Hoàn thành |
| **Bổ sung** | **Xác nhận "Đã nhận hàng"** | `CustomerConfirmedAt`, `ConfirmReceiptAsync`, `Order:000012`, UI nút **"Đã nhận hàng"** + modal xác nhận. | Hoàn thành |

### Cấu hình cần bổ sung trên `quick-bite-order`
```json
{
  "Billing": {
    "RefundWindowHours": 24,
    "BillDownloadRetentionMonths": 2
  },
  "QuickSign": {
    "BaseUrl": "https://<quicksign-host>",
    "ApiKey": "<QUICKSIGN_API_KEY>",
    "CertificateId": "",
    "TimeoutSeconds": 30,
    "DownloadRetryCount": 3,
    "MaxRetryAfterSeconds": 5,
    "DefaultReason": "QuickBite Electronic Receipt",
    "DefaultLocation": "Vietnam"
  }
}
```
> **Lưu ý bảo mật**: Không commit `QuickSign:ApiKey` thật vào Git; truyền qua biến môi trường (`QuickSign__ApiKey`) hoặc Secret Manager khi triển khai.

---

## 5. Chiến Lược Kiểm Thử Tổng Thể

1. **Unit Tests (`QuickBite.Order.Domain.Tests`)**: Kiểm tra gán `CompletedAt`, fallback đơn cũ qua `StatusHistories`, chặn hoàn tiền sau 24h (`Order:000007`), mở khóa xuất bill sau 24h, hết hạn tải bill sau 2 tháng.
2. **Integration Test**: Sinh PDF tiếng Việt, ký số qua `POST /api/v1/sign/pdf`, tải lại qua `GET /api/app/order/{id}/bill/download` đi xuyên `quick-bite-api-gateway`, sau đó xác thực file tải về bằng `POST /api/v1/verify/file` của QuickSign phải đạt `isValid: true` (`VALID`).
3. **Frontend Build & UI**: Kiểm tra `tsc --noEmit` / `npm run build` và test thực tế 4 trạng thái hóa đơn trên Customer Web, Admin Portal, Merchant Portal.
