# QuickBite Services – API Endpoints, Input & Output

> **Ghi chú chung về Format Response:**
> Ngoại trừ service **Identity**, tất cả các endpoint của các service còn lại đều trả về response được bọc trong một wrapper chung (Global Response Wrapper). 
> 
> **Dạng thành công (Success - 2xx):**
> ```json
> {
>     "success": true,
>     "statusCode": 200,
>     "message": "Success.",
>     "data": { ... }, // Dữ liệu trả về thực tế sẽ nằm ở field data này
>     "timestamp": "2026-08-12T02:33:12.738Z",
>     "path": "/restaurants/d92f82d1-d04d-4d2b-9a31-ee157a06f644"
> }
> ```
> 
> **Dạng lỗi (Error - 4xx/5xx):**
> ```json
> {
>     "success": false,
>     "statusCode": 404,
>     "message": "Restaurant not found.",
>     "errors": null,
>     "timestamp": "2026-08-12T02:33:40.803Z",
>     "path": "/restaurants/d92f82d1-d04d-4d2b-9a31-ee157a06f643"
> }
> ```

> **Ghi chú chung về phân trang (Catalog Service):**
> Các endpoint trả về danh sách đều hỗ trợ query params phân trang: `?page=1&limit=10&search=...&categoryId=...`
> Response dạng phân trang (dữ liệu phân trang nằm trong field `data` của wrapper chung ở trên):
> ```json
> {
>   "data": [...],
>   "meta": { "page": 1, "limit": 10, "total": 100, "totalPages": 10 }
> }
> ```

---

## 1. Catalog Service (`quick-bite-catalog` — NestJS, port 3000)

---

### 📁 Restaurant API — `/restaurants`

#### `POST /restaurants`
**Auth:** JWT + Permission `RESTAURANT_CREATE`

**Request Body:**
```json
{
  "ownerId": "uuid",
  "name": "Tên nhà hàng",
  "slug": "ten-nha-hang",
  "address": {
    "line1": "123 Đường ABC",
    "ward": "Phường 1",
    "district": "Quận 1",
    "city": "Hồ Chí Minh",
    "geo": {
      "type": "Point",
      "coordinates": [106.6297, 10.8231]
    }
  }
}
```

**Response** `201`:
```json
{
  "id": "uuid",
  "ownerId": "uuid",
  "name": "Tên nhà hàng",
  "slug": "ten-nha-hang",
  "address": { "line1": "...", "ward": "...", "district": "...", "city": "...", "geo": { "type": "Point", "coordinates": [106.6, 10.8] } },
  "status": "closed",
  "rating": { "avg": 0, "count": 0 },
  "createdAt": "2026-08-12T...",
  "updatedAt": "2026-08-12T..."
}
```

---

#### `GET /restaurants`
**Query Params:** `?page=1&limit=10&search=...&ownerId=uuid`

**Response** `200`: Phân trang danh sách Restaurant (đầy đủ các field).

---

#### `GET /restaurants/me`
*Lấy thông tin nhà hàng thuộc quyền sở hữu của Merchant đang đăng nhập (Trích xuất `userId` từ JWT token).*
**Auth:** Bearer JWT

**Response** `200`: Object `Restaurant` hoặc 404 nếu chưa có nhà hàng.

---

#### `PUT /restaurants/me` (hoặc `PATCH /restaurants/me`)
*Cập nhật tên, trạng thái hoạt động (open/closed), và địa chỉ của nhà hàng thuộc sở hữu của Merchant đang đăng nhập.*
**Auth:** Bearer JWT

**Request Body:**
```json
{
  "name": "Tên nhà hàng mới",
  "status": "open",
  "address": {
    "line1": "123 Đường ABC",
    "ward": "Phường 1",
    "district": "Quận 1",
    "city": "Hồ Chí Minh"
  }
}
```

**Response** `200`: Object `Restaurant` sau khi cập nhật.

---

#### `GET /restaurants/owner/:ownerId`
**Params:** `ownerId: string`

**Response** `200`: Một object Restaurant hoặc `null`.

---

#### `GET /restaurants/:id`
**Auth:** JWT + Permission `RESTAURANT_READ`
**Params:** `id: UUID v4`

**Response** `200`:
```json
{
  "id": "uuid",
  "name": "Tên nhà hàng",
  "categories": [
    { "id": "uuid", "name": "Pizza" }
  ]
}
```
> *Chỉ trả về `id`, `name` của restaurant và danh sách `categories` (id + name).*

---

#### `PATCH /restaurants/:id`
**Auth:** JWT + Permission `RESTAURANT_UPDATE`
**Params:** `id: UUID v4`

**Request Body** *(tất cả optional)*:
```json
{
  "ownerId": "uuid-or-abp-guid",
  "name": "Tên mới",
  "slug": "slug-moi",
  "status": "open",
  "address": { "line1": "...", "ward": "...", "district": "...", "city": "...", "geo": { "type": "Point", "coordinates": [...] } }
}
```
> *Lưu ý: `ownerId` chấp nhận cả UUID chuẩn RFC 4122 lẫn ABP Sequential GUID (`8-4-4-4-12` hex). Nếu thay đổi `ownerId` sang Merchant đã sở hữu nhà hàng khác, hệ thống trả `409 Conflict` (quy tắc 1 Merchant chỉ sở hữu tối đa 1 nhà hàng). Khi cập nhật `address`, nếu bỏ qua `geo` sẽ giữ nguyên tọa độ cũ.*

**Response** `200`: Object Restaurant đầy đủ sau khi cập nhật.

---

#### `DELETE /restaurants/:id`
**Auth:** JWT + Permission `RESTAURANT_DELETE`
**Params:** `id: UUID v4`

**Response** `200`: `undefined` (void)

---

### 📁 Category API — `/categories`

#### `POST /categories`
**Auth:** JWT + Permission `CATEGORY_CREATE`

**Request Body:**
```json
{
  "restaurantId": "uuid",
  "name": "Pizza",
  "sortOrder": 1
}
```

**Response** `201`:
```json
{
  "id": "uuid",
  "restaurantId": "uuid",
  "name": "Pizza",
  "sortOrder": 1,
  "createdAt": "2026-08-12T...",
  "updatedAt": "2026-08-12T..."
}
```

---

#### `GET /categories`
**Auth:** JWT + Permission `CATEGORY_READ`
**Query Params:** `?page=1&limit=10&search=...`

**Response** `200`: Phân trang danh sách Category.

---

#### `GET /categories/:id`
**Auth:** JWT + Permission `CATEGORY_READ`
**Params:** `id: UUID v4`

**Response** `200`:
```json
{
  "id": "uuid",
  "restaurantId": "uuid",
  "name": "Pizza",
  "sortOrder": 1,
  "createdAt": "...",
  "updatedAt": "...",
  "restaurant": { "id": "uuid", "name": "Tên nhà hàng", "slug": "...", "ownerId": "...", "status": "..." }
}
```
> *Load kèm relation `restaurant`.*

---

#### `PATCH /categories/:id`
**Auth:** JWT + Permission `CATEGORY_UPDATE`
**Params:** `id: UUID v4`

**Request Body** *(tất cả optional)*:
```json
{
  "name": "Tên mới",
  "sortOrder": 2
}
```

**Response** `200`: Object Category đầy đủ sau khi cập nhật.

---

#### `DELETE /categories/:id`
**Auth:** JWT + Permission `CATEGORY_DELETE`
**Params:** `id: UUID v4`

**Response** `200`: `undefined` (void)

---

### 📁 Admin Category Moderation API — `/admin/categories`

#### `GET /admin/categories`
*Lấy danh sách tất cả danh mục món ăn trong toàn hệ thống kèm thông tin nhà hàng phục vụ công tác kiểm duyệt của Admin.*
**Auth:** JWT + Permission `CATEGORY_MODERATION` (`Catalog.Categories.Moderation`)
**Query Params:** `?page=1&limit=10&search=...`

**Response** `200`:
```json
{
  "data": [
    {
      "id": "uuid",
      "restaurantId": "uuid",
      "name": "Pizza",
      "sortOrder": 1,
      "createdAt": "2026-08-12T...",
      "updatedAt": "2026-08-12T...",
      "restaurant": {
        "id": "uuid",
        "name": "Pizza Hut",
        "slug": "pizza-hut"
      }
    }
  ],
  "meta": {
    "page": 1,
    "limit": 10,
    "total": 1,
    "totalPages": 1
  }
}
```

---

#### `PUT /admin/categories/:id/rename`
*Đổi tên danh mục món ăn khi vi phạm quy chuẩn từ ngữ.*
**Auth:** JWT + Permission `CATEGORY_MODERATION` (`Catalog.Categories.Moderation`)
**Params:** `id: UUID v4`

**Request Body:**
```json
{
  "newName": "Tên danh mục mới đã chuẩn hóa"
}
```

**Response** `200`:
```json
{
  "id": "uuid",
  "restaurantId": "uuid",
  "name": "Tên danh mục mới đã chuẩn hóa",
  "sortOrder": 1,
  "createdAt": "2026-08-12T...",
  "updatedAt": "2026-08-12T..."
}
```

