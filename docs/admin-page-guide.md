# 🖥️ Hướng dẫn Triển khai Admin & Merchant Portal (React / Vite / TanStack Query)

> Tài liệu kỹ thuật chuẩn xác **100% theo mã nguồn thực tế** của ứng dụng quản trị vận hành đa năng trong hệ sinh thái QuickBite:
> - **Framework & Tools:** `React`, `Vite`, `TypeScript`, `Tailwind CSS`
> - **State & Data Fetching:** `TanStack Query` (React Query), `Zustand`, `Axios`
> - **Routing & Visualization:** `React Router DOM`, `Recharts`, `Leaflet`, `Anime.js`
> - **Giao tiếp Backend:** 100% thông qua **API Gateway BFF (Port 3001)**.

---

## 📑 Mục lục

1. [Tổng quan & Kiến trúc Phân quyền Kép](#1-tổng-quan--kiến-trúc-phân-quyền-kép)
2. [Tech Stack & Thư viện Cốt lõi](#2-tech-stack--thư-viện-cốt-lõi)
3. [Cấu trúc Thư mục Thực tế](#3-cấu-trúc-thư-mục-thực-tế)
4. [Cơ chế Authentication, Guards & Axios Interceptor](#4-cơ-chế-authentication-guards--axios-interceptor)
5. [Màn hình Khởi động Hệ thống (BootScreen & Anime.js)](#5-màn-hình-khởi-động-hệ-thống-bootscreen--animejs)
6. [Các Tính năng & Pages Đã Triển khai](#6-các-tính-năng--pages-đã-triển-khai)
7. [Dependencies `package.json` thực tế](#7-dependencies-packagejson-thực-tế)
8. [Hướng dẫn Chạy & Khởi động](#8-hướng-dẫn-chạy--khởi-động)

---

## 1. Tổng quan & Kiến trúc Phân quyền Kép

Ứng dụng **Admin & Merchant Portal** là cổng điều hành tập trung phục vụ 2 nhóm đối tượng người dùng với giao diện và quyền hạn hoàn toàn tách biệt:

```
                               ┌────────────────────────┐
                               │   API Gateway (BFF)    │
                               │      (Port 3001)       │
                               └───────────▲────────────┘
                                           │ HTTPS / JWT Bearer
             ┌─────────────────────────────┴─────────────────────────────┐
             │            Admin & Merchant Portal (Port 5173)            │
             └──────────────┬─────────────────────────────┬──────────────┘
                            │                             │
               ┌────────────▼────────────┐   ┌────────────▼────────────┐
               │    Admin Portal         │   │    Merchant POS         │
               │    (Role: Admin)        │   │    (Role: Merchant)     │
               ├─────────────────────────┤   ├─────────────────────────┤
               │ • Quản lý người dùng    │   │ • Bảng điều khiển POS   │
               │ • Kiểm duyệt nhà hàng   │   │ • Thiết kế Menu & Món   │
               │ • Duyệt đơn mở quán     │   │ • Điều chỉnh kho hàng   │
               │ • Giám sát đơn toàn sàn │   │ • Xử lý đơn hàng Live   │
               │ • Thống kê doanh thu    │   │ • Báo cáo doanh thu     │
               └─────────────────────────┘   └─────────────────────────┘
```

---

## 2. Tech Stack & Thư viện Cốt lõi

| Thành phần | Công nghệ / Thư viện | Vai trò kỹ thuật |
| :--- | :--- | :--- |
| **Core UI** | React | UI Library hiệu năng cao, React Actions |
| **Build Tool** | Vite | Bundler tốc độ cao, HMR tức thì |
| **Styling** | Tailwind CSS | Tiện ích CSS hiện đại (`@tailwindcss/vite`) |
| **Icons** | Lucide React | Bộ icon SVG tối giản, đồng bộ |
| **Routing** | React Router DOM | Định tuyến client-side, Route Guards |
| **Server State** | TanStack Query (React Query) | Caching, deduplication, optimistic updates |
| **Client State** | Zustand | Global Store cho Auth (`authStore`) và Toast (`toastStore`) |
| **HTTP Client** | Axios | Interceptor tự động gắn Bearer Token & hàng đợi Silent Refresh |
| **Charts** | Recharts | Biểu đồ doanh thu, số lượng đơn hàng, thị phần danh mục |
| **Validation** | React Hook Form + Zod | Validate form thêm món, đăng ký nhà hàng, cập nhật hồ sơ |
| **Map & GPS** | Leaflet + React Leaflet | Định vị tọa độ nhà hàng và bản đồ giao hàng |
| **Animation** | Anime.js | Hiệu ứng đồ thị topology trên màn hình `<BootScreen />` |

---

## 3. Cấu trúc Thư mục Thực tế

```
src/quick-bite-admin-portal/src/
├── assets/                       # Ảnh, logo, SVG icons tĩnh
├── components/
│   ├── BootScreen.tsx            # Màn hình chờ hệ thống khởi động với Anime.js topology
│   ├── admin/                    # Components riêng cho Admin (Modals duyệt đơn, bảng users)
│   ├── merchant/                 # Components riêng cho Merchant (Menu item cards, Variant modal)
│   ├── dashboard/                # Metric cards, Chart containers, KPI stats
│   └── common/                   # ToastContainer, Modal, LoadingSpinner, Pagination, OrderElectronicBillCard
├── constants/                    # Hằng số cấu hình UI & trạng thái
├── guards/
│   ├── AuthGuard.tsx             # Kiểm tra đăng nhập và đối soát Role (Admin / Merchant)
│   └── RestaurantGuard.tsx       # Bắt buộc Merchant phải có hồ sơ quán (nếu chưa có -> /merchant/setup)
├── hooks/                        # Custom React hooks
├── layouts/
│   ├── AdminLayout.tsx           # Khung Admin (Sidebar quản trị, Header, Notification bell)
│   ├── MerchantLayout.tsx        # Khung Merchant (Sidebar POS, Restaurant switcher, Header)
│   └── AuthLayout.tsx            # Khung Login / Register
├── pages/
│   ├── auth/
│   │   └── LoginPage.tsx         # Đăng nhập bằng tài khoản hoặc Google OAuth
│   ├── admin/
│   │   ├── DashboardPage.tsx     # Thống kê toàn sàn, biểu đồ doanh thu hệ thống
│   │   ├── RestaurantsPage.tsx   # Danh sách và duyệt trạng thái nhà hàng
│   │   ├── UsersPage.tsx         # Quản lý tài khoản, gán quyền Role
│   │   ├── OrdersPage.tsx        # Giám sát đơn hàng toàn sàn
│   │   ├── orders/               # OrderDetailDrawer, ForceCancelModal, OrderFilters
│   │   ├── CategoryModerationPage.tsx # Kiểm duyệt danh mục món
│   │   ├── RequestsPage.tsx      # Duyệt yêu cầu đăng ký mở quán của đối tác
│   │   ├── AdvancedReports.tsx   # Báo cáo phân tích tài chính & vận hành
│   │   └── SystemConfig.tsx      # Cấu hình hệ thống động (MongoDB / Redis)
│   ├── merchant/
│   │   ├── DashboardPage.tsx     # Bảng điều khiển POS nhận đơn tức thì
│   │   ├── CreateRestaurantPage.tsx # Form tạo hồ sơ nhà hàng lần đầu
│   │   ├── MerchantMenuPage.tsx  # Thiết kế thực đơn (Món, Topping, Biến thể, Ảnh)
│   │   ├── MerchantInventoryPage.tsx # Quản lý & điều chỉnh số lượng tồn kho
│   │   ├── MerchantOrdersPage.tsx# Xử lý đơn hàng live (Nhận đơn -> Giao hàng)
│   │   ├── MerchantRevenuePage.tsx # Phân tích doanh thu theo ngày/tháng với Recharts
│   │   ├── MerchantReviewsPage.tsx# Xem và phản hồi đánh giá khách hàng
│   │   └── MerchantProfilePage.tsx# Cập nhật địa chỉ, tọa độ GPS, giờ mở cửa
│   └── UnauthorizedPage.tsx      # Trang báo lỗi 403 không đủ quyền truy cập
├── services/                     # 13 API service modules giao tiếp qua axiosClient
│   ├── axiosClient.ts            # Cấu hình Axios Instance, Auth Header & Refresh Queue
│   ├── authService.ts            # API Đăng nhập, Đăng ký, Refresh Token
│   ├── adminDashboardService.ts  # API Thống kê tổng hợp BFF cho Admin
│   ├── adminRequestService.ts    # API Duyệt yêu cầu mở quán
│   ├── restaurantService.ts      # API Quản lý nhà hàng
│   ├── menuService.ts            # API CRUD Món ăn & Danh mục
│   ├── inventoryService.ts       # API Tra cứu & Điều chỉnh tồn kho
│   ├── orderService.ts           # API Xử lý trạng thái đơn hàng
│   └── revenueService.ts         # API Thống kê doanh thu Merchant
├── stores/
│   ├── authStore.ts              # Zustand Store lưu User, Access Token, Refresh Token (Persist LocalStorage)
│   └── toastStore.ts             # Zustand Store quản lý thông báo Toast nổi
├── types/                        # TypeScript Interfaces & Enums toàn hệ thống
└── utils/                        # Tiện ích định dạng & helper dùng chung
```

---

## 4. Cơ chế Authentication, Guards & Axios Interceptor

### 4.1. Hàng đợi Silent Refresh Token (`axiosClient.ts`)
Khi Access Token hết hạn (HTTP 401), `axiosClient` tự động tạm giữ các request tiếp theo vào hàng đợi (`failedQueue`), gọi API Refresh Token tới Identity Service qua Gateway, và tự động thử lại toàn bộ các request đang chờ:

```typescript
// Trích đoạn logic hàng đợi Refresh Token trong axiosClient.ts
let isRefreshing = false;
let failedQueue: FailedQueueItem[] = [];

axiosClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const originalRequest = error.config;
    if (error.response?.status === 401 && !originalRequest._retry) {
      if (isRefreshing) {
        return new Promise((resolve, reject) => {
          failedQueue.push({ resolve, reject, config: originalRequest });
        });
      }
      originalRequest._retry = true;
      isRefreshing = true;

      try {
        const { accessToken } = await refreshAccessToken();
        useAuthStore.getState().setTokens(accessToken);
        processQueue(null, accessToken);
        return axiosClient(originalRequest);
      } catch (refreshErr) {
        processQueue(refreshErr, null);
        useAuthStore.getState().logout();
        return Promise.reject(refreshErr);
      } finally {
        isRefreshing = false;
      }
    }
    return Promise.reject(error);
  }
);
```

### 4.2. Phân tầng Route Guards (`App.tsx`)
* **`SmartRootRedirect`**: Tự động chuyển hướng `/` sang `/admin/dashboard` hoặc `/merchant/dashboard` dựa vào claim role của user.
* **`AuthGuard`**: Chặn người dùng chưa đăng nhập hoặc không khớp `allowedRoles` (chuyển sang `/unauthorized`).
* **`RestaurantGuard`**: Bắt buộc đối tác Merchant phải có nhà hàng hợp lệ; nếu chưa tạo nhà hàng, tự động ép sang `/merchant/setup`.

---

## 5. Màn hình Khởi động Hệ thống (BootScreen & Anime.js)

Nhằm xử lý bài toán **Cold-Start (ngủ đông)** khi backend deploy trên cloud (Render/Koyeb/Aiven):
* Khi mở ứng dụng, `<BootScreen />` được kích hoạt trước khi render Layouts.
* **UI Topology:** Sử dụng **Anime.js** vẽ đồ thị mạng lưới kết nối giữa `API Gateway` và các microservices (`Identity`, `Catalog`, `Order`, `Payment`, `Inventory`).
* **Fan-out Health Polling:** Gọi liên tục `GET /api/system/health/wake-up` đến API Gateway. Khi Gateway xác nhận toàn bộ các service đã trả về HTTP 200, hiệu ứng chuyển sang màu xanh lá và unmount `<BootScreen />`.

---

## 6. Các Tính năng & Pages Đã Triển khai

### 6.1. Dành cho Quản trị viên (Admin)
1. **Analytics Dashboard (`/admin/dashboard`):** Tổng doanh thu toàn sàn, số đơn thành công, biểu đồ xu hướng doanh thu theo tuần/tháng bằng **Recharts**.
2. **Quản lý Nhà hàng (`/admin/restaurants`):**
   * Hiển thị tên và email chủ sở hữu thật (được ánh xạ từ `GET /api/admin/users`), tự động gắn nhãn cảnh báo *"Chủ tài khoản đã bị xóa"* đối với nhà hàng mồ côi chủ.
   * Modal Tạo mới / Chỉnh sửa (`RestaurantModal`) tích hợp **Searchable Merchant Combobox** (tìm kiếm theo tên, email, username), chỉ lọc các tài khoản có role `Merchant`, đang hoạt động (`isActive = true`) và chưa sở hữu quán nào.
   * Hỗ trợ chuyển chủ sở hữu và thực thi ràng buộc **1 Merchant chỉ sở hữu tối đa 1 nhà hàng** ở cả Frontend, API Gateway BFF (`POST/PATCH /api/admin/restaurants`) và Catalog Service; nếu tài khoản chủ cũ đã bị xóa, Admin vẫn có thể để trống ô chủ sở hữu để chỉnh sửa tên/địa chỉ/trạng thái mà không bị chặn.
   * Chỉnh sửa địa chỉ theo đúng cấu trúc `AddressDto` (`line1`, `ward`, `district`, `city`, giữ nguyên tọa độ `geo` cũ) và bật/tắt trạng thái kinh doanh 2 chiều (`open` ↔ `closed`).
3. **Trung tâm Xét duyệt Đối tác (`/admin/requests`):** Xem hồ sơ đăng ký mở quán của đối tác. Khi nhấn **Approve**, API Gateway gọi Catalog Service thực thi ACID transaction tạo mới nhà hàng.
4. **Quản lý Người dùng (`/admin/users`):** Danh sách người dùng, phân vai trò (Admin / Merchant / Customer), khóa tài khoản vi phạm.
5. **Kiểm duyệt Danh mục (`/admin/categories`):** Quản lý cây danh mục món ăn chuẩn toàn hệ thống.
6. **Báo cáo Chuyên sâu (`/admin/reports` - Advanced Reports):** Phân tích tài chính & vận hành với biểu đồ cột kết hợp (`Recharts`), bộ lọc ngày (`startDate`, `endDate`), bộ lọc trạng thái (`status`), bảng dữ liệu chi tiết có phân trang `page`/`limit`, được tăng tốc bằng **Global Redis Caching** và **Request Coalescing** trên API Gateway.
7. **Cấu hình Hệ thống (`/admin/settings` - System Config):** Giao diện quản trị tập trung các biến môi trường động (`GET_CACHE_TTL`, `RATE_LIMIT_TTL`, `RATE_LIMIT_MAX`, Microservice URLs) với cơ chế đồng bộ tức thì MongoDB ➔ Redis.
8. **Quản lý Đơn hàng & Hóa đơn điện tử (`/admin/orders`):** Theo dõi chi tiết đơn hàng (`OrderDetailDrawer`), tích hợp `OrderElectronicBillCard` cho phép xuất và tải lại hóa đơn điện tử PDF, đồng bộ trạng thái khóa hoàn tiền sau 24 giờ hoặc sau khi khách xác nhận nhận hàng.

### 6.2. Dành cho Đối tác Nhà hàng (Merchant)
1. **Merchant POS Dashboard (`/merchant/dashboard`):** Triage đơn hàng theo thời gian thực (Đơn mới, Đang nấu, Đang giao).
2. **Thiết kế Thực đơn (`/merchant/menu`):** Tạo món ăn, cấu hình nhiều kích cỡ (Variants), thêm danh sách Topping kèm giá phụ thu, tải ảnh món ăn.
3. **Quản trị Kho hàng (`/merchant/inventory`):** Hiển thị rõ 3 chỉ số tồn: `Tổng tồn vật lý (Quantity)`, `Số lượng đang giữ chỗ (Reserved)`, `Tồn khả dụng (Available)`. Cho phép nhập hàng tức thì.
4. **Xử lý Đơn hàng Live (`/merchant/orders`):** Cập nhật trạng thái đơn qua từng bước: `Pending ➔ Preparing ➔ Delivering ➔ Completed`; xem chi tiết qua `OrderDetailModal` có tích hợp `OrderElectronicBillCard` để xuất và tải lại hóa đơn điện tử PDF cho đơn đủ điều kiện.
5. **Báo cáo Doanh thu (`/merchant/revenue`):** Biểu đồ doanh thu thực nhận, số lượng đơn, giá trị trung bình mỗi đơn (AOV).
6. **Đánh giá Khách hàng (`/merchant/reviews`):** Xem số sao đánh giá từng món và phản hồi khách hàng.

---

## 7. Dependencies `package.json` thực tế

```json
{
  "name": "quick-bite-admin-portal",
  "private": true,
  "version": "latest",
  "type": "module",
  "dependencies": {
    "@hookform/resolvers": "latest",
    "@react-oauth/google": "latest",
    "@tanstack/react-query": "latest",
    "@types/leaflet": "latest",
    "animejs": "latest",
    "axios": "latest",
    "leaflet": "latest",
    "lucide-react": "latest",
    "react": "latest",
    "react-dom": "latest",
    "react-hook-form": "latest",
    "react-router-dom": "latest",
    "recharts": "latest",
    "zod": "latest",
    "zustand": "latest"
  },
  "devDependencies": {
    "@tailwindcss/vite": "latest",
    "@vitejs/plugin-react": "latest",
    "tailwindcss": "latest",
    "typescript": "latest",
    "vite": "latest"
  }
}
```

---

## 8. 🚀 Hướng dẫn Chạy & Khởi động

```bash
# 1. Cấu hình biến môi trường (.env)
VITE_API_GATEWAY_URL=http://localhost:3001

# 2. Cài đặt dependencies và chạy dev server
cd src/quick-bite-admin-portal
npm install
npm run dev

# -> Ứng dụng chạy tại: http://localhost:5173
```