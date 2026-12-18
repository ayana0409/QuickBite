# 📘 Hướng dẫn Triển khai Identity Service & Order Service (.NET / ABP Framework)

> Tài liệu chuẩn kỹ thuật phản ánh **100% mã nguồn thực tế** của hai service lõi trong hệ thống QuickBite:
> - **Identity Service:** `.NET`, `ABP Framework`, `OpenIddict`, `PostgreSQL`
> - **Order Service:** `.NET`, `ABP Framework`, `MassTransit (Kafka Saga)`, `MySQL`

---

## 📑 Mục lục

1. [Cấu trúc Solution & Projects](#1-cấu-trúc-solution--projects)
2. [Identity Service (.NET / ABP / PostgreSQL)](#2-identity-service-net-10--abp--postgresql)
3. [Order Service (.NET / ABP / MySQL / MassTransit)](#3-order-service-net-10--abp--mysql--masstransit)
4. [Quy trình Saga Orchestration & State Machine](#4-quy-trình-saga-orchestration--state-machine)
5. [Độ tin cậy dữ liệu: Outbox & Inbox Pattern](#5-độ-tin-cậy-dữ-liệu-outbox--inbox-pattern)
6. [Cấu hình Kafka Topics & Event Contracts](#6-cấu-hình-kafka-topics--event-contracts)
7. [Dependencies & NuGet Packages thực tế](#7-dependencies--nuget-packages-thực-tế)

---

## 1. Cấu trúc Solution & Projects

Dự án tuân thủ chặt chẽ **ABP Layered Architecture (DDD)** và tách biệt tầng Infrastructure:

```
src/
├── quick-bite-identity/QuickBite.Identity/
│   └── src/
│       ├── QuickBite.Identity.Domain/                 # Entities: AppUser, AppRole, OpenIddict configs
│       ├── QuickBite.Identity.Domain.Shared/          # Consts, Enums, Error Codes
│       ├── QuickBite.Identity.Application.Contracts/  # DTOs, IAppService interfaces, Permissions
│       ├── QuickBite.Identity.Application/            # AppService implementations (Auth, Users)
│       ├── QuickBite.Identity.EntityFrameworkCore/    # DbContext (PostgreSQL), Migrations
│       ├── QuickBite.Identity.HttpApi/                # REST Controllers
│       ├── QuickBite.Identity.HttpApi.Client/         # C# HTTP Client proxies
│       ├── QuickBite.Identity.DbMigrator/             # Data Seeder & Migration runner
│       └── QuickBite.Identity.Web/                    # Host Startup, OpenIddict OIDC Server, JWKS
│
└── quick-bite-order/QuickBite.Order/
    └── src/
        ├── QuickBite.Order.Domain/                    # Order Aggregate, Entities, ValueObjects, Domain Services
        ├── QuickBite.Order.Domain.Shared/             # OrderStatus, ChangedBy enums, Event DTOs (ETOs)
        ├── QuickBite.Order.Application.Contracts/     # CreateOrderDto, OrderDto, IOrderAppService
        ├── QuickBite.Order.Application/               # OrderAppService, Event Handlers
        ├── QuickBite.Order.EntityFrameworkCore/       # OrderDbContext (MySQL), Migrations
        ├── QuickBite.Order.Infrastructure/            # MassTransit StateMachine, Kafka Producers/Consumers, Workers, Billing (QuestPDF & QuickSign)
        ├── QuickBite.Order.HttpApi/                   # Order REST Controllers
        ├── QuickBite.Order.HttpApi.Client/            # Client proxies
        ├── QuickBite.Order.DbMigrator/                # DB Migration runner
        └── QuickBite.Order.HttpApi.Host/              # Host Startup, Swagger, Serilog (Port 44386)
```

---

## 2. Identity Service (.NET / ABP / PostgreSQL)

### 2.1. Trách nhiệm chính
* Quản lý tài khoản (Users), phân vai trò (Roles) và ma trận quyền hạn chi tiết (RBAC).
* **IAM & OAuth2/OIDC Server**: Phát hành Access Token (RS256 JWT) và Refresh Token qua OpenIddict.
* Cung cấp endpoint công khai JWKS (`/.well-known/jwks.json`) để API Gateway xác thực chữ ký token tại Edge.
* Hỗ trợ đăng nhập Google OAuth và đăng ký đa vai trò (Customer, Merchant, Admin).

### 2.2. Công nghệ sử dụng
| Thành phần | Công nghệ thực tế |
| :--- | :--- |
| **Framework** | .NET & ABP Framework |
| **Database** | **PostgreSQL** (`Volo.Abp.EntityFrameworkCore.PostgreSql`) |
| **Auth Protocol** | **OpenIddict** (OAuth2 / OIDC Server, RS256 Signing) |
| **Third-Party Auth** | `Microsoft.AspNetCore.Authentication.Google` |
| **Cache & Tokens** | Redis (`StackExchange.Redis`) |
| **Logging** | Serilog Async Sinks |

### 2.3. Endpoints thực tế
* **OAuth2 Token Endpoint:** `POST /connect/token`
  * `grant_type=password`: Đăng nhập lấy cặp Access Token + Refresh Token + ID Token.
  * `grant_type=refresh_token`: Cấp mới Access Token trong background (Silent refresh).
  * `grant_type=client_credentials`: Giao tiếp an toàn giữa các service nội bộ.
* **Public Discovery:**
  * `GET /.well-known/openid-configuration`: Cấu hình OIDC metadata.
  * `GET /.well-known/jwks`: Public Key Sets để Gateway/Microservices verify JWT RS256.
  * `GET /connect/userinfo`: Thông tin hồ sơ người dùng (`name`, `given_name`, `family_name`, `phone_number`, `address`).
* **REST API:**
  * `GET /api/auth/my-permissions`: Trả về danh sách quyền đã lọc theo Scope/ClientId (hỗ trợ `?group=...`), dùng cho cơ chế Overage Claim (`perm_overage: true`).
  * `POST /api/app/auth/register`: Đăng ký tài khoản mới.
  * `POST /api/app/auth/google-login`: Đăng nhập qua Google Token.
  * `GET /api/app/auth/profile`: Lấy thông tin cá nhân kèm Roles/Permissions.
  * `PUT /api/app/auth/profile`: Cập nhật thông tin cá nhân.
  * `GET /api/identity/users`: Danh sách người dùng (Quản trị Admin).
  * `GET /api/identity/roles`: Danh sách vai trò và phân quyền.

### 2.4. Cơ chế Tinh gọn JWT Token (Scoped Permissions & Overage Claim)
* **`ScopedPermissionOpenIddictHandler`** (`OpenIddictServerEvents.ProcessSignInContext`, chạy trước `PrepareAccessTokenPrincipal`):
  * **Tách Claim Destinations**: Giữ `sub`, `role`, `email`, `preferred_username` trong `access_token`; chuyển `given_name`, `family_name`, `name`, `phone_number`, `phone_number_verified`, `address` sang `id_token` & `/connect/userinfo`.
  * **Lọc quyền theo Scope / ClientId (`ScopedPermissionResolver`)**: Ưu tiên `AllowedPermissionGroups` từ `Scope`, fallback sang `ClientId` trong `appsettings.json`. Quyền built-in ABP chỉ cấp cho `QuickBite_Portal`. Sử dụng batch check `IsGrantedAsync(principal, candidateNames)` để loại bỏ N+1 query.
  * **Overage Claim (`DefaultMaxInlinePermissions = 40`)**: Khi số quyền $\le 40$, nhồi thẳng `permissions` + `pver` vào JWT; khi $> 40$, thay bằng `"perm_overage": true` + `"pver"` để giữ JWT dưới ~1 KB.

---

## 3. Order Service (.NET / ABP / MySQL / MassTransit)

### 3.1. Trách nhiệm chính
* Quản lý toàn bộ vòng đời đơn hàng: Tạo đơn (`Draft`/`Pending`), theo dõi tiến độ, hủy đơn.
* Đóng vai trò **Saga Orchestrator State Machine** điều phối luồng giao dịch phân tán qua Kafka.
* Duy trì bản sao cục bộ (`FoodItem` Replica) từ Catalog Service để tính toán giá kèm Toppings/Variants tức thì.
* Đảm bảo an toàn giao dịch với **Transactional Outbox** và **Idempotent Inbox**.
* **Hóa đơn điện tử & Chính sách hoàn tiền**:
  * Khóa hoàn tiền tuyệt đối sau `24` giờ kể từ lúc đơn `Completed` (hoặc ngay khi khách hàng xác nhận **"Đã nhận hàng"**).
  * Sinh hóa đơn PDF thuần tiếng Việt bằng `QuestPDF` (font `Lato`) và ký số PAdES qua `QuickSignHttpClient` (`X-API-Key`), lưu metadata (`QuickSignDocumentId`, `QuickSignDocumentCode`, `BillIssuedAt`, `BillDownloadExpiresAt`) và hỗ trợ tải lại trong 2 tháng mà không lưu file nhị phân trên QuickBite.
* **Xác thực & Phân quyền (`OrderHttpApiHostModule` & `ClaimPermissionValueProvider`)**:
  * **JWT Verification**: Bật kiểm tra chặt chữ ký **RS256 qua JWKS** (`AuthServer:Authority`), `ValidateLifetime = true`, `ValidIssuers`, và kiểm tra `client_id` / `azp` thuộc `AuthServer:AllowedClientIds` (`QuickBite_Portal`, `quickbite_web`, `quickbite_swagger`) trong `OnTokenValidated`.
  * **Permission Evaluation**: Phân quyền thuần theo `permissions` (không đặc cách `Admin` role), hỗ trợ cả inline `permissions` claim lẫn fallback gọi `GET {IdentityUrl}/api/auth/my-permissions?group=Order` khi `perm_overage == true`, kèm cache cục bộ `IMemoryCache` (`order:perms:{sub}:{pver}`, TTL 5 phút). Bắt buộc cấu hình cứng `Identity:Url` / `AuthServer:Authority` / `IDENTITY_URL` (không fallback theo claim `iss` trong JWT).

### 3.2. Công nghệ sử dụng
| Thành phần | Công nghệ thực tế |
| :--- | :--- |
| **Framework** | .NET & ABP Framework |
| **Database** | **MySQL** (`Volo.Abp.EntityFrameworkCore.MySQL`) |
| **Saga Engine** | **MassTransit** (`MassTransit.Kafka`, `MassTransit.EntityFrameworkCore`) |
| **Message Broker** | Apache Kafka (Confluent.Kafka, `Volo.Abp.EventBus.Kafka`) |
| **Background Jobs** | ABP `AsyncPeriodicBackgroundWorkerBase` (`InboxCleanupWorker`) |
| **Hóa đơn PDF & Ký số** | QuestPDF (font `Lato` tiếng Việt) + `QuickSignHttpClient` (`X-API-Key`) |

### 3.3. Domain Model (DDD Entities)
* **Aggregate Root: `Order`** (`FullAuditedAggregateRoot<Guid>`)
  * `OrderCode` (`VARCHAR(32)`): Mã đơn hàng thân thiện (vd: `ORD-98421`).
  * `CustomerId`, `RestaurantId` (`Guid`): Tham chiếu User & Restaurant.
  * `Status` (`OrderStatus` Enum): `Draft (0)`, `Pending (1)`, `WaitingStock (2)`, `WaitingPayment (3)`, `Confirmed (4)`, `Preparing (5)`, `Delivering (6)`, `Completed (7)`, `Cancelled (8)`, `Failed (9)`, `Refunded (10)`, `Refunding (11)`.
  * `TotalAmount` (`decimal`), `Currency` (mặc định `'VND'`).
  * `PaymentMethod` (`MockPayment`, `Wallet`), `PaymentTransactionId`, `PaymentRefundStatus`, `RefundFailureReason`: Theo dõi thanh toán và trạng thái hoàn tiền.
  * `CompletedAt`, `CustomerConfirmedAt` (`DateTime?`), `QuickSignDocumentId`, `QuickSignDocumentCode`, `BillIssuedAt`, `BillDownloadExpiresAt`: Theo dõi mốc hoàn tất, xác nhận nhận hàng của khách và metadata hóa đơn điện tử.
  * `DeliveryAddress` (Value Object): `Line1`, `Ward`, `District`, `City`, `Latitude`, `Longitude`.
  * `CorrelationId` (`Guid`): Định danh phiên giao dịch Saga xuyên suốt qua Kafka.
* **Entities con:**
  * `OrderItem`: `Sku` (Food Item ID), `ItemName`, `Quantity`, `UnitPrice`, `SelectedVariantName`, `SelectedToppings` (JSON string).
  * `OrderStatusHistory`: `OrderId`, `FromStatus`, `ToStatus`, `Reason`, `ChangedBy` (`Customer`, `Merchant`, `SystemSaga`, `Admin`), `ChangedAt`.
  * `FoodItem` (Replica Entity): `Name`, `Price`, `Variants` (JSON), `Toppings` (JSON) — Hỗ trợ hàm domain `CalculatePrice()` kiểm tra hợp lệ giá tiền khi checkout.

### 3.4. Endpoints Order Service (Port 44386)
* `POST /api/app/order`: Tạo đơn hàng mới và kích hoạt Saga qua Kafka.
* `GET /api/app/order/{id}`: Xem chi tiết đơn hàng (kèm danh sách món, địa chỉ GPS, lịch sử trạng thái, cờ hoàn tiền/hóa đơn).
* `GET /api/app/order`: Lọc danh sách đơn hàng có phân trang theo `CustomerId`, `RestaurantId`, `Status`.
* `GET /api/app/order/my-orders`: Lấy danh sách đơn hàng của khách hàng đang đăng nhập.
* `GET /api/app/order/by-restaurant`: Lấy danh sách đơn hàng theo nhà hàng (dành cho Merchant).
* `GET /api/app/order/admin-list`: Tra cứu danh sách đơn hàng toàn hệ thống (dành cho Admin).
* `POST /api/app/order/{id}/submit`: Xác nhận gửi đơn vào luồng xử lý Saga.
* `POST /api/app/order/{id}/cancel`: Hủy đơn hàng và kích hoạt chuỗi bù trừ (Compensation).
* `POST /api/app/order/{id}/force-cancel`: Admin cưỡng chế hủy đơn hàng.
* `PUT /api/app/order/{id}/status`: Cập nhật trạng thái đơn (dành cho Merchant / Delivery: `Preparing`, `Delivering`, `Completed`).
* `POST /api/app/order/{id}/refund`: Yêu cầu hoàn tiền cho đơn đã hoàn thành (bị chặn sau 24 giờ hoặc khi khách đã xác nhận nhận hàng).
* `POST /api/app/order/{id}/confirm-receipt`: Khách hàng xác nhận đã nhận đúng sản phẩm (idempotent), khóa hoàn tiền và mở khóa xuất hóa đơn ngay lập tức.
* `POST /api/app/order/{id}/bill`: Xuất hóa đơn điện tử PDF có chữ ký số (idempotent).
* `GET /api/app/order/{id}/bill/download`: Tải file PDF hóa đơn đã ký (trong hạn 2 tháng).
* `GET /api/app/order/statistics` & `GET /api/app/order/admin-statistics`: Thống kê doanh thu và số lượng đơn hàng cho Merchant / Admin.

---

## 4. Quy trình Saga Orchestration & State Machine

Saga được hiện thực hóa bằng **MassTransit State Machine (`OrderStateMachine.cs`)** quản lý các chuyển đổi trạng thái bất đồng bộ qua Kafka:

```
                      [Khách hàng tạo đơn]
                               │
                               ▼
                       ┌───────────────┐
                       │ Status: Draft │
                       └───────┬───────┘
                               │ POST /api/app/order
                               ▼
                      ┌─────────────────┐
                      │ Status: Pending │ ──► Ghi DB (MySQL) + Transactional Outbox
                      └────────┬────────┘
                               │
                               ▼ Publish Kafka: `order.created`
            ┌──────────────────┴──────────────────┐
            ▼ (Song song)                         ▼ (Song song)
    [Inventory Service]                    [Payment Service]
    - Kiểm tra tồn kho                     - Xác thực thanh toán
    - Giữ chỗ (Hold stock)                 - Mock Sandbox Gateway
            │                                     │
            ▼                                     ▼
   `stock.reserved`                      `payment.authorized`
   (hoặc `stock.rejected`)               (hoặc `payment.failed`)
            │                                     │
            └──────────────────┬──────────────────┘
                               │ (Consume: `fulfillment-events`)
                               ▼
                    [Order State Machine]
                               │
                 ┌─────────────┴─────────────┐
                 │ Cả 2 bước thành công?    │
                 └─────────────┬─────────────┘
                               │
                ┌──────────────┴──────────────┐
             [ CÓ ]                         [ KHÔNG ]
                │                              │
                ▼                              ▼
      ┌───────────────────┐          ┌──────────────────────┐
      │ Status: Confirmed │          │  Status: Cancelled   │
      └─────────┬─────────┘          └──────────┬───────────┘
                │                               │
                ▼                               ▼
       Publish: `order.confirmed`      Publish Compensation:
                                       - `saga.stock.release` (Nhả tồn kho)
                                       - `saga.payment.refund` (Hoàn tiền)
                                       - `order.cancelled`
```

---

## 5. Độ tin cậy dữ liệu: Outbox & Inbox Pattern

### 5.1. Transactional Outbox
* Khi tạo đơn hàng hoặc chuyển trạng thái, thông tin đơn hàng và bản ghi sự kiện `OutboxMessage` được commit trong **cùng 1 MySQL Database Transaction**.
* Tránh hoàn toàn tình huống ghi DB thành công nhưng gửi Kafka thất bại (Dual-Write Problem).
* Worker định kỳ đọc các message chưa gửi (`Status = PENDING`) để publish lên Kafka và đánh dấu `PROCESSED`.

### 5.2. Idempotent Consumer (Inbox Pattern)
* Mọi consumer Kafka trong Order Service kiểm tra `eventId` trong bảng `InboxMessage` trước khi xử lý.
* Nếu `eventId` đã tồn tại, consumer bỏ qua message, triệt tiêu rủi ro xử lý 2 lần do cơ chế *at-least-once delivery* của Kafka.
* `InboxCleanupWorker` định kỳ dọn dẹp các bản ghi inbox đã xử lý quá 7 ngày để tối ưu dung lượng MySQL.

---

## 6. Cấu hình Kafka Topics & Event Contracts

Các Topic chính được cấu hình trong `TopicConstants.cs`:

| Topic | Partition Key | Producer | Consumer | Event Types |
| :--- | :--- | :--- | :--- | :--- |
| **`order-events`** | `orderId` | Order Service | Payment, Inventory, Notification | `order.created`, `order.confirmed`, `order.cancelled` |
| **`fulfillment-events`** | `orderId` | Payment, Inventory | Order Service (Saga) | `payment.authorized`, `payment.failed`, `stock.reserved`, `stock.rejected` |
| **`catalog-events`** | `restaurantId` | Catalog Service | Order Service (`FoodItem` sync) | `menu.updated`, `food.item.synced` |
| **`notification-events`**| `userId` | Order, Payment | Notification Service | `order.status.updated`, `payment.completed` |

---

## 7. Dependencies & NuGet Packages thực tế

### 7.1. QuickBite.Identity (PostgreSQL)
```xml
<ItemGroup>
  <PackageReference Include="Volo.Abp.Identity.EntityFrameworkCore" />
  <PackageReference Include="Volo.Abp.OpenIddict.EntityFrameworkCore" />
  <PackageReference Include="Volo.Abp.EntityFrameworkCore.PostgreSql" />
  <PackageReference Include="OpenIddict.Server.AspNetCore" />
  <PackageReference Include="Microsoft.AspNetCore.Authentication.Google" />
  <PackageReference Include="Serilog.AspNetCore" />
</ItemGroup>
```

### 7.2. QuickBite.Order (MySQL & Kafka MassTransit)
```xml
<ItemGroup>
  <PackageReference Include="Volo.Abp.EntityFrameworkCore.MySQL" />
  <PackageReference Include="Volo.Abp.BackgroundWorkers" />
  <PackageReference Include="Volo.Abp.EventBus.Kafka" />
  <PackageReference Include="Confluent.Kafka" />
  <PackageReference Include="MassTransit" />
  <PackageReference Include="MassTransit.Kafka" />
  <PackageReference Include="MassTransit.EntityFrameworkCore" />
  <PackageReference Include="QuestPDF" />
  <PackageReference Include="Microsoft.Extensions.Http" />
</ItemGroup>
```

---

## 8. 🚀 Hướng dẫn chạy & Khởi động nhanh

```bash
# 1. Chạy Identity Service (Port 44391 - PostgreSQL)
cd src/quick-bite-identity/QuickBite.Identity/src/QuickBite.Identity.Web
dotnet run

# 2. Chạy Order Service (Port 44386 - MySQL & Kafka)
cd src/quick-bite-order/QuickBite.Order/src/QuickBite.Order.HttpApi.Host
dotnet run
```