---

### 📁 Food Item API — `/food-items`

#### `POST /food-items`
**Auth:** JWT + Permission `FOOD_ITEM_CREATE`

**Request Body:**
```json
{
  "categoryId": "uuid",
  "restaurantId": "uuid",
  "sku": "PIZZA-001",
  "name": "Pizza Margherita",
  "description": "Pizza cổ điển Italy",
  "price": 120000,
  "currency": "VND",
  "images": ["https://..."],
  "isAvailable": true,
  "preparationTime": 20,
  "tags": ["italian", "cheese"],
  "totalSold": 0,
  "variants": [
    { "name": "Size L", "priceDelta": 30000 }
  ],
  "toppings": [
    { "name": "Extra Cheese", "price": 15000 }
  ]
}
```

**Response** `201`: Object FoodItem đầy đủ (tất cả các field).

---

#### `GET /food-items`
**Auth:** JWT + Permission `FOOD_ITEM_READ`
**Query Params:** `?page=1&limit=10&search=...`

**Response** `200`: Phân trang với các field được select:
```json
{
  "data": [
    { "id": "uuid", "name": "...", "price": 0, "currency": "VND", "images": [], "isAvailable": true, "totalSold": 0, "rating": 0, "reviewCount": 0, "restaurantId": "uuid", "categoryId": "uuid" }
  ],
  "meta": { "page": 1, "limit": 10, "total": 0, "totalPages": 0 }
}
```

---

#### `GET /food-items/:id`
**Auth:** JWT + Permission `FOOD_ITEM_READ`
**Params:** `id: string`

**Response** `200`: Object FoodItem đầy đủ tất cả các field (bao gồm `rating`, `reviewCount`, `variants`, `toppings`, `description`, `tags`, `sku`...).

---

#### `GET /food-items/restaurant/:restaurantId`
**Auth:** JWT + Permission `FOOD_ITEM_READ`
**Params:** `restaurantId: string`
**Query Params:** `?page=1&limit=10&search=...&categoryId=uuid (hoặc 'ALL')`

**Response** `200`: Phân trang với fields: `id, name, price, currency, images, isAvailable, totalSold, rating, reviewCount, categoryId, restaurantId`.

---

#### `GET /food-items/category/:categoryId`
**Auth:** JWT + Permission `FOOD_ITEM_READ`
**Params:** `categoryId: string`
**Query Params:** `?page=1&limit=10&search=...`

**Response** `200`: Phân trang với fields: `id, name, price, currency, images, isAvailable, totalSold, rating, reviewCount`.

---

#### `PATCH /food-items/:id`
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: string`

**Request Body** *(tất cả optional, partial của CreateFoodItemDto)*:
```json
{
  "name": "Tên mới",
  "price": 150000,
  "isAvailable": false
}
```

**Response** `200`: Object FoodItem đầy đủ sau khi cập nhật.

---

#### `POST /food-items/:id/images`
*Tải thêm ảnh mới cho món ăn (Multipart Form). Ảnh được tự động resize (max 1000px width), nén bằng Sharp sang định dạng `.webp` (quality 80) và upload lên Cloudinary / Local Storage.*
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: UUID v4`
**Content-Type:** `multipart/form-data`
**Ràng buộc:**
- Key form-data: `images` (kiểu file)
- Số lượng ảnh tải lên + hiện có: Tối đa **5 ảnh / món**.
- Dung lượng: Tối đa **5MB / file**.
- Định dạng cho phép: `.jpg`, `.jpeg`, `.png`, `.webp`.

**Response** `201/200`:
```json
{
  "id": "uuid",
  "name": "Pizza Margherita",
  "price": 120000,
  "images": [
    "https://res.cloudinary.com/my-cloud/image/upload/quick-bite/food-items/food-uuid-1.webp",
    "https://res.cloudinary.com/my-cloud/image/upload/quick-bite/food-items/food-uuid-2.webp"
  ]
}
```

---

#### `PUT /food-items/:id/images`
*Thay thế toàn bộ ảnh hiện tại của món ăn bằng danh sách ảnh mới (Multipart Form). Sau khi cập nhật thành công vào Database, các ảnh cũ trên Storage sẽ được tự động xóa sạch.*
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: UUID v4`
**Content-Type:** `multipart/form-data`
**Ràng buộc:**
- Key form-data: `images` (kiểu file, tối đa 5 file, <= 5MB/file).

**Response** `200`: Object FoodItem sau khi đã thay thế ảnh (kèm full URLs).

---

#### `DELETE /food-items/:id/images/:imageName`
*Xóa một ảnh cụ thể của món ăn. Xóa tên file trong Database trước, sau đó xóa file thực tế trên Cloudinary / Local Storage.*
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** 
- `id: UUID v4` (ID món ăn)
- `imageName: string` (Tên file ảnh cần xóa, VD: `food-123e4567-1725000000000.webp`)

**Response** `200`: Object FoodItem sau khi đã xóa ảnh.

---

#### `PATCH /food-items/:id/images`
*(Legacy endpoint - JSON Body) Cập nhật danh sách URL/tên ảnh qua JSON array (giữ cho backward compatibility).*
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: string`

**Request Body:**
```json
{
  "images": ["food-1.webp", "food-2.webp"]
}
```

**Response** `200`: `undefined` (void)

---

#### `PATCH /food-items/:id/variants`
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: string`

**Request Body:**
```json
{
  "variants": [
    { "name": "Size M", "priceDelta": 0 },
    { "name": "Size L", "priceDelta": 30000 }
  ]
}
```

**Response** `200`: `undefined` (void)

---

#### `PATCH /food-items/:id/toppings`
**Auth:** JWT + Permission `FOOD_ITEM_UPDATE`
**Params:** `id: string`

**Request Body:**
```json
{
  "toppings": [
    { "name": "Extra Cheese", "price": 15000 },
    { "name": "Mushroom", "price": 10000 }
  ]
}
```

**Response** `200`: `undefined` (void)

---

#### `DELETE /food-items/:id`
**Auth:** JWT + Permission `FOOD_ITEM_DELETE`
**Params:** `id: string`

**Response** `200`: `undefined` (void)

---

### 📁 Review API — `/reviews`

#### `POST /reviews/batch`
*Đánh giá món ăn theo danh sách (batch) cho một đơn hàng đã hoàn tất.*

**Auth:** Bearer JWT (yêu cầu người dùng đăng nhập)

**Request Body:**
```json
{
  "orderId": "order-uuid-or-string",
  "restaurantId": "restaurant-uuid-or-string",
  "items": [
    {
      "foodItemId": "food-item-uuid-1",
      "rating": 5,
      "comment": "Món ăn rất ngon, giao nhanh và nóng hổi!"
    },
    {
      "foodItemId": "food-item-uuid-2",
      "rating": 4,
      "comment": "Hương vị vừa miệng."
    }
  ]
}
```

**Response** `201`:
```json
[
  {
    "id": "review-uuid-1",
    "orderId": "order-uuid-or-string",
    "restaurantId": "restaurant-uuid-or-string",
    "foodItemId": "food-item-uuid-1",
    "userId": "user-uuid",
    "rating": 5,
    "comment": "Món ăn rất ngon, giao nhanh và nóng hổi!",
    "createdAt": "2026-08-19T07:04:00.000Z",
    "updatedAt": "2026-08-19T07:04:00.000Z"
  },
  {
    "id": "review-uuid-2",
    "orderId": "order-uuid-or-string",
    "restaurantId": "restaurant-uuid-or-string",
    "foodItemId": "food-item-uuid-2",
    "userId": "user-uuid",
    "rating": 4,
    "comment": "Hương vị vừa miệng.",
    "createdAt": "2026-08-19T07:04:00.000Z",
    "updatedAt": "2026-08-19T07:04:00.000Z"
  }
]
```

**Lỗi thường gặp:**
- `401 Unauthorized`: Thiếu hoặc sai JWT token.
- `409 Conflict`: `{"statusCode": 409, "message": "Món ăn trong đơn hàng này đã được đánh giá"}` (Chống spam/đánh giá trùng lặp cùng `orderId` và `foodItemId`).

---

#### `GET /reviews/restaurants/:restaurantId`
*Lấy danh sách đánh giá của một nhà hàng có phân trang, sắp xếp theo thời gian tạo mới nhất.*

**Params:** `restaurantId: string`
**Query Params:** `?page=1&limit=10`

**Response** `200`:
```json
{
  "data": [
    {
      "id": "review-uuid",
      "orderId": "order-uuid-1",
      "restaurantId": "restaurant-uuid",
      "foodItemId": "food-item-uuid-1",
      "userId": "user-uuid",
      "rating": 5,
      "comment": "Món ăn tuyệt vời!",
      "createdAt": "2026-08-19T07:04:00.000Z",
      "updatedAt": "2026-08-19T07:04:00.000Z"
    }
  ],
  "meta": {
    "page": 1,
    "limit": 10,
    "total": 1,
    "totalPages": 1
  }
}
```

---

#### `GET /reviews/food-items/:foodItemId`
*Lấy danh sách đánh giá của một món ăn cụ thể có phân trang, sắp xếp theo thời gian tạo mới nhất.*

**Params:** `foodItemId: string`
**Query Params:** `?page=1&limit=10`

**Response** `200`:
```json
{
  "data": [
    {
      "id": "review-uuid",
      "orderId": "order-uuid-1",
      "restaurantId": "restaurant-uuid",
      "foodItemId": "food-item-uuid-1",
      "userId": "user-uuid",
      "rating": 5,
      "comment": "Món ăn rất ngon, giòn và vừa miệng!",
      "createdAt": "2026-08-19T07:04:00.000Z",
      "updatedAt": "2026-08-19T07:04:00.000Z"
    }
  ],
  "meta": {
    "page": 1,
    "limit": 10,
    "total": 1,
    "totalPages": 1
  }
}
```

---

### 📁 Request Center API — `/requests`

#### `POST /requests`
*Người dùng đã đăng nhập gửi yêu cầu lên hệ thống (Đăng ký nhà hàng, Báo cáo món ăn, Góp ý hệ thống).*
**Auth:** Bearer JWT

**Request Body (Đăng ký Nhà Hàng - `RESTAURANT_REGISTRATION`):**
```json
{
  "type": "RESTAURANT_REGISTRATION",
  "payload": {
    "name": "Pho Ha Noi - Chi Nhanh Quan 1",
    "slug": "pho-ha-noi-quan-1",
    "address": {
      "line1": "123 Nguyen Hue Street",
      "ward": "Ben Nghe Ward",
      "district": "District 1",
      "city": "Ho Chi Minh City",
      "geo": {
        "type": "Point",
        "coordinates": [106.702444, 10.776192]
      }
    }
  }
}
```

**Request Body (Báo Cáo Món Ăn - `FOOD_REPORT`):**
```json
{
  "type": "FOOD_REPORT",
  "payload": {
    "foodItemId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
    "reason": "MISLEADING_IMAGE_OR_DESCRIPTION",
    "description": "The portion size and toppings differ significantly from the menu image."
  }
}
```

**Request Body (Góp Ý Hệ Thống - `SYSTEM_FEEDBACK`):**
```json
{
  "type": "SYSTEM_FEEDBACK",
  "payload": {
    "subject": "App Performance on Order History",
    "content": "The order history list takes several seconds to display on mobile network."
  }
}
```

**Response** `201`:
```json
{
  "id": "e3067db8-b570-4f5f-9f17-5735165b4c10",
  "userId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
  "type": "RESTAURANT_REGISTRATION",
  "status": "PENDING",
  "payload": {
    "name": "Pho Ha Noi - Chi Nhanh Quan 1",
    "slug": "pho-ha-noi-quan-1",
    "ownerId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
    "address": {
      "line1": "123 Nguyen Hue Street",
      "ward": "Ben Nghe Ward",
      "district": "District 1",
      "city": "Ho Chi Minh City",
      "geo": {
        "type": "Point",
        "coordinates": [106.702444, 10.776192]
      }
    }
  },
  "adminNote": null,
  "processedBy": null,
  "createdAt": "2026-08-21T10:30:00.000Z",
  "updatedAt": "2026-08-21T10:30:00.000Z"
}
```

---

#### `GET /requests/my-registration`
*Lấy thông tin hồ sơ đăng ký mở nhà hàng (`RESTAURANT_REGISTRATION`) mới nhất của người dùng đang đăng nhập (Trích xuất `userId` từ JWT token). Sử dụng để kiểm tra trạng thái phê duyệt (PENDING, APPROVED, REJECTED) hoặc chặn người dùng nộp yêu cầu trùng lặp.*
**Auth:** Bearer JWT (Không yêu cầu quyền Admin)

**Response** `200` *(Khi đã có hồ sơ)*:
```json
{
  "id": "e3067db8-b570-4f5f-9f17-5735165b4c10",
  "userId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
  "type": "RESTAURANT_REGISTRATION",
  "status": "PENDING",
  "payload": {
    "name": "Pho Ha Noi - Chi Nhanh Quan 1",
    "slug": "pho-ha-noi-quan-1",
    "ownerId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
    "address": {
      "line1": "123 Nguyen Hue Street",
      "ward": "Ben Nghe Ward",
      "district": "District 1",
      "city": "Ho Chi Minh City",
      "geo": {
        "type": "Point",
        "coordinates": [106.702444, 10.776192]
      }
    }
  },
  "adminNote": null,
  "processedBy": null,
  "createdAt": "2026-08-21T10:30:00.000Z",
  "updatedAt": "2026-08-21T10:30:00.000Z"
}
```

**Response** `200` *(Khi chưa từng gửi hồ sơ)*:
```json
null
```

---

#### `GET /requests`
*Admin xem danh sách các yêu cầu có hỗ trợ phân trang, lọc theo trạng thái, loại yêu cầu, hoặc người gửi.*
**Auth:** Bearer JWT + Permission `REQUEST_VIEW` (`Catalog.Requests.View`)
**Query Params:** `?page=1&limit=10&status=PENDING&type=RESTAURANT_REGISTRATION&userId=uuid&search=...`
**Caching:** Redis TTL 60s trên API Gateway.

**Response** `200`:
```json
{
  "data": [
    {
      "id": "e3067db8-b570-4f5f-9f17-5735165b4c10",
      "userId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
      "type": "RESTAURANT_REGISTRATION",
      "status": "PENDING",
      "payload": {
        "name": "Pho Ha Noi - Chi Nhanh Quan 1",
        "slug": "pho-ha-noi-quan-1",
        "ownerId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
        "address": {
          "line1": "123 Nguyen Hue Street",
          "ward": "Ben Nghe Ward",
          "district": "District 1",
          "city": "Ho Chi Minh City",
          "geo": {
            "type": "Point",
            "coordinates": [106.702444, 10.776192]
          }
        }
      },
      "adminNote": null,
      "processedBy": null,
      "createdAt": "2026-08-21T10:30:00.000Z",
      "updatedAt": "2026-08-21T10:30:00.000Z"
    }
  ],
  "meta": {
    "total": 1,
    "page": 1,
    "limit": 10,
    "totalPages": 1
  }
}
```

---

#### `PATCH /requests/:id/process`
*Admin xử lý (duyệt/từ chối/giải quyết) một yêu cầu. Khi `action: "APPROVE"` và `type: "RESTAURANT_REGISTRATION"`, hệ thống tự động chạy ACID Transaction tạo bản ghi `Restaurant` (status: `ACTIVE`) và cập nhật request thành `APPROVED`.*
**Auth:** Bearer JWT + Permission `REQUEST_PROCESS` (`Catalog.Requests.Process`)
**Params:** `id: UUID v4`

**Request Body (Phê duyệt):**
```json
{
  "action": "APPROVE",
  "adminNote": "Merchant business license and food safety certificate verified successfully."
}
```

**Request Body (Từ chối):**
```json
{
  "action": "REJECT",
  "adminNote": "Missing required business license document."
}
```

**Response** `200`:
```json
{
  "id": "e3067db8-b570-4f5f-9f17-5735165b4c10",
  "userId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
  "type": "RESTAURANT_REGISTRATION",
  "status": "APPROVED",
  "payload": {
    "name": "Pho Ha Noi - Chi Nhanh Quan 1",
    "slug": "pho-ha-noi-quan-1",
    "ownerId": "a823f990-2e4a-4a6c-94c6-e97bb1f0923e",
    "address": {
      "line1": "123 Nguyen Hue Street",
      "ward": "Ben Nghe Ward",
      "district": "District 1",
      "city": "Ho Chi Minh City",
      "geo": {
        "type": "Point",
        "coordinates": [106.702444, 10.776192]
      }
    }
  },
  "adminNote": "Merchant business license and food safety certificate verified successfully.",
  "processedBy": "f47ac10b-58cc-4372-a567-0e02b2c3d479",
  "createdAt": "2026-08-21T10:30:00.000Z",
  "updatedAt": "2026-08-21T10:35:00.000Z"
}
```

---

## 2. Inventory Service (`quick-bite-inventory` — Spring Boot)

Base path: `/api/v1/inventory`

---

#### `GET /api/v1/inventory`

**Response** `200`:
```json
[
  {
    "id": "uuid",
    "foodItemId": "uuid",
    "quantity": 100,
    "reservedQuantity": 5,
    "availableQuantity": 95,
    "createdAt": "2026-08-12T...",
    "updatedAt": "2026-08-12T..."
  }
]
```

---

#### `GET /api/v1/inventory/{foodItemId}`
**Params:** `foodItemId: UUID`

**Response** `200`: Một object `InventoryItemResponse` (xem cấu trúc ở trên).

---

#### `GET /api/v1/inventory/restaurant/{restaurantId}`
*Lấy danh sách tồn kho theo nhà hàng (trả về tất cả món ăn của nhà hàng kèm theo số lượng tồn kho).*

**Params:** `restaurantId: UUID`
**Query Params:** `?page=1&limit=10&categoryId=uuid&search=...`

**Response** `200`: Phân trang danh sách `InventoryItemResponse`.
```json
{
  "totalPages": 1,
  "totalElements": 1,
  "size": 10,
  "content": [
    {
      "id": "uuid",
      "foodItemId": "uuid",
      "name": "Tên món ăn",
      "quantity": 0,
      "reservedQuantity": 0,
      "availableQuantity": 0,
      "createdAt": null,
      "updatedAt": null
    }
  ],
  "number": 0
}
```

---

#### `POST /api/v1/inventory`
*Khởi tạo mới hoặc thiết lập lại số lượng tuyệt đối.*

**Request Body:**
```json
{
  "foodItemId": "uuid",
  "quantity": 100
}
```

**Response** `201`: Object `InventoryItemResponse`.

---

#### `POST /api/v1/inventory/adjust`
*Cộng/trừ số lượng tồn kho (số dương = thêm, số âm = giảm).*

**Request Body:**
```json
{
  "foodItemId": "uuid",
  "adjustmentQuantity": -5
}
```

**Response** `200`: Object `InventoryItemResponse` sau khi điều chỉnh.

---

#### `DELETE /api/v1/inventory/{foodItemId}`
**Params:** `foodItemId: UUID`

**Response** `204`: No Content

---

## 3. Payment Service (`quick-bite-payment` — Spring Boot)

Base path: `/api/payments` (hỗ trợ alias `/v1/payments`, `/payments`)

> **Bảo mật (JWT Resource Server):** Xác thực RS256 Bearer JWT qua JWKS của Identity (`at+jwt` & `JWT`). Mọi endpoint trừ `/health/**` và Swagger đều yêu cầu đăng nhập; endpoint `/admin/**` yêu cầu role `ADMIN`, `SUB-ADMIN`, hoặc `MANAGER`.
> **Phương thức hỗ trợ:** `WALLET` (tự động trừ/hoàn qua Identity Wallet API với `Idempotency-Key`), `MOCK_PAYMENT` (Sandbox).

---

#### `POST /api/payments`
*Tạo phiên thanh toán mới (Admin only).*

**Request Body:**
```json
{
  "orderId": "uuid",
  "customerId": "uuid",
  "amount": 250000.00,
  "method": "WALLET | MOCK_PAYMENT | COD | CREDIT_CARD | MOMO"
}
```

**Response** `200`:
```json
{
  "id": "uuid",
  "orderId": "uuid",
  "customerId": "uuid",
  "amount": 250000.00,
  "status": "PENDING | PROCESSING | SUCCESS | FAILED | CANCELLED | REFUND_PENDING | REFUNDED | REFUND_FAILED",
  "method": "WALLET",
  "transactionId": "TXN_...",
  "paymentUrl": "https://...",
  "failureReason": null,
  "createdAt": "2026-08-12T...",
  "updatedAt": "2026-08-12T..."
}
```

---

#### `GET /api/payments/{id}`
**Auth:** Owner (`customerId == sub`) hoặc `ADMIN`/`SUB-ADMIN`/`MANAGER`
**Params:** `id: UUID`

**Response** `200`: Object `PaymentResponseDto` (xem cấu trúc ở trên).

---

#### `GET /api/payments/order/{orderId}`
**Auth:** Owner (`customerId == sub`) hoặc `ADMIN`/`SUB-ADMIN`/`MANAGER`
**Params:** `orderId: UUID`

**Response** `200`: Object `PaymentResponseDto` kèm danh sách giao dịch sổ cái (`transactions`) của đơn hàng đó.

---

#### `POST /api/payments/{id}/mock-process`
*Giả lập kết quả thanh toán từ Sandbox UI (chỉ áp dụng cho `MOCK_PAYMENT`, Owner hoặc Admin).*
**Params:** `id: UUID`

**Request Body:**
```json
{
  "success": true,
  "failureReason": null
}
```

**Response** `200`: Object `PaymentResponseDto` sau khi xử lý (status đã cập nhật).

---

#### `GET /api/payments/my-transactions`
*Lấy lịch sử giao dịch thanh toán & hoàn tiền (dạng sao kê) của người dùng đang đăng nhập.*

**Query Params:** `page` (default `1`), `limit` (default `10`), `type` (`CHARGE | REFUND`), `method` (`WALLET | MOCK_PAYMENT`), `status` (`PENDING | PROCESSING | SUCCESS | FAILED | CANCELLED`), `search`, `fromDate`, `toDate` (ISO-8601).

**Response** `200`:
```json
{
  "items": [
    {
      "id": "uuid",
      "paymentId": "uuid",
      "orderId": "uuid",
      "customerId": "uuid",
      "type": "CHARGE | REFUND",
      "method": "WALLET | MOCK_PAYMENT",
      "amount": 22000.00,
      "currency": "VND",
      "status": "SUCCESS",
      "externalTransactionId": "...",
      "idempotencyKey": "charge:...",
      "failureReason": null,
      "retryCount": 0,
      "createdAt": "2026-12-15T...",
      "updatedAt": "2026-12-15T..."
    }
  ],
  "meta": { "page": 1, "limit": 10, "total": 2, "totalPages": 1 },
  "summary": { "totalPaidAmount": 22000.00, "totalRefundedAmount": 22000.00, "successfulCount": 2 }
}
```

---

#### `GET /api/payments/my-transactions/{transactionId}`
*Xem chi tiết biên lai một giao dịch thuộc sở hữu của người dùng đang đăng nhập (chống IDOR).*

**Response** `200`: Object `PaymentTransactionResponseDto` (hoặc `404` nếu không tồn tại / không thuộc sở hữu).

---

#### `GET /api/payments/admin/transactions`
*Tra cứu toàn bộ sổ cái giao dịch Payment Service (Admin / Sub-Admin / Manager).*

**Query Params:** `page`, `limit`, `customerId`, `orderId`, `type`, `method`, `status`, `search`, `fromDate`, `toDate`.

---

#### `POST /api/payments/admin/transactions/{id}/retry-refund`
*Kích hoạt thử lại thủ công một giao dịch hoàn tiền đang ở trạng thái `FAILED` (Admin / Sub-Admin / Manager).*

---

## 4. Order Service (`quick-bite-order` — .NET / ABP Framework)

> ABP tự động generate route dạng `/api/app/order` từ `IOrderAppService`.
> Các phương thức `Task<T>` → `GET`, `Task Create/Update` → `POST/PUT`, method có `Id` → route `/{id}`.

---

#### `POST /api/app/order`
*Tạo đơn hàng mới.*

**Request Body:**
```json
{
  "restaurantId": "uuid",
  "customerId": "uuid",
  "deliveryAddress": {
    "receiverName": "Nguyễn Văn A",
    "phoneNumber": "0901234567",
    "addressLine": "123 Đường XYZ",
    "ward": "Phường 1",
    "district": "Quận 1",
    "province": "TP. Hồ Chí Minh",
    "note": "Gõ chuông khi đến"
  },
  "items": [
    {
      "foodItemId": "uuid",
      "quantity": 2,
      "selectedVariantName": "Size L",
      "selectedToppings": ["Extra Cheese", "Mushroom"]
    }
  ]
}
```

**Response** `200`: Object `OrderDto`:
```json
{
  "id": "uuid",
  "orderCode": "ORD-2026-XXXXX",
  "customerId": "uuid",
  "restaurantId": "uuid",
  "status": "Draft | Submitted | Confirmed | Preparing | Delivering | Delivered | Cancelled | Refunded",
  "totalAmount": 250000.00,
  "deliveryAddress": { "receiverName": "...", "phoneNumber": "...", "addressLine": "...", "ward": "...", "district": "...", "province": "...", "note": "..." },
  "items": [
    { "foodItemId": "uuid", "foodName": "Pizza Margherita", "quantity": 2, "unitPrice": 120000, "totalPrice": 240000, "selectedVariantName": "Size L", "selectedToppings": ["Extra Cheese"] }
  ],
  "creationTime": "2026-08-12T..."
}
```

---

#### `GET /api/app/order/{id}`
**Params:** `id: UUID`

**Response** `200`: Object `OrderDto` đầy đủ (xem cấu trúc ở trên).

---

#### `PUT /api/app/order/{id}`
*Cập nhật đơn hàng (chỉ khi còn ở trạng thái Draft).*
**Params:** `id: UUID`

**Request Body:**
```json
{
  "deliveryAddress": { "receiverName": "...", "phoneNumber": "...", "addressLine": "...", "ward": "...", "district": "...", "province": "..." },
  "items": [
    { "foodItemId": "uuid", "quantity": 3, "selectedVariantName": null, "selectedToppings": [] }
  ]
}
```

**Response** `200`: Object `OrderDto` sau khi cập nhật.

---

#### `GET /api/app/order/my-orders`
*Lấy danh sách đơn hàng của người dùng hiện tại.*

**Response** `200`: `OrderDto[]`

---

#### `GET /api/app/order/by-restaurant`
*Lấy danh sách đơn hàng theo nhà hàng (dành cho Merchant / Aggregation).*

**Query Params:** `?restaurantId=uuid&status=...&search=...&skipCount=0&maxResultCount=10`

**Response** `200`: `PagedResultDto<OrderDto>`
```json
{
  "totalCount": 25,
  "items": [
    {
      "id": "uuid",
      "orderCode": "ORD-2026-XXXXX",
      "customerId": "uuid",
      "restaurantId": "uuid",
      "status": "Draft | Submitted | Confirmed | Preparing | Delivering | Delivered | Cancelled | Refunded",
      "totalAmount": 250000.00,
      "deliveryAddress": { "receiverName": "...", "phoneNumber": "...", "addressLine": "...", "ward": "...", "district": "...", "province": "...", "note": "..." },
      "items": [
        { "foodItemId": "uuid", "foodName": "Pizza Margherita", "quantity": 2, "unitPrice": 120000, "totalPrice": 240000, "selectedVariantName": "Size L", "selectedToppings": ["Extra Cheese"] }
      ],
      "creationTime": "2026-08-12T..."
    }
  ]
}
```

---

#### `POST /api/app/order/{id}/submit`
*Xác nhận đặt đơn (chuyển trạng thái Draft → Submitted).*
**Params:** `id: UUID`

**Response** `200`: `void`

---

#### `PUT /api/app/order/{id}/status`
*Cập nhật trạng thái đơn hàng (dành cho Admin/Staff).*
**Params:** `id: UUID`

**Request Body:**
```json
{
  "status": "Confirmed | Preparing | Delivering | Delivered | Cancelled",
  "note": "Lý do hoặc ghi chú"
}
```

**Response** `200`: Object `OrderDto` sau khi cập nhật.

---

#### `GET /api/app/order/admin-list`
*Lấy danh sách toàn bộ đơn hàng trong hệ thống cho Admin giám sát (hỗ trợ lọc theo mã đơn, khách hàng, trạng thái, và khoảng thời gian).*
**Auth:** Bearer JWT + Permission `Order.Orders.AdminView`
**Query Params:** `?search=...&status=...&startDate=2026-08-01&endDate=2026-08-20&skipCount=0&maxResultCount=50`

**Response** `200`: `PagedResultDto<OrderDto>`
```json
{
  "totalCount": 100,
  "items": [
    {
      "id": "uuid",
      "orderCode": "QB-20260820035730-8882",
      "customerId": "uuid",
      "restaurantId": "uuid",
      "status": "Completed",
      "totalAmount": 250000.00,
      "deliveryAddress": {
        "receiverName": "Nguyễn Văn A",
        "phoneNumber": "0901234567",
        "addressLine": "123 Đường ABC",
        "ward": "Phường 1",
        "district": "Quận 1",
        "province": "TP. HCM",
        "note": "Giao tận tay"
      },
      "items": [
        {
          "foodItemId": "uuid",
          "foodName": "Pizza Hải Sản",
          "quantity": 2,
          "unitPrice": 125000,
          "totalPrice": 250000,
          "selectedVariantName": "Size L",
          "selectedToppings": ["Extra Cheese"]
        }
      ],
      "statusHistories": [
        {
          "id": "uuid",
          "orderId": "uuid",
          "fromStatus": "Preparing",
          "toStatus": "Delivering",
          "reason": "Tài xế đã nhận món",
          "changedBy": "Merchant",
          "changedAt": "2026-08-20T04:15:00Z"
        }
      ],
      "creationTime": "2026-08-20T03:57:30Z"
    }
  ]
}
```

---

#### `POST /api/app/order/{id}/force-cancel`
*Hủy đơn hàng khẩn cấp quyền Admin (bỏ qua các ràng buộc thông thường và trigger Saga hoàn tiền/hoàn kho).*
**Auth:** Bearer JWT + Permission `Order.Orders.ForceCancel`
**Params:** `id: UUID`

**Request Body:**
```json
{
  "reason": "Lý do can thiệp hủy khẩn cấp của Admin"
}
```

**Response** `200`: `void`

---

#### `POST /api/app/order/{id}/cancel`
*Hủy đơn hàng.*
**Params:** `id: UUID`

**Response** `200`: `void`

---

#### `POST /api/app/order/{id}/refund`
*Yêu cầu hoàn tiền. Bị chặn nếu đơn hàng đã hoàn thành quá 24 giờ (`Order:000007`) hoặc khách hàng đã xác nhận nhận hàng (`Order:000012`).*
**Params:** `id: UUID`

**Request Body** *(optional)*:
```json
{
  "reason": "Lý do hoàn tiền"
}
```

**Response** `200`: `void`

---

#### `POST /api/app/order/{id}/confirm-receipt`
*Khách hàng (chủ đơn) xác nhận đã nhận đúng sản phẩm khi đơn hàng ở trạng thái `Completed` (idempotent). Khóa hoàn tiền ngay lập tức và mở khóa xuất hóa đơn điện tử.*
**Params:** `id: UUID`

**Response** `200`: `OrderDto`

---

#### `POST /api/app/order/{id}/bill`
*Xuất hóa đơn điện tử PDF có chữ ký số (Idempotent — gọi lại sẽ trả về metadata hiện có). Cho phép `Customer`, `Merchant` (chủ nhà hàng) hoặc `Admin` khi đơn đã `Completed` quá 24 giờ hoặc đã được khách hàng xác nhận nhận hàng.*
**Params:** `id: UUID`

**Response** `200`:
```json
{
  "orderId": "UUID",
  "orderCode": "QB-20261218-1234",
  "documentId": "UUID (hoặc chuỗi rỗng nếu chưa có)",
  "documentCode": "DOC-2026-XXXXXXXX",
  "issuedAt": "2026-12-18T05:33:53Z",
  "downloadExpiresAt": "2027-02-18T05:33:53Z",
  "isDownloadable": true
}
```

---

#### `GET /api/app/order/{id}/bill/download`
*Tải file PDF hóa đơn điện tử đã ký (hiệu lực tải lại trong vòng 2 tháng kể từ `billIssuedAt`). Trả về kèm các header `Content-Disposition`, `X-Document-Code`, `X-Document-Id`, `Cache-Control: private, no-store`, `X-Content-Type-Options: nosniff`; API Gateway proxy ở chế độ `arraybuffer`.*
**Params:** `id: UUID`

**Response** `200`: `application/pdf` (binary stream)

---

## 5. Identity Service (`quick-bite-identity` — .NET / ABP Framework)

> ABP sử dụng OpenIddict làm Authorization Server (SSO). Hỗ trợ OAuth 2.0 Token Endpoint (`/connect/token`) với Password Grant, Refresh Token Grant, và Authorization Code Grant.

---

### 🔑 OpenIddict OAuth 2.0 Token API — `/connect/token`

#### `POST /connect/token` (Password Grant — Login)
*Cấp phát Access Token & Refresh Token khi người dùng đăng nhập bằng tài khoản và mật khẩu.*

> **Lưu ý Token Optimization:**
> - Cần truyền `offline_access` trong `scope` để nhận `refresh_token`.
> - Quyền trong `access_token` được lọc theo `Scope` / `ClientId`. Nếu số quyền được cấp vượt quá `40`, JWT sẽ trả về `"perm_overage": true` + `"pver"` thay vì nhồi mảng `permissions`; client/service gọi `GET /api/auth/my-permissions` để lấy danh sách quyền đầy đủ.

**Content-Type:** `application/x-www-form-urlencoded`

**Request Body:**
```
grant_type=password
client_id=QuickBite_Portal
scope=openid profile email roles offline_access Identity
username=admin@quickbite.vn
password=P@ssword123
```

**Response** `200`:
```json
{
  "access_token": "eyJhbGciOi...",
  "token_type": "Bearer",
  "expires_in": 3600,
  "refresh_token": "f47ac10b-58cc-4372-a567-0e02b2c3d479",
  "id_token": "eyJhbGciOi..."
}
```

---

#### `POST /connect/token` (Refresh Token Grant — Silent Refresh)
*Tự động lấy Access Token mới khi Access Token cũ hết hạn (sử dụng Refresh Token đã cấp).*

**Content-Type:** `application/x-www-form-urlencoded`

**Request Body:**
```
grant_type=refresh_token
client_id=QuickBite_Portal
refresh_token=f47ac10b-58cc-4372-a567-0e02b2c3d479
scope=openid profile email roles offline_access Identity
```

**Response** `200`:
```json
{
  "access_token": "eyJhbGciOi...",
  "token_type": "Bearer",
  "expires_in": 3600,
  "refresh_token": "a1b2c3d4-...", // Optional new sliding refresh token
  "id_token": "eyJhbGciOi..."
}
```

---

### 🔐 Auth API — `/api/app/auth`

#### `POST /api/app/auth/login`

**Request Body:**
```json
{
  "userNameOrEmailAddress": "admin@quickbite.vn",
  "password": "P@ssword123",
  "rememberMe": false
}
```

**Response** `200`:
```json
{
  "token": "eyJhbGciOi...",
  "expireIn": 3600
}
```

---

#### `GET /api/auth/my-permissions`
*Lấy danh sách quyền đã lọc theo Scope/ClientId của token đang gọi (dùng khi JWT có `"perm_overage": true`).*

**Auth:** `Bearer <access_token>`

**Query Params (tùy chọn):** `?group=Catalog` (hoặc `Order`, `Identity`, `Gateway`, `Device`)

**Response** `200`:
```json
{
  "sub": "3a2475af-0258-04a0-c31f-8d0a7ee5ea73",
  "clientId": "QuickBite_Portal",
  "pver": "30a9e431",
  "permissions": [
    "Catalog.Restaurants",
    "Catalog.Restaurants.View",
    "Order.Orders.AdminView"
  ]
}
```

---

### 👤 Account API — `/api/app/account`

#### `GET /api/app/account`
**Query Params** *(từ `GetIdentityUsersInput`)*: `?filter=...&roleId=...&sorting=...&skipCount=0&maxResultCount=10`

**Response** `200`:
```json
{
  "items": [
    {
      "id": "uuid",
      "userName": "john.doe",
      "name": "John",
      "surname": "Doe",
      "email": "john@quickbite.vn",
      "phoneNumber": "0901234567",
      "isActive": true,
      "creationTime": "2026-08-12T..."
    }
  ],
  "totalCount": 1
}
```

---

#### `GET /api/app/account/{id}`
**Params:** `id: UUID`

**Response** `200`: Một object `IdentityUserDto`.

---

#### `GET /api/app/account/role`
*Lấy tất cả roles hiện có.*

**Response** `200`: `IdentityRoleDto[]`
```json
[
  { "id": "uuid", "name": "Admin", "isDefault": false, "isStatic": true, "isPublic": true }
]
```

---

#### `GET /api/app/account/{id}/role`
*Lấy danh sách tên role của một user.*
**Params:** `id: UUID`

**Response** `200`: `string[]` — ví dụ `["Admin", "Staff"]`

---

#### `POST /api/app/account`
*Tạo tài khoản người dùng mới.*

**Request Body** (`IdentityUserCreateDto`):
```json
{
  "userName": "john.doe",
  "name": "John",
  "surname": "Doe",
  "email": "john@quickbite.vn",
  "phoneNumber": "0901234567",
  "password": "P@ssword123",
  "isActive": true,
  "roleNames": ["Staff"]
}
```

**Response** `200`: Object `IdentityUserDto`.

---

#### `PUT /api/app/account/{id}`
*Cập nhật thông tin tài khoản.*
**Params:** `id: UUID`

**Request Body** (`IdentityUserUpdateDto`):
```json
{
  "userName": "john.doe.updated",
  "name": "John",
  "surname": "Doe",
  "email": "john@quickbite.vn",
  "phoneNumber": "0901234567",
  "isActive": true,
  "roleNames": ["Admin"]
}
```

**Response** `200`: Object `IdentityUserDto` sau khi cập nhật.

---

#### `PUT /api/app/account/{id}/user-roles`
*Cập nhật toàn bộ danh sách role cho một user.*
**Params:** `id: UUID`

**Request Body:**
```json
["Admin", "Staff"]
```

**Response** `200`: `void`

---

#### `DELETE /api/app/account/{id}`
**Params:** `id: UUID`

**Response** `200`: `void`

---

### 👤 My Profile API — `/api/app/my-profile` (Self-Service)

> Endpoints cho phép người dùng tự xem, cập nhật thông tin cá nhân và đổi mật khẩu an toàn. 
> Hệ thống **tự động trích xuất `userId` từ JWT Token** (`CurrentUser.Id`), **chống lỗi IDOR 100%**.

#### `GET /api/app/my-profile`
*Lấy thông tin tài khoản của user đang đăng nhập.*
**Auth:** Bearer JWT

**Response** `200`:
```json
{
  "id": "uuid",
  "userName": "customer_demo",
  "email": "customer@quickbite.vn",
  "name": "Nguyễn",
  "surname": "Văn A",
  "phoneNumber": "0901234567",
  "phoneNumberConfirmed": false,
  "emailConfirmed": true,
  "creditBalance": 200000.00,
  "pointBalance": 2,
  "walletStatus": 1
}
```
> *Ghi chú*: `walletStatus`: `1` = `Active`, `2` = `Frozen`.

---

#### `PUT /api/app/my-profile`
*Cập nhật thông tin cá nhân (UserName, PhoneNumber, Name, Surname) của user đang đăng nhập.*
**Auth:** Bearer JWT

**Request Body:**
```json
{
  "userName": "customer_updated",
  "phoneNumber": "0912345678",
  "name": "Nguyễn",
  "surname": "Văn B"
}
```

**Response** `200`: Object `MyProfileDto` sau khi cập nhật.

---

#### `POST /api/app/my-profile/change-password`
*Đổi mật khẩu cho user đang đăng nhập.*
**Auth:** Bearer JWT

**Request Body:**
```json
{
  "currentPassword": "OldPassword@123",
  "newPassword": "NewPassword@456"
}
```

**Response** `200`: `void`

---

### 💰 Wallet API — `/api/wallet` (Credit VND & Loyalty Points)

> Hệ thống Ví thống nhất (`1 User = 1 Wallet`) dùng chung cho toàn hệ sinh thái QuickBite.
> - **Mọi endpoint ghi/trừ/hoàn tiền của Service** bắt buộc:
>   1. Dùng Access Token từ `POST /connect/token` với `grant_type=client_credentials`, `client_id` kiểu `confidential` có `ClientSecret` trong OpenIddict, và `scope=Wallet` (ví dụ: `quickbite_wallet_service`).
>   2. Truyền header `Idempotency-Key` (`^[A-Za-z0-9._:-]{8,128}$`). Lặp lại cùng key & payload trả `200 OK` với `isIdempotentReplay: true`; sai lệch payload trả `409 Conflict` (`Identity:Wallet:0009`).

#### Bước lấy OAuth2 Token cho Service (`POST /connect/token`)
```http
POST /connect/token
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials&client_id=quickbite_wallet_service&client_secret=<SECRET>&scope=Wallet
```

#### Danh sách 16 Endpoints `/api/wallet`

| Nhóm | Method & Route | Auth / Quyền | Mô tả |
| :--- | :--- | :--- | :--- |
| User | `GET /api/wallet/me` | User JWT (`Wallet.Self.View`) | Xem số dư Credit, Point, trạng thái ví & chính sách quy đổi |
| User | `GET /api/wallet/me/transactions` | User JWT (`Wallet.Self.View`) | Lịch sử giao dịch sổ cái của chính user (phân trang, lọc) |
| User | `POST /api/wallet/me/convert` | User JWT (`Wallet.Self.Convert`) + `Idempotency-Key` | Quy đổi `CreditToPoint` (bảo toàn tiền lẻ) hoặc `PointToCredit` |
| Shared | `GET /api/wallet/conversion-rate` | Authenticated (`Wallet.Self.View` / `Wallet.Users.View`) | Xem tỷ giá quy đổi & preview kết quả (`direction`, `amount`) |
| Service | `GET /api/wallet/users/{userId}` | Token (`Wallet.Users.View`) | Xem ví của một user theo `userId` |
| Service | `GET /api/wallet/users/{userId}/transactions` | Token (`Wallet.Users.View`) | Xem sổ cái giao dịch của user theo `userId` |
| Service | `POST /api/wallet/users/{userId}/top-up` | Confidential Client + `Wallet` scope (`Wallet.Credits.TopUp`) | Nạp tiền Credit (`amount > 0`, tối đa 2 số lẻ) |
| Service | `POST /api/wallet/users/{userId}/reward-points` | Confidential Client + `Wallet` scope (`Wallet.Points.Reward`) | Cộng điểm (`Direct` hoặc `FromSpend`, mặc định `100.000đ = 1 point`) |
| Service | `POST /api/wallet/users/{userId}/deduct-credit` | Confidential Client + `Wallet` scope (`Wallet.Credits.Deduct`) | Trừ tiền Credit |
| Service | `POST /api/wallet/users/{userId}/deduct-points` | Confidential Client + `Wallet` scope (`Wallet.Points.Deduct`) | Trừ điểm thưởng |
| Service | `POST /api/wallet/users/{userId}/deduct-combined` | Confidential Client + `Wallet` scope (`Wallet.Credits.Deduct` & `Wallet.Points.Deduct`) | Trừ gộp Credit + Point nguyên tử (atomic rollback nếu thiếu 1 bên) |
| Service | `POST /api/wallet/users/{userId}/refund-credit` | Confidential Client + `Wallet` scope (`Wallet.Refund`) | Hoàn Credit gắn chặt `originalTransactionId` (hỗ trợ hoàn nhiều đợt <= gốc, cho phép khi ví `Frozen`) |
| Service | `POST /api/wallet/users/{userId}/refund-points` | Confidential Client + `Wallet` scope (`Wallet.Refund`) | Hoàn Point gắn chặt `originalTransactionId` |
| Admin | `POST /api/wallet/users/{userId}/admin-adjust` | Admin JWT (`Wallet.AdminAdjust`) + `Idempotency-Key` | Điều chỉnh số dư thủ công (yêu cầu `reason >= 10` ký tự) |
| Admin | `PUT /api/wallet/users/{userId}/status` | Admin JWT (`Wallet.ManageStatus`) | Đóng băng (`Frozen`) / Mở khóa (`Active`) ví |
| Admin | `PUT /api/wallet/settings/conversion-rate` | Admin JWT (`Wallet.ManageSettings`) | Cập nhật tỷ giá, bật/tắt 2 chiều quy đổi và hạn mức an toàn |

#### Bảng mã lỗi nghiệp vụ & bảo mật (`Identity:Wallet:*`)

| Mã lỗi | HTTP | Ý nghĩa |
| :--- | :---: | :--- |
| `Identity:Wallet:0001` | `404` | User không tồn tại |
| `Identity:Wallet:0002` | `403` | Tài khoản user đang bị vô hiệu hóa (`IsActive = false`) |
| `Identity:Wallet:0003` | `403` | Ví đang bị đóng băng (`Frozen`) |
| `Identity:Wallet:0004` | `422` | Số dư Credit không đủ |
| `Identity:Wallet:0005` | `422` | Số dư Point không đủ |
| `Identity:Wallet:0006` | `400` | Số tiền / số điểm không hợp lệ |
| `Identity:Wallet:0007` | `422` | Vượt hạn mức cho phép trên 1 giao dịch |
| `Identity:Wallet:0008` | `400` | Thiếu hoặc sai định dạng header `Idempotency-Key` |
| `Identity:Wallet:0009` | `409` | Trùng `Idempotency-Key` nhưng khác payload (`RequestHash` mismatch) |
| `Identity:Wallet:0010` | `404` | Không tìm thấy giao dịch gốc `originalTransactionId` |
| `Identity:Wallet:0011` | `422` | Giao dịch gốc không hợp lệ để hoàn (không phải `Deduct` / khác user / khác loại tài sản) |
| `Identity:Wallet:0012` | `422` | Tổng tiền/điểm hoàn vượt quá số lượng đã trừ ban đầu |
| `Identity:Wallet:0013` | `422` | Chiều quy đổi hiện đang bị tắt bởi cấu hình |
| `Identity:Wallet:0014` | `422` | Số tiền/điểm quy đổi nhỏ hơn mức tối thiểu của 1 đơn vị |
| `Identity:Wallet:0015` | `400` | Tỷ giá quy đổi không hợp lệ |
| `Identity:Wallet:0016` | `403` | Token thiếu scope `"Wallet"` |
| `Identity:Wallet:0017` | `403` | Endpoint chỉ chấp nhận OpenIddict `confidential` client có `ClientSecret` qua `client_credentials` |

---

## 6. API Gateway Aggregation Services (`quick-bite-api-gateway` — NestJS, port 3000)

> Các endpoint Aggregation trên API Gateway giúp tự động xử lý bảo mật chống lỗi IDOR và tổng hợp dữ liệu từ nhiều microservices.

---

### 🏪 Merchant API — `/merchant`

#### `GET /merchant/orders`
*Lấy danh sách đơn hàng cho Merchant hiện tại (Bảo mật chống lỗi IDOR).*
*API Gateway tự động trích xuất `userId` từ JWT Token -> gọi Catalog Service lấy `restaurantId` -> query Order Service.*

**Auth:** JWT Bearer Token (Bắt buộc)

**Query Params:** `?status=...&search=...&page=1&limit=10`

**Response** `200`: `PagedResultDto<OrderDto>`
```json
{
  "totalCount": 25,
  "items": [
    {
      "id": "uuid",
      "orderCode": "ORD-2026-XXXXX",
      "customerId": "uuid",
      "restaurantId": "uuid",
      "status": "Confirmed",
      "totalAmount": 250000.00,
      "deliveryAddress": {
        "receiverName": "...",
        "phoneNumber": "...",
        "addressLine": "...",
        "ward": "...",
        "district": "...",
        "province": "...",
        "note": "..."
      },
      "items": [
        {
          "foodItemId": "uuid",
          "foodName": "Pizza Margherita",
          "quantity": 2,
          "unitPrice": 120000,
          "totalPrice": 240000,
          "selectedVariantName": "Size L",
          "selectedToppings": ["Extra Cheese"]
        }
      ],
      "creationTime": "2026-08-12T..."
    }
  ]
}
```

#### `GET /merchant/dashboard`
*Lấy toàn bộ số liệu thống kê Dashboard tổng hợp thời gian thực cho Merchant (Doanh thu hôm nay, KPI so sánh với hôm qua, Biểu đồ doanh thu 7 ngày, Phân loại lý do hủy, 5 đơn hàng mới nhất).*
*API Gateway tự động trích xuất `userId` từ JWT -> gọi Catalog Service lấy `restaurantId` + Đánh giá sao (`rating.avg`) -> gọi Order Service tính toán dữ liệu tổng hợp.*

**Auth:** JWT Bearer Token (Bắt buộc)

**Response** `200`:
```json
{
  "success": true,
  "statusCode": 200,
  "data": {
    "kpiSummary": {
      "revenueToday": 2580000.0,
      "revenueYesterday": 2290000.0,
      "revenueChange": "+12.5%",
      "isRevenuePositive": true,
      "ordersToday": 45,
      "ordersYesterday": 41,
      "ordersChange": "+8.2%",
      "isOrdersPositive": true,
      "cancelRateToday": 4.4,
      "cancelRateYesterday": 5.9,
      "cancelRateChange": "-1.5%",
      "isCancelRatePositive": true,
      "averageRating": 4.8,
      "ratingChange": "+0.2",
      "totalReviews": 128
    },
    "revenueData": [
      {
        "date": "11/08",
        "dayName": "T2",
        "revenue": 1850000.0,
        "ordersCount": 32
      },
      {
        "date": "17/08",
        "dayName": "CN",
        "revenue": 2580000.0,
        "ordersCount": 45
      }
    ],
    "cancelReasonData": [
      {
        "name": "Khách đổi ý",
        "value": 40.0,
        "color": "#f97316",
        "count": 8
      },
      {
        "name": "Hết món ăn",
        "value": 30.0,
        "color": "#ef4444",
        "count": 6
      }
    ],
    "recentOrders": [
      {
        "id": "uuid",
        "orderCode": "QB-2026-8841",
        "customerName": "Nguyễn Văn An",
        "itemsSummary": "2x Cơm Tấm Sườn Bì, 1x Trà Đào Cam Sả",
        "itemsCount": 3,
        "time": "5 phút trước",
        "total": 145000.0,
        "status": "PENDING"
      }
    ]
  }
}
```

---

## 4. Order Service (`quick-bite-order` — .NET ABP Framework)

### 📁 Order App Service — `/api/app/order`

#### `GET /api/app/order/statistics`
*Tính toán và tổng hợp dữ liệu thống kê doanh thu, tỷ lệ hủy, danh sách đơn gần đây cho một nhà hàng cụ thể (Domain: Order & Restaurant Statistics).*

**Query Params:** `?restaurantId=uuid` (Bắt buộc)

**Response** `200`: `RestaurantOrderStatisticsDto`
```json
{
  "kpiSummary": { ... },
  "revenueData": [ ... ],
  "cancelReasonData": [ ... ],
  "recentOrders": [ ... ]
}
```

---

#### `GET /api/app/order/admin-statistics`
*Tính toán và tổng hợp dữ liệu thống kê toàn hệ thống cho Admin: tổng số đơn, đơn hôm nay, tổng doanh thu, doanh thu hôm nay, chuỗi doanh thu 30 ngày và phân bố trạng thái đơn hàng.*

**Auth:** JWT Bearer Token (Admin / `Order.Orders.AdminView`)

**Response** `200`: `AdminOrderStatisticsDto`
```json
{
  "totalOrders": 1250,
  "todayOrders": 386,
  "totalRevenue": 142800000.0,
  "revenueToday": 18500000.0,
  "activeRestaurantsCount": 48,
  "revenue30Days": [
    {
      "date": "01/08",
      "dayName": "T2",
      "revenue": 5200000.0,
      "ordersCount": 42
    }
  ],
  "orderStatusBreakdown": [
    {
      "status": "Delivered",
      "name": "Đã giao hàng",
      "count": 920,
      "percentage": 73.6,
      "color": "#10b981"
    },
    {
      "status": "Pending",
      "name": "Chờ xác nhận",
      "count": 130,
      "percentage": 10.4,
      "color": "#f59e0b"
    },
    {
      "status": "Cancelled",
      "name": "Đã hủy đơn",
      "count": 80,
      "percentage": 6.4,
      "color": "#ef4444"
    }
  ]
}
```

---

## 5. API Gateway (`quick-bite-api-gateway` — NestJS, port 3001)

### 📁 Health & Diagnostics API — `/api/health`

#### `GET /api/health` (hoặc `GET /health`)
*Kiểm tra tình trạng sức khỏe kết nối thời gian thực của API Gateway, Redis, MongoDB và tất cả microservices (Identity, Catalog, Order, Inventory, Payment).*

**Response** `200` (hoặc `503` nếu có service Unhealthy):
```json
{
  "status": "Healthy", // "Healthy" | "Degraded" | "Unhealthy"
  "total_duration_ms": 342,
  "timestamp": "2026-08-22T06:50:00.000Z",
  "entries": {
    "system_resources": {
      "status": "Healthy",
      "description": "API Gateway memory operational.",
      "duration_ms": 12,
      "data": { "working_set_mb": 64, "heap_total_mb": 42, "heap_used_mb": 28 }
    },
    "redis": { "status": "Healthy", "description": "Redis connection healthy.", "duration_ms": 5 },
    "mongodb": { "status": "Healthy", "description": "MongoDB connection healthy.", "duration_ms": 8 },
    "identity_service": { "status": "Healthy", "description": "identity_service is healthy", "duration_ms": 45 },
    "order_service": { "status": "Healthy", "description": "order_service is healthy", "duration_ms": 52 },
    "catalog_service": { "status": "Healthy", "description": "catalog_service is healthy", "duration_ms": 38 },
    "inventory_service": { "status": "Healthy", "description": "inventory_service is healthy", "duration_ms": 40 },
    "payment_service": { "status": "Healthy", "description": "payment_service is healthy", "duration_ms": 44 }
  }
}
```

---

### 📁 Admin Analytics API — `/api/admin/stats`

#### `GET /api/admin/stats/overview`
*Tổng hợp các chỉ số KPI vận hành toàn hệ thống cho trang Admin Dashboard (Tổng số nhà hàng Active, Đơn hàng hôm nay, Tổng doanh thu hệ thống).*
*Dữ liệu được lưu Redis Cache tại Gateway (TTL: 24h) nhằm giảm tải tối đa cho downstream services. Truyền query param `?refresh=true` nếu muốn ép tính toán lại.*

**Auth:** JWT Bearer Token (Yêu cầu Role Admin)

**Query Params:** `?refresh=true` (Tùy chọn - Ép tính toán và cập nhật cache mới)

**Response** `200`:
```json
{
  "success": true,
  "statusCode": 200,
  "message": "Admin overview statistics retrieved successfully",
  "data": {
    "totalActiveRestaurants": 48,
    "todayOrders": 386,
    "totalSystemRevenue": 142800000,
    "cachedAt": "2026-08-22T07:05:00.000Z"
  },
  "cached": true
}
```

---

#### `GET /api/admin/stats/charts`
*Tổng hợp dữ liệu chuỗi thời gian doanh thu 30 ngày và tỷ lệ phân bố các trạng thái đơn hàng toàn hệ thống.*
*Dữ liệu được lưu Redis Cache tại Gateway (TTL: 24h). Truyền query param `?refresh=true` nếu muốn ép tính toán lại.*

**Auth:** JWT Bearer Token (Yêu cầu Role Admin)

**Query Params:** `?refresh=true` (Tùy chọn - Ép tính toán và cập nhật cache mới)

**Response** `200`:
```json
{
  "success": true,
  "statusCode": 200,
  "message": "Admin charts statistics retrieved successfully",
  "data": {
    "revenueChart": [
      {
        "date": "01/08",
        "dayName": "T2",
        "revenue": 5200000,
        "ordersCount": 42
      }
    ],
    "orderStatusChart": [
      {
        "status": "Delivered",
        "name": "Đã giao hàng",
        "count": 920,
        "percentage": 73.6,
        "color": "#10b981"
      },
      {
        "status": "Pending",
        "name": "Chờ xác nhận",
        "count": 130,
        "percentage": 10.4,
        "color": "#f59e0b"
      }
    ],
    "cachedAt": "2026-08-22T07:05:00.000Z"
  },
  "cached": true
}
```

---

#### `POST /api/admin/stats/reset-cache` (hoặc `POST /api/admin/stats/refresh`)
*Chủ động xóa toàn bộ Redis Cache của Admin Analytics (`admin:stats:*`) trên API Gateway và thực thi tính toán lại dữ liệu mới nhất từ Catalog Service & Order Service.*

**Auth:** JWT Bearer Token (Yêu cầu Role Admin)

**Response** `200`:
```json
{
  "success": true,
  "statusCode": 200,
  "message": "Admin analytics cache has been invalidated and refreshed with fresh data",
  "data": {
    "overview": {
      "totalActiveRestaurants": 48,
      "todayOrders": 386,
      "totalSystemRevenue": 142800000,
      "cachedAt": "2026-08-22T07:05:00.000Z"
    },
    "charts": {
      "revenueChart": [ ... ],
      "orderStatusChart": [ ... ],
      "cachedAt": "2026-08-22T07:05:00.000Z"
    }
  }
}
```

---

### 📁 Admin Restaurant Management BFF API — `/api/admin/restaurants`

#### `POST /api/admin/restaurants`
*Tạo nhà hàng mới từ Admin Portal với kiểm tra quyền sở hữu Merchant liên dịch vụ (Identity + Catalog).*

**Auth:** JWT Bearer Token (Yêu cầu Admin Portal role: `admin`, `sub-admin`, `manager`)

**Quy tắc Validate (BFF + Catalog):**
- `ownerId` bắt buộc đúng định dạng UUID / ABP Sequential GUID.
- Tài khoản `ownerId` phải tồn tại và đang hoạt động (`isActive = true`, không bị khóa) tại Identity Service.
- Tài khoản phải có role `Merchant` (chấp nhận tài khoản kiêm nhiều role như `Admin` + `Merchant`).
- Merchant đó chưa sở hữu nhà hàng nào khác tại Catalog Service (`409 Conflict` nếu đã có quán).

**Request Body:** Giống `POST /restaurants` của Catalog Service.

**Response** `201`: Object `Restaurant` vừa tạo.

---

#### `PATCH /api/admin/restaurants/:id`
*Cập nhật thông tin nhà hàng hoặc chuyển nhượng chủ sở hữu từ Admin Portal.*

**Auth:** JWT Bearer Token (Yêu cầu Admin Portal role: `admin`, `sub-admin`, `manager`)
**Params:** `id: UUID v4`

**Quy tắc xử lý `ownerId`:**
- Nếu không truyền `ownerId` hoặc để trống (trường hợp tài khoản chủ cũ đã bị xóa và Admin chỉ muốn sửa tên/địa chỉ/trạng thái): BFF tự loại bỏ `ownerId` khỏi payload để giữ nguyên giá trị cũ và lưu các trường khác bình thường.
- Nếu `ownerId` thay đổi so với chủ hiện tại: BFF thực hiện đầy đủ 4 bước kiểm tra (UUID hợp lệ, tài khoản tồn tại & đang hoạt động, có role `Merchant`, và chưa sở hữu nhà hàng nào khác) trước khi forward sang Catalog Service.

**Request Body:** Giống `PATCH /restaurants/:id` của Catalog Service (`name`, `ownerId`, `address`, `status`: `'open' | 'closed'`).

**Response** `200`: Object `Restaurant` sau khi cập nhật.


---

## 5. Catalog Service - Search & Recommendations API (`quick-bite-catalog` / `quick-bite-api-gateway`)

### 📁 Advanced Search API — `/search`

#### `GET /catalog/search`
*Full-Text Search kết hợp tính khoảng cách vị trí (PostGIS ST_Distance) và điểm Trending.*

**Query Params:**
- `q` (string, optional): Từ khóa tìm kiếm.
- `lat` (float, optional): Vĩ độ của user.
- `lng` (float, optional): Kinh độ của user.
- `minPrice` (number, optional).
- `maxPrice` (number, optional).
- `minRating` (number, optional).
- `page`, `limit` (number).

**Response** `200`:
Danh sách `FoodItem` kèm thuộc tính `score`.
```json
{
  "success": true,
  "statusCode": 200,
  "data": [
    {
       "id": "...",
       "name": "Cơm Sườn",
       "score": 0.852
    }
  ],
  "meta": { "total": 1, "page": 1, "limit": 24, "totalPages": 1 }
}
```

### 📁 Recommendations API — `/recommendations`

#### `GET /catalog/recommendations/trending`
*Lấy danh sách các món ăn phổ biến nhất (dựa trên totalSold và rating).* (Hỗ trợ Cache 30 phút trên Gateway).

**Query Params:** `limit` (default: 8).

**Response** `200`: Danh sách `FoodItem`.

#### `GET /catalog/recommendations/nearby`
*Lấy danh sách nhà hàng gần vị trí của user nhất (sử dụng PostGIS ST_DWithin).*

**Query Params:**
- `lat`, `lng` (required): Tọa độ của user.
- `radius` (number, optional): Bán kính (m), mặc định 10000.
- `limit` (number, optional): Mặc định 10.

**Response** `200`: Danh sách `Restaurant` kèm thuộc tính `distance_meters`.

#### `GET /catalog/recommendations/similar-foods/:id`
*Gợi ý món ăn tương tự món ăn hiện tại dựa trên mức độ trùng lặp Tags.*

**Path Params:** `id` (FoodItem ID).
**Query Params:** `limit` (mặc định 6).

**Response** `200`: Danh sách `FoodItem`.
