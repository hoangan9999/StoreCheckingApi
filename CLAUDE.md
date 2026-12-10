# Migrate từ Supabase sang .NET — sổ theo dõi

Chuyển backend từ **Supabase** sang **.NET 9 + PostgreSQL tự dựng trên NAS**.

**Hai repo, phải có cả hai mới làm việc được:**

| | Đường dẫn cũ | Remote |
|---|---|---|
| Backend (repo này) | `D:\Dev\StoreCheckingApi\StoreCheckingApi` | `hoangan9999/StoreCheckingApi` |
| Angular | `D:\Dev\StoreChecking` | `hoangan9999/InventoryAndTrackingProfit` |

---

## ⚠️ CHỖ CHẠY ĐÃ ĐỔI — 2026-08-30

**Không còn chạy trên NAS.** Cụm này nay chạy trên **laptop cá nhân**
(`C:\Packing\StoreCheckingApi`, Docker Desktop).

Lý do: NAS là **DS124, 1GB RAM hàn chết**. Chạy PostgreSQL + API .NET + hai Tailscale +
watchtower + solar + nas-uploader trên đó đã kéo sập cả máy **ba lần trong một tiếng**.
Lần nặng nhất mất luôn giao diện DSM — ping vẫn thông mà không dịch vụ nào trả lời. Và
trước đó Container Manager còn tự dừng một đêm. Đây không phải chuyện chỉnh số cho khéo:
chỗ đó không đủ chỗ. NAS nay chỉ còn giữ `nas-uploader`.

`hoangancloud` trong tailnet **chính là con NAS đó** (đã đối chiếu: cùng trả về một nội
dung ở cổng 5000 qua cả LAN lẫn tailnet). Không có máy Linux nào khác luôn bật.

**Địa chỉ không đổi:** vẫn `storechecking.tail631d54.ts.net`, vì container Tailscale giữ
nguyên hostname `storechecking`, chỉ chạy ở máy khác. App trên Vercel không phải sửa gì.

### Dựng lại từ đầu trên một máy mới

1. Xoá node `storechecking` cũ trong Tailscale admin — không xoá thì node mới bị đặt tên
   `storechecking-1` và địa chỉ đổi.
2. Tạo auth key mới, chép `.env.example` thành `.env` rồi điền.
3. `.\tools\restore-and-start.ps1` — nạp `backup.sql` vào database RỖNG rồi dựng cả cụm.
   Phải rỗng vì `db/*.sql` chạy trước sẽ tạo sẵn bảng và `CREATE TABLE` trong dump sẽ đổ.
   **Không thể chép thẳng thư mục dữ liệu Postgres** giữa NAS (ARM64) và máy này (x86).

### Bảo đảm "máy bật thì backend chạy"

- Docker Desktop: `autoStart = true`, RAM cấp cho VM nâng 2GB → 6GB
  (`%APPDATA%\Docker\settings.json`).
- `tools/keep-backend-up.ps1 -Loop` canh mỗi 5 phút: Docker chết thì bật lại, container
  thiếu thì `docker compose up -d`. Chạy qua lối tắt trong thư mục Startup
  (`storechecking-backend.vbs`) — **tác vụ theo lịch của Windows cần quyền quản trị nên
  không dùng được**. Log ở `%LOCALAPPDATA%\storechecking-keepalive.log`.
- Cần thiết vì Docker Desktop đã tự tắt **ba lần** trong một buổi chiều. Riêng
  `restart: unless-stopped` không cứu được: Docker chết thì không còn ai bật lại.

---


## Ghi chú có thứ tự kéo thả — 2026-10-29

`db/017-note-position.sql` thêm cột `position` vào `notes`, và `PUT /api/notes/order`
nhận **danh sách id** (không nhận số thứ tự — hai bên khỏi phải thống nhất con số nghĩa
là gì), trả về cả danh sách mới.

⚠️ **ĐỔI Ý có chủ đích: sửa ghi chú không còn kéo nó lên đầu.** Danh sách trước xếp theo
`updated_at desc`; với danh sách người dùng tự sắp thì đó là thứ phá hỏng mọi công sắp
xếp. Test `Sua_xong_thi_nhay_len_dau_danh_sach` đã được thay bằng
`Sua_ghi_chu_thi_no_NAM_YEN_tai_cho` — **đổi test có chủ đích, không phải test hỏng.**

- `ReorderAsync` không đụng `UpdatedAt`: chuyển chỗ một ghi chú không phải là sửa nó.
- Id không được nhắc tới (máy khác vừa thêm) **xuống cuối chứ không mất**, giữ nguyên thứ
  tự tương đối với nhau.
- Ghi chú mới nhận `min(position) - 1` nên vẫn vào đầu danh sách.
- Lệnh `update` nạp thứ tự ban đầu trong file SQL có chốt
  `not exists (... position <> 0)`: chạy lại file lần nữa sẽ không đạp lên sắp xếp của
  người dùng. SchemaMigrator vốn chỉ chạy mỗi file một lần, nhưng một lệnh update không
  tự bảo vệ mình thì sớm muộn cũng có người chạy tay.

**Chạy test hợp đồng trên máy này được rồi** — ghi chú cũ trong `TestDatabase.cs` nói máy
dev không có Docker đã cũ (cụm đã chuyển về laptop 2026-08-30). Dựng một Postgres riêng
để khỏi đụng dữ liệu thật:

```
docker start sc-test-pg
TEST_POSTGRES="Host=localhost;Port=55990;Database=storechecking_test;Username=postgres;Password=postgres" dotnet test
```

## 📌 ĐANG Ở ĐÂU — cập nhật 2026-08-29

**Cuộc migrate đã XONG.** Backend, dữ liệu, Angular đều đã cắt sang; code Supabase cũ đã
gỡ. Không còn việc dở dang nào, chỉ còn mấy thứ dọn dẹp ở cuối mục này.

| Việc | Trạng thái |
|---|---|
| Deploy tự động (Actions → GHCR → watchtower) | ✅ một lệnh `.\tools\deploy.ps1` |
| Test hợp đồng | ✅ 123 test, chạy trên CI với Postgres thật |
| Cổng chặn: test đỏ thì không deploy | ✅ `build` job `needs: test` |
| Clean Architecture 4 project | ✅ `a83ee20` |
| Query filter tự động theo `IOwnedByUser` | ✅ + 2 test canh gác |
| Schema 22 bảng/view | ✅ `db/001`–`008`, API tự nạp lúc khởi động |
| Chuyển dữ liệu 17 bảng | ✅ 2026-08-29, ~474 dòng, khớp hai bên |
| BE: Lịch làm, Tiếng Anh, Ghi chú, Đóng gói, Chi tiêu, Kho hàng, Sao lưu | ✅ 56 endpoint |
| Angular trỏ sang API mới | ✅ `d76100e`, chủ repo đã test tay hết |
| Gỡ 57 hàm Supabase cũ | ✅ `supabase.service.ts` 851 → 262 dòng |

### Cái gì chạy ở đâu, sau khi xong

| Ở NAS (.NET + Postgres) | Ở lại Supabase |
|---|---|
| Lịch làm, Tiếng Anh, Ghi chú, Đóng gói, Chi tiêu, Kho hàng, Sao lưu | Đăng nhập (3 hàm), Marketing (17), Đơn hàng (3) |

Ba nhóm ở lại đều có lý do riêng, ghi ngay trên đầu class `SupabaseService` bên repo
Angular. Tóm tắt: Supabase vẫn là **nơi cấp danh tính** (API .NET xác thực chính token đó,
không có tài khoản riêng); Marketing có **cron Vercel 19:00** không ai đăng nhập; `/order`
là **trang công khai** khách quét QR, phải sống kể cả khi nhà mất điện.

### Phía Angular tổ chức thế nào

Mỗi module một service trong `src/app/core/`, tên `*-api.service.ts`, tất cả dùng chung
`api-client.service.ts` (token, timeout 30s, trạng thái kết nối, `CachedList`).

`work-calendar-api` · `english-api` · `notes-api` · `packing-api` · `expenses-api` ·
`inventory-api` · `backup-api`

Chữ ký hàm giữ y nguyên bản Supabase cũ, nên component chỉ đổi chỗ `inject`. Mỗi service
có lớp mapper riêng vì API trả **camelCase** còn model Angular dùng **snake_case**.

Một chỗ cố ý không dùng thứ tự của server: `getAllStock` sắp lại ở client bằng
`localeCompare`, vì API bật `InvariantGlobalization` nên không biết cách sắp chữ tiếng Việt.

### Đăng video lên Fanpage — 2026-08-31

Video dựng xong là tự đăng lên Fanpage. Caption = đúng kịch bản AI viết, cộng link đặt
hàng và một dòng mời inbox. **KHÔNG có giá** — một video khoe 10-15 chiếc xe khác nhau,
in một con số lên đó là sai với phần lớn số xe trong video.

File được đẩy thẳng dạng multipart lên `graph-video.facebook.com`, không đưa URL cho
Facebook tự tải. Địa chỉ công khai duy nhất của API này nằm sau Tailscale Funnel và đòi
token, mà Facebook thì không có cách nào gửi token đó.

Đăng hỏng **không** làm video thành hỏng: `status` vẫn `ready`, lý do nằm ở cột
`post_error` riêng, file vẫn tải về đăng tay được. Nút "Đăng Fanpage" trong tab Tiện ích
để đăng lại.

Khai `FB_PAGE_ID` và `FB_PAGE_ACCESS_TOKEN` trong `.env` (lấy đúng cặp đang dùng trên
Vercel). Bỏ trống thì bỏ qua phần đăng, không báo lỗi gì. `FB_AUTOPOST=false` để chỉ đăng
khi bấm nút.

### Bài đăng Fanpage tự sinh — 2026-09-01

Song song với video, cùng năm khung giờ (7h · 11h · 14h · 17h · 20h). Mỗi bài **một ảnh**
lấy từ kho, AI nhìn ảnh nhận ra xe gì rồi viết nội dung. Caption ghép thêm link đặt hàng
và dòng mời inbox, **không có giá** — giống video.

⚡ **Cả mẻ 5 bài viết trong MỘT lượt gọi Gemini**, rồi mỗi khung giờ đăng một bài. Đây là
điểm thiết kế quan trọng nhất: hạn mức bị chặn ở **số lượt gọi** (20/ngày), không phải
dung lượng. Gọi riêng từng bài sẽ tốn 5 lượt cho việc một lượt làm xong, và 5 lượt đó lấy
đi từ phần của tab tiếng Anh.

Phân bổ sau khi có bài viết: 5 video + **1 bài (cả mẻ)** + 1 cron 19:00 = 7, còn **13 cho
tiếng Anh** (trước là 14).

Ba công tắc độc lập trong `app_settings`: `video.enabled`, `post.enabled`,
`video.autoPost` (công tắc đăng dùng chung cho cả video lẫn bài).

**Tự đăng mặc định BẬT**, tắt bằng checkbox trong app (Tiện ích → Video tự động).

Công tắc nằm ở bảng `app_settings` (khoá `video.autoPost`), KHÔNG phải biến môi trường:
đổi bằng một cái tick, không phải sửa `.env` rồi dựng lại container. Chưa có dòng nào thì
coi như bật — người dùng muốn mặc định bật.

⚠️ Vẫn nên để mắt: 5 bài video/ngày lên cùng một Fanpage là dày, Facebook hạ tiếp cận của
page đăng kiểu đó. Thấy tiếp cận tụt thì bỏ tick rồi tự chọn 1-2 cái đáng đăng nhất.

⚠️ **Token trên Vercel KHÔNG lấy lại được.** 13 biến ở đó đều là type `Secret`; cả UI, CLI
lẫn API đều trả `[SENSITIVE]` — đã thử `vercel env pull --environment=production` và chính
Vercel báo *"13 Secret values cannot be pulled"*. Nên `.env` của repo này phải có bản token
RIÊNG, và lúc tạo phải lưu thêm một bản vào trình quản lý mật khẩu. Dùng **System User
token** (Business Settings → Users → System Users) vì loại đó không hết hạn.

### Sao lưu — kiểm chứng 2026-10-27

**Có HAI thứ cùng tên "backup", đừng lẫn:**

| | Là gì | Đủ không |
|---|---|---|
| `tools/backup-to-nas.ps1` | `pg_dump` toàn bộ database, chạy 1h sáng, đẩy lên NAS | **Đủ** |
| `GET /api/backup` | Kết xuất JSON theo người dùng, cho nút xuất dữ liệu trong app | Đủ, từ 2026-10-27 |

Bản đêm dùng `pg_dump` nên bảng mới **tự vào**, không ai phải nhớ cập nhật danh sách.
Kiểm chứng ngày 2026-10-27: tải bản `storechecking-2026-10-27.zip` từ NAS về, đếm dòng
từng bảng và so với `count(*)` trên database đang chạy — **22/22 bảng, số dòng khớp**.

⚠️ Khi kiểm tra kiểu này đừng dùng `n_live_tup` của `pg_stat_user_tables`: đó là con số
ước lượng và có thể lệch rất xa (`expenses` báo 51 trong khi thật là 311). Dùng `count(*)`.

**File media đi kèm từ 2026-10-27.** `pg_dump` sao lưu database chứ không sao lưu file,
mà `media_images` chỉ giữ TÊN file — ảnh thật nằm trong volume Docker trên laptop. Script
giờ đóng gói thêm `images` và `notes` rồi đẩy lên `media-backup/` trên NAS.

Thư mục `videos` **cố ý bỏ qua**: video tự sinh mỗi ngày và tự xoá sau 5 ngày, sao lưu nó
là tốn băng thông cho thứ hệ thống tự dựng lại được.

Có cơ chế chống gửi trùng: lấy vân tay thư mục (tên + kích thước + thời điểm sửa), không
đổi thì không gửi lại — nếu không, 39MB mỗi đêm sẽ thành hàng chục GB mỗi năm trên NAS.
Vân tay chỉ được ghi SAU khi gửi thành công.

**Chỗ lưu trên NAS:** `/volume1/PackingVideos/videos/db-backup/` và `.../media-backup/`.

### ↩️ Trừ tồn theo nhãn — VIẾT LẠI 2026-11-05: bỏ tự ghép, người quyết định

Bản ngày 2026-11-04 (`db/019`, `db/020`) tự suy ra nhãn nói tới mặt hàng nào rồi tự trừ.
**Giả định đó sai, và sai ở chỗ không sửa được bằng code:**

> Nhãn chỉ in **tên + số lượng**. Sản phẩm trong lô cũng chỉ có **tên + số lượng**.
> Hai đầu không có mã nào chung — không có gì để join. Mọi phép ghép đều là đoán.

Đoán sai thì trừ nhầm mặt hàng, **không kêu một tiếng nào**, chỉ lộ ra lúc kiểm kho lệch
— mà lúc đó không truy lại được đơn nào gây ra. Cùng đúng một kiểu hỏng với ba thứ ở mục
Chuyển dữ liệu.

**Nay: không có gì tự trừ.** Tải nhãn lên chỉ còn làm một việc là gắn nhãn vào video đơn
đóng (phần đó giữ nguyên). Trừ tồn là thao tác riêng:

| Ở đâu | Làm gì |
|---|---|
| Tab **Lô hàng** → nút **Trừ tồn** | Mở danh sách nhãn chưa xử lý, mới nhất trước |
| Mở một nhãn | Đọc `labels/<mã>.json` trên NAS, hiện từng dòng + ô chọn **sản phẩm trong lô** |
| Bấm **Trừ tồn** | Trừ đúng những dòng đã chọn, bỏ trống dòng nào thì không đụng dòng đó |
| Bấm **Bỏ qua** | Hàng không theo dõi tồn. Ghi nhận, không sinh dòng bán nào |
| Mục **Đã xử lý** | 7 ngày gần nhất, có nút **Hoàn lại** |

Bảng `label_deductions` đổi tên thành **`label_stock_actions`** và thêm cột `status`
(`deducted` / `skipped`). Đổi tên vì nó đổi nghĩa: một bảng tên "deductions" mà quá nửa
số dòng là "không trừ gì cả" chính là kiểu đặt tên đánh lừa người đọc sau. **Không có
hàng nào = chưa xử lý** — trạng thái thứ ba là sự vắng mặt, nên danh sách chờ không bao
giờ lệch với thực tế.

**`db/021` xoá hết dấu chốt hàng loạt của `db/020`.** `db/020` đánh dấu mọi đơn từng đóng
gói là xong, để bản TỰ trừ khỏi trừ đè lên số đã nhập tay. Lý lẽ đó chỉ đúng với một hệ
thống tự trừ; nay người dùng tự quyết định thì chốt sẵn hộ là lấy mất đúng cái quyền vừa
trao. Nhận diện chính xác dòng của `db/020` bằng `sale_group_id is null and units_total =
0` — ràng buộc cũ bảo đảm hai thứ đó luôn đi cùng nhau, nên dòng do app thật sự trừ không
bị đụng.

**Gợi ý vẫn còn, nhưng chỉ là gợi ý.** `label_item_aliases` nay được ghi như một *hệ quả*
của việc trừ, không còn màn hình riêng để sửa. Lần sau gặp đúng chữ đó thì ô chọn tự chọn
sẵn và nhân đúng hệ số (Combo 2 cái → 2). Vẫn phải bấm. Gợi ý sai thì lần trừ sau ghi đè,
không ai phải đi sửa tay. Nó giữ `kind_id` chứ không giữ `product_id`: lô hết hàng rồi bị
xoá, nhớ một sản phẩm là vài tuần sau trỏ vào chỗ trống.

**Hoàn lại giới hạn 7 ngày, và KHÔNG xoá dòng nào.** Bảng lịch sử lọc 7 ngày cho gọn mắt,
nhưng dòng cờ giữ vĩnh viễn — xoá đi là nhãn cũ ùa về danh sách chờ mỗi tuần. Một dòng
vài chục byte, vài trăm đơn một năm. Ngưỡng 7 ngày kiểm **ở server** theo đồng hồ server,
không để client tự tính: điện thoại lệch một giờ là nó mời hoàn lại rồi server từ chối.

**Vá luôn một lỗ hổng cũ:** `DeleteSaleAsync` và `DeleteSaleGroupAsync` trước đây xoá dòng
bán mà **không gỡ dấu đã trừ**. Hàng về kho, màn hình trừ tồn vẫn coi như xong, không gì
báo. `ILabelDeductionRepository.Remove` và `ListByGroupAsync` đã viết sẵn từ `db/019` cho
đúng việc này nhưng chưa chỗ nào gọi. Nay xoá bất kỳ dòng bán nào thuộc một nhóm do nhãn
sinh ra sẽ xoá cả nhóm và gỡ dấu — một quyết định không có phiên bản một nửa.

## Việc còn nợ

- [ ] **Đổi 4 thứ đã lộ trong lịch sử chat** — nên làm sớm:
      token GHCR (đang có quyền `repo` cho MỌI repo riêng tư, chỉ cần `read:packages`),
      mật khẩu database Supabase, mật khẩu Postgres trên NAS (`DB_PASSWORD` trong `.env`),
      và `TS_AUTHKEY`.
- [ ] **Xoá dữ liệu cũ trên Supabase** — vẫn còn nguyên, cố ý. Chỉ xoá khi đã yên tâm hẳn.
- [ ] **Code chết bên Angular**: `updateQueueItem`, `listPostTargets`, `setPosted` trong
      `supabase.service.ts` không còn ai gọi. Thuộc Marketing nên chưa gỡ.

### Chưa bao giờ kiểm chứng

Toàn bộ 123 test chạy trên CI với Postgres thật, nhưng **máy dev không có Postgres cũng
không có Docker** (máy công ty). Nên `dotnet test` ở máy sẽ báo **skip hết** — đó là bình
thường, không phải hỏng. Muốn chạy thật thì đặt biến `TEST_POSTGRES` trỏ tới một Postgres
bất kỳ.


### ✅ Chuyển dữ liệu — XONG 2026-08-29

Chép một lần cho cả 17 bảng (trừ `orders`, ở lại Supabase vĩnh viễn). Số dòng khớp hai
bên, tổng ~474 dòng. **Chủ repo đã ngừng dùng product từ 2026-08-29**, nên dữ liệu chép
sang là bản cuối — không còn chuyện hai bên lệch nhau, không phải chép lại.

Dữ liệu trên Supabase **chưa xoá**, cứ để tới khi app chạy ổn một thời gian.

**Cách đã dùng** — SSH vào NAS, script `tools/migrate-all-from-supabase.sh`. Bốn thứ vướng
dọc đường, ghi lại vì cái nào cũng sẽ gặp lại:

1. **Supabase chạy PostgreSQL 17.6, container NAS là 16.** `pg_dump` từ chối dump server
   mới hơn chính nó. `psql` thì không kén, nên phần đếm vẫn chạy — chỉ dump chết. Cách gỡ:
   chạy `pg_dump` trong ảnh `postgres:17-alpine` tạm thời, rồi đổ vào psql của container 16.
2. **`SET transaction_timeout` mới có từ PG17**, bản 16 không hiểu, nên phần mở đầu bản dump
   làm `ON_ERROR_STOP` huỷ cả lượt. Cắt đúng dòng đó bằng `sed` là xong.
3. **Thiếu `set -o pipefail` thì script báo OK dối.** Trạng thái của `pg_dump | psql` lấy
   theo psql, mà psql nhận đầu vào rỗng vẫn thành công — 15 bảng báo `OK ... -> 0 dòng`
   trong khi không chép được gì. Chỉ có bước đối chiếu số dòng ở cuối cứu được.
4. **Không nối được Supabase bằng direct connection** (IPv6-only). Phải dùng Session pooler
   `aws-0-ap-southeast-2` — xem mục Quy ước.

**Bài học lớn nhất: dựng lại schema từ `supabase/*.sql` là chép tay, và chép tay thì sót.**
`db/007` thiếu bốn thứ trong `migration-shipping-damage.sql`, đã bù bằng `db/008`:

| Sót gì | Lộ ra thế nào |
|---|---|
| `sales.shipping_fee` | chép dữ liệu gãy — to tiếng, dễ thấy |
| Trigger `check_damage()` | **im lặng** — ghi hàng hư vượt tồn mà DB không chặn |
| View `revenue` không trừ phí ship | **im lặng** — doanh thu bị thổi phồng ở mọi báo cáo |
| View thiếu `damaged_qty` | **im lặng** — hàng đã hỏng vẫn tính là còn trên kệ |

Ba cái im lặng nguy hiểm hơn cái làm gãy. Chúng chỉ lộ ra vì phải đọc lại cả file khi đi
tìm cột thứ nhất. **Trước khi viết Domain/Application cho một module, đọc lại TOÀN BỘ file
`supabase/migration-*.sql` liên quan** — đừng chỉ grep `create table`.

**Sửa file schema đã áp dụng thì API không khởi động được.** `SchemaMigrator` ghi checksum
từng file; đổi nội dung file đã chạy là nó từ chối chạy. Sự thật mới luôn đi vào file mới.

### ✅ Sự cố API 502 — đã tìm ra nguyên nhân, 2026-08-27

NAS mất điện đột ngột. Sau đó API trả 502 suốt nhiều giờ trong khi Container Manager báo
mọi container đều "Up".

**Nguyên nhân:** PostgreSQL cần thời gian phục hồi sau lần tắt không sạch, và API khởi
động đúng vào cửa sổ đó. `SchemaMigrator` mở kết nối, thất bại, **ném lỗi** — mà nó chạy
*trước* `app.Run()`, nên Kestrel không bao giờ nghe cổng. Tiến trình chết, container chết,
Docker restart lại rơi vào đúng tình huống cũ.

**Cách gỡ đã dùng, ghi lại vì rất hiệu quả:**

1. Phân biệt tầng hỏng bằng dạng lỗi HTTPS:
   - TLS hỏng hẳn (`curl` lỗi 35, `time_appconnect=0`) → Tailscale
   - **502 kèm chứng chỉ hợp lệ** → Tailscale tốt, backend không trả lời
2. Gọi API từ container khác trên cùng mạng compose, để loại trừ chuyện mạng docker.
   Trong `storechecking-db` (alpine có busybox wget, chú ý `-T` chứ không phải `--timeout`):
   `wget -O- -T 10 http://api:8080/health`
   → `Connecting to api:8080 (172.20.0.4:8080)` rồi `Connection refused` = DNS và mạng đều
   tốt, chỉ là **không có gì nghe cổng 8080**. Loại hẳn giả thuyết lệch mạng.
3. Chạy tay một tiến trình thứ hai trong container `storechecking-api` để thấy log khởi
   động — Container Manager không hiện log, và tab Log hay báo "No logs available":
   `dotnet StoreChecking.Api.dll`
   Terminal của Container Manager **không cuộn được**, nên cắt đầu ra:
   `sh -c "dotnet StoreChecking.Api.dll 2>&1 | head -25"`
4. Đọc thứ tự hàm trong stack trace để biết lỗi ở đâu. Chết trong
   `PostgresDatabaseInfo.LoadPostgresInfo` là **sau khi xác thực đã xong** — nên mật khẩu
   không sai, database mới là thứ chưa phục vụ được.

**Đã sửa hai lỗi thật:**

- `pg_advisory_lock` chờ vô hạn → đổi sang `pg_try_advisory_lock`, chờ tối đa 60 giây.
- Không thử lại khi database chưa sẵn sàng → nay thử lại tối đa 120 giây, có log mỗi lần.
  `depends_on: service_healthy` của compose không đủ: nó chỉ có tác dụng khi compose dựng
  cả stack, và `pg_isready` xanh trước khi Postgres đủ khoẻ để trả lời truy vấn kiểu dữ
  liệu mà Npgsql chạy ở kết nối đầu tiên.

**Kết quả đo được:** `{"ok":true,"db":true,"version":"2f53f8e"}`, và
`Schema: 0 file mới nạp, 7 file tổng cộng` — **toàn bộ 22 bảng/view đã có trên NAS.**

**Hai việc vô ích, đừng lặp lại:**

- `http://192.168.1.76:8140/health` chỉ có nghĩa khi máy ở **cùng mạng nhà**. Vào DSM qua
  QuickConnect vẫn là ở ngoài mạng.
- `SchemaMigrator` không sai ở phần chạy SQL: log CI của `1909a50` cho thấy nó nạp trót
  lọt cả 7 file, kể cả `007-inventory.sql` với hàm plpgsql dấu `$$`, rồi 44 test xanh.

### Vòng lặp mỗi module — giữ lại làm mẫu

Cả sáu module đã đi qua đúng vòng này. Ghi lại vì nếu sau này thêm module mới thì làm y vậy:

1. **Đọc TRỌN file `supabase/migration-*.sql` liên quan**, không grep `create table` rồi
   thôi. Đây là bài học đắt nhất của cả cuộc migrate — xem mục Chuyển dữ liệu.
2. Đọc trọn phần hàm tương ứng trong `supabase.service.ts` **và** cách component gọi nó.
   Hàm nào không còn ai gọi thì đừng viết endpoint cho nó.
3. Schema: file mới `db/00N-*.sql`, **không sửa file đã áp dụng**.
4. Domain → Application → Infrastructure → Api, theo bảng phân tầng ở mục Kiến trúc.
5. Test hợp đồng cho từng endpoint + test cách ly hai user cho **từng bảng và từng view**.
6. Deploy `.\tools\deploy.ps1` — schema đi theo code, tự nạp.
7. Angular: thêm `*-api.service.ts` mới, giữ nguyên chữ ký hàm cũ, đổi chỗ `inject` ở
   component. Chỉ gỡ bản Supabase sau khi đã dùng thật một thời gian.

### 🔒 Marketing — QUYẾT ĐỊNH 2026-08-29: ở lại Supabase, KHÔNG chuyển

Cùng lý do với `orders`: có một tiến trình máy-gọi-máy phụ thuộc vào nó.

`vercel.json` khai `crons: [{ path: "/api/cron-post", schedule: "0 12 * * *" }]` — 12:00
UTC, tức **19:00 giờ Việt Nam mỗi ngày**. `api/cron-post.js` lấy món cũ nhất trong
`post_queue`, cho AI viết caption rồi đăng lên Fanpage, đọc/ghi bằng
`SUPABASE_SERVICE_ROLE_KEY`. Nút "Đăng ngay" trong app gọi chính endpoint đó.

Chuyển `post_queue` sang NAS thì cron gãy vào 19:00 hôm sau, vì API .NET chỉ nhận JWT
người dùng còn cron không có ai đăng nhập. Ba hướng đã cân nhắc — API key tĩnh cho máy,
cho cron tự đăng nhập bằng tài khoản dịch vụ, hoặc để bảng lại — và chọn hướng cuối:
**không chuyển gì trong module Marketing.**

Một nhận định trong code nay đã CŨ, đừng tin lại: `marketing.component.ts` ghi *"cron chạy
trên Vercel không vào được NAS sau Tailscale"*. Đúng lúc viết, sai từ khi bật Funnel —
`storechecking.tail631d54.ts.net` nay là địa chỉ công khai có chứng chỉ thật. Nếu sau này
đổi ý thì rào cản còn lại chỉ là xác thực, không phải đường mạng.

### ✅ Nghiệp vụ nằm trong database — đã bê sang, giữ cả hai lớp

Hai trigger plpgsql chặn tồn kho âm, nay chạy trên NAS y như trên Supabase:

- `check_stock()` trên `sales` — không cho bán vượt `nhập − đã bán − đã hỏng`
- `check_damage()` trên `product_damages` — không cho ghi hư vượt tồn khả dụng

Tầng Application kiểm **trước** để câu báo lỗi đọc được và có tên sản phẩm; trigger vẫn giữ
làm chốt cuối cho trường hợp hai đơn cùng mua nốt món cuối, cả hai đều qua được vòng kiểm.
`UnitOfWork` bắt `PostgresException` mã `P0001` rồi đổi thành `ValidationException`, nên lỗi
trigger cũng ra 400 kèm nguyên câu tiếng Việt của nó chứ không phải 500 kèm stack trace.

---

## Quy ước

- **Comment trong code viết bằng TIẾNG ANH.** Áp dụng cho `.cs`, `.sql`, `Dockerfile`,
  `docker-compose.yml`. Chuỗi hiển thị cho người dùng (nhãn Swagger, thông báo lỗi khởi
  động) thì vẫn tiếng Việt.
- Tài liệu (`README.md`, file này) và commit message: tiếng Việt.
- **Entity mới thì cho implement `IOwnedByUser`** — thế là đủ. `AppDbContext` duyệt model
  và tự gắn `e => e.UserId == CurrentUserId` cho mọi entity mang interface đó. Đây là thứ
  thay cho RLS của Supabase. Không còn dòng `HasQueryFilter` nào phải nhớ, nên cũng không
  còn dòng nào để quên; hai test canh gác bắt trường hợp entity không implement interface.
- **Repository không bao giờ gọi `IgnoreQueryFilters()`.** Đó là cách duy nhất phá được
  lớp bảo vệ trên. Nó không xuất hiện ở đâu trong `Infrastructure/Persistence/Repositories`.
- `user_id` **luôn** lấy từ claim `sub` của token. Không bao giờ nhận từ body hay query.
- Tắt tiến trình API trước khi build bằng Visual Studio, không thì nó khoá file `.exe`.
- **Không đụng `.RootElement` bên trong câu LINQ.** Cột `jsonb` ánh xạ sang `JsonDocument`;
  viết `x.Data.RootElement` trong `Select(...)` làm EF đòi đọc cột thành `JsonElement?` rồi
  ngã ngay lúc dựng truy vấn: *"No coercion operator is defined between types 'JsonDocument'
  and 'JsonElement?'"*. Cách đúng: chiếu cột ra trước (`.Select(x => new { x.Id, x.Data })`)
  rồi lấy `RootElement` trong bộ nhớ. Dựng object thường (ngoài LINQ) thì vẫn dùng được.
- **`bin/` và `obj/` trong `.dockerignore` PHẢI viết `**/bin/`.** Không có `**/` thì chỉ
  khớp thư mục ở gốc, `src/*/obj` vẫn lọt vào build context — mang theo
  `project.assets.json` trỏ đường dẫn Visual Studio, và ảnh build đổ với *"Unable to find
  fallback package folder 'C:\Program Files (x86)\...'"*. CI không bao giờ dính vì máy CI
  không có `obj` sẵn; chỉ máy đã build tại chỗ mới gặp — tức đúng máy nay là chỗ chạy chính.
- ~~**Thư mục bind mount phải có sẵn trên NAS.**~~ Không còn áp dụng: `pgdata` và `ts-state`
  đã chuyển sang named volume. Bind mount là thứ Postgres không chịu được trên Windows.
  Ghi chú cũ: Container Manager của Synology không tự
  tạo như Docker trên Linux — thiếu là container chết với `Bind mount failed`. Thư mục dữ
  liệu nào cũng phải ship kèm một file `.gitkeep`.
- **KHÔNG build .NET trên NAS.** Đã bỏ hẳn — xem mục Deploy. Đo thật: lúc đang build,
  `nas-uploader` trả trang mất 2-6 giây; build xong còn 0.2-1.2 giây — chậm gấp ~10 lần.
  Ảnh hưởng tới cả upload video từ điện thoại. Các container chạy nền (Postgres, .NET,
  Tailscale) thì KHÔNG phải vấn đề. Muốn dứt điểm thì build image ở máy rồi đẩy sang.
- **Container Manager: Stop KHÔNG xoá container.** Muốn xoá image phải xoá container
  trước (tab Container → Delete), nếu không sẽ báo "currently used by".
- **Tailscale phải bật `AllowFunnel`.** Không bật thì tên miền `.ts.net` chỉ phân giải
  trong tailnet ra IP nội bộ `100.x`, và trình duyệt CẤM trang HTTPS công khai (app trên
  Vercel) gọi vào mạng nội bộ — request bị chặn trước khi kịp gửi đi, báo
  `ERR_BLOCKED_BY_CLIENT`. Đây chính là lý do `nas-uploader` chạy được suốt (nó bật Funnel)
  còn `storechecking` thì không. Cách phân biệt: `dns.google/resolve?name=<host>&type=A`
  có trả IP công khai hay không.
- **NAS chạy ARM64, không phải x86.** Nó đòi registry đúng `linux/arm64/v8`; ảnh chỉ có
  amd64 sẽ chết với `no matching manifest for linux/arm64/v8`. Trước đây không lộ ra vì
  NAS **tự build** — build tại chỗ thì luôn ra đúng kiến trúc của chính nó. Bỏ build trên
  NAS là mất tấm lưới đó, nên `Dockerfile` phải biên dịch chéo và workflow phải build cả
  `linux/amd64,linux/arm64`.
- **Nối tới Supabase phải qua Session pooler, không phải direct connection.**
  `db.<ref>.supabase.co` nay chỉ phân giải ra IPv6, mà container trên NAS không có IPv6 —
  `psql` báo `Address not available`, nghe như server chết chứ không như lỗi địa chỉ. Lấy
  chuỗi ở khối **Session pooler** trong hộp Connect: host `aws-0-<vùng>.pooler.supabase.com`
  cổng 5432, và user mang theo mã project (`postgres.<ref>`, không phải `postgres` trơn).
  Transaction pooler ở cổng 6543 thì không phục vụ được `pg_dump`.
- **Ô Search của Container Manager không tìm được ảnh trên GHCR** — nó báo *"Unable to
  connect to the registry"*, nghe như lỗi mạng nhưng không phải: GHCR không mở API tìm
  kiếm. Không cần Search, vì tên ảnh đã ghi đủ trong `docker-compose.yml`; cứ Build là
  Docker kéo thẳng theo tên.
- **Đặt tên trên NAS:** mỗi app một thư mục trong `/volume1/docker/` đặt theo tên app
  (`solar`, `nas-uploader`, `storechecking`), và container đặt tiền tố theo tên app
  (`solar-web`, `storechecking-api`). Tên trống trơn kiểu `api` sẽ đụng ngay khi có app
  thứ hai.

---

## Kiến trúc — Clean Architecture, 4 project

✅ **Xong 2026-08-27, commit `a83ee20`.** 33/33 test hợp đồng xanh mà **không sửa một dòng
test nào** — hợp đồng HTTP với app Angular còn nguyên vẹn qua cả cuộc viết lại. Đã deploy,
NAS đang chạy bản này.

Tái cấu trúc ngày 2026-08-27, **trước** khi chuyển 17 bảng còn lại. Lý do làm bây giờ:
rót 79 hàm vào một project phẳng rồi mới tách thì đắt gấp nhiều lần.

```
StoreChecking.Domain          thực thể, không phụ thuộc gì
      ↑
StoreChecking.Application     service, DTO, interface (repository, UoW, ICurrentUser)
      ↑
StoreChecking.Infrastructure  AppDbContext, cấu hình EF, repository, UnitOfWork
      ↑
StoreChecking.Api             Controller, Program.cs, đọc token
```

Mũi tên là chiều **phụ thuộc**, đọc từ dưới lên. `Domain` không biết ai; `Application`
chỉ biết `Domain`; `Api` không hề tham chiếu EF Core.

| Tầng | Chứa gì | KHÔNG được có gì |
|---|---|---|
| Domain | `WorkDay`, `EnglishWord`… và `IOwnedByUser` | mọi thư viện ngoài BCL |
| Application | `EnglishService`, DTO, `IEnglishWordRepository`, `IUnitOfWork` | EF Core, ASP.NET |
| Infrastructure | `AppDbContext`, `*Configuration`, `*Repository`, `DependencyInjection` | HttpContext |
| Api | Controller, `HttpCurrentUser`, cấu hình JWT/CORS/Swagger | truy vấn EF |

### Thêm một module mới cần đụng đâu

1. `Domain/Entities/` — thực thể, cho implement `IOwnedByUser`.
2. `Application/<Module>/` — DTO + service, và interface repository ở `Abstractions/`.
3. `Infrastructure/Persistence/Configurations/` — ánh xạ cột (tên cột viết tay, phải khớp
   `db/*.sql`); `Repositories/` — cài đặt.
4. `Infrastructure/DependencyInjection.cs` — đăng ký repository và service.
5. `Api/Controllers/` — controller mỏng, chỉ kiểm tra hình dạng request rồi gọi service.
6. `tests/` — test hợp đồng cho từng endpoint + test cách ly hai user cho từng bảng.

### Vài lựa chọn có chủ ý

- **Application Service thuần, không CQRS/MediatR.** 12 endpoint hiện tại và ~79 hàm sắp
  tới đều là CRUD; một Command + một Handler cho mỗi cái là ~160 file để không đổi lấy
  điều gì. Nếu sau này có use case thật sự phức tạp thì thêm riêng cho nó.
- **Repository trả về entity đã nạp, không trả `IQueryable`.** Trả `IQueryable` thì tầng
  Application vẫn viết truy vấn EF, chỉ là qua một cái tên khác. Kèm lợi ích: không thể
  vấp lại lỗi `.RootElement` trong LINQ, vì không còn projection nào ở tầng trên.
- **Repository không lưu, `IUnitOfWork` mới lưu.** Nhờ vậy một use case đổi nhiều thứ thì
  chúng cùng vào hoặc cùng không vào.
- **`ValidationException` cho input sai, `null`/`false` cho không tìm thấy.** Middleware
  ở `Program.cs` đổi exception thành `400 { error }`; controller đổi `null` thành 404.
  Service nhờ đó không cần biết gì về HTTP.
- **`/health` đi qua `IDatabaseHealth`** chứ không cầm thẳng `AppDbContext`, để project
  `Api` không phải tham chiếu EF Core.

---

## Nguyên tắc chuyển

1. **Từng tính năng một.** Không viết lại 81 hàm cùng lúc.
2. **Chạy song song.** Tính năng nào chưa chuyển thì vẫn dùng Supabase như cũ.
3. **Nhỏ và ít giá trị trước.** Dữ liệu kho hàng và chi tiêu chuyển sau cùng.
4. **Xong hẳn rồi mới sang cái tiếp.** Xong = đã deploy, Angular đã trỏ sang, dữ liệu cũ
   đã chuyển, và bỏ được lời gọi Supabase của tính năng đó.

## Chuyển dữ liệu

Hai bên đều là PostgreSQL nên `pg_dump` sang thẳng được.

**Chuyển đúng lúc CẮT SANG, không chuyển trước.** Chuyển sớm thì Supabase vẫn nhận ghi
mới, hai bên lệch nhau, và tới lúc cắt phải làm lại từ đầu.

- Chỉ dump **dữ liệu** (`--data-only`), KHÔNG dump schema — schema bên NAS đã bỏ
  `auth.uid()` và RLS nên dump nguyên sẽ lỗi vì tham chiếu `auth.users`.
- `user_id` khớp sẵn giữa hai bên vì API .NET dùng lại chính JWT của Supabase, claim `sub`
  là cùng một UUID. Không phải ánh xạ lại gì.
- View và trigger không có dữ liệu để chuyển — phải viết lại trong `db/*.sql`.
- Ảnh trên Supabase Storage KHÔNG nằm trong Postgres, phải tải riêng.

---

## Giai đoạn 0 — Nền tảng ✅ DONE

- [x] Repo riêng, tách khỏi app Angular
- [x] .NET 9 Minimal API + EF Core + Npgsql
- [x] Xác thực bằng chính JWT của Supabase (JWKS ES256) — không làm đăng nhập thứ hai
- [x] Global query filter thay cho RLS
- [x] `docker-compose.yml` cho NAS (Postgres + API, cổng 8140)
- [x] Swagger có nút Authorize để test tay
- [x] Chặn lỗi cấu hình ngay lúc khởi động
- [x] Đẩy lên GitHub

**Đã kiểm chứng:** 20/20 test chạy thật với Postgres 16 — EF ánh xạ đúng, `DateOnly`
không lệch múi giờ +07, và cách ly dữ liệu hoạt động (user B không đọc được dòng của A
kể cả khi biết Id).

---

## Giai đoạn 1 — Lịch làm ✅ XONG

Hai bảng: `work_days`, `work_month_notes`. 6 endpoint, `db/001-work-calendar.sql`.

Từng có lúc quyết định "ở lại Supabase" (2026-08-25) rồi bị đảo lại; nay Angular đã trỏ
sang qua `work-calendar-api.service.ts`.

**Lưu ý còn nguyên giá trị:** hành vi "ô không ghi chú và không màu thì XOÁ dòng" là hành
vi phá dữ liệu. Có test hợp đồng ghim nó ở cả hai chiều — xoá đúng lúc cần xoá, và KHÔNG
lưu dòng rỗng.

---

## Giai đoạn 2 — Tiếng Anh ✅ XONG

Hai bảng: `english_words`, `speaking_saved`. 6 endpoint, `db/002-english.sql`.

Module đầu tiên chạy hết vòng, và để lại hai bài học vẫn còn dùng:

- **Lỗi 500 ở `GET /words` sống suốt đời endpoint đó** vì `x.Data.RootElement` nằm trong
  câu LINQ — xem mục Quy ước. Nay có test ghim.
- **Phân trang phải có khoá phụ.** `created_at` một mình không đủ: các dòng ghi trong cùng
  transaction trùng nhau đúng từng micro giây, và hoà nhau thì thứ tự không xác định, làm
  trang 2 lặp lại dòng của trang 1. Thêm `Id` là hết.

Phần **sinh câu bằng AI** (`/api/english`, `/api/speaking`) **giữ trên Vercel** — không đụng
database, `GEMINI_API_KEY` đã ở đó.

**URL API:** `https://storechecking.tail631d54.ts.net`, có Funnel nên gọi được từ mạng bất
kỳ. Chứng chỉ Let's Encrypt thật.

---

## Deploy — GitHub build, NAS tự cập nhật

✅ **Chạy thật từ 2026-08-27.** NAS đã bỏ ảnh tự build, nay chạy ảnh kéo từ GHCR. Đã đi
trọn một vòng không đụng tay vào NAS: commit `ced840e` → Actions build → watchtower kéo →
`XONG. NAS đang chạy bản ced840e, database nối được: True`.

Trong vòng đó script báo "máy chủ chưa trả lời" 16 lần liền. **API không hề chết** — đo
lại mới ra: `curl` mở kết nối mới mỗi lần dò, và **bắt tay TLS qua Funnel mất 0,9 đến hơn
20 giây**, vượt ngưỡng chờ 20 giây cũ. Tách theo giai đoạn: DNS 8ms, TCP 0,11s, **TLS
0,9-8,1s**, bản thân API chỉ 0,3-0,4s. Đã nâng ngưỡng trong `deploy.ps1` lên 45 giây.

**App Angular không dính chuyện này**: trình duyệt giữ kết nối, chỉ lời gọi đầu tiên trả
giá bắt tay, các lời gọi sau ~0,3s. Đo bằng cách tái dùng kết nối: 1,44s cho lần đầu rồi
0,30 / 0,36 / 0,30 / 0,39s.

**Không máy nào ở nhà build .NET nữa.**

- NAS không build: ăn CPU 5-15 phút và kéo mọi thứ khác ì theo, kể cả upload video từ
  điện thoại.
- PC cũng không build: đây là **máy công ty**, mà Docker Desktop trên máy công ty là bản
  có phí. Nên PC không cần cài Docker gì hết.

Nay **GitHub Actions build**, GHCR giữ ảnh, watchtower trên NAS tự kéo về rồi khởi động
lại API. Workflow: `.github/workflows/build-and-push.yml`, chạy mỗi lần push lên `master`.

Deploy = một lệnh trên PC:

```
.\tools\deploy.ps1
```

Phải chạy trong **PowerShell**. Gõ dòng đó ở Command Prompt thì cmd không chạy `.ps1`,
nó đưa cho chương trình liên kết với đuôi file rồi trả lại dấu nhắc — **không báo lỗi
gì cả**, trông y như đã chạy xong. Lỡ đang ở cmd thì: `powershell -File .\tools\deploy.ps1`.

Script đẩy commit lên GitHub (đó là thứ khởi động build), rồi **chờ tới khi `/health`
trên NAS báo đúng mã commit vừa đẩy** mới báo xong. "Đã deploy" là thứ đo được chứ không
phải hy vọng.

**Hệ quả của việc bỏ build ở PC: không deploy được thứ chưa commit.** GitHub chỉ build
được cái đã đẩy lên, nên script từ chối chạy khi cây làm việc còn bẩn. Không còn bản
`-dirty` như trước.

Mã commit rút gọn **cố định 7 ký tự** ở cả hai đầu (`${GITHUB_SHA:0:7}` trong workflow,
`git rev-parse --short=7` trong script). Độ dài mặc định của `--short` tăng dần theo kích
thước repo — để mặc thì một ngày nào đó hai bên lệch nhau và script chờ mãi một phiên bản
không bao giờ tồn tại.

### Cài một lần

1. **GitHub** — vào tab Actions của repo, bật Actions nếu bị tắt. Không cần tạo secret
   nào: workflow đẩy ảnh bằng `GITHUB_TOKEN` sẵn có.
2. **PC** — `git push`, hoặc `.\tools\deploy.ps1 -NoWait`. Xem build chạy ở tab Actions.
   Xong thì ảnh nằm ở https://github.com/hoangan9999?tab=packages (riêng tư).
3. **PC** — tạo GitHub token (Settings → Developer settings → Personal access tokens →
   Tokens (classic)) chỉ cần quyền **`read:packages`** — token này để NAS *kéo* ảnh, không
   cần quyền ghi.
4. **NAS** — tạo `/volume1/docker/storechecking/watchtower/config.json` theo mẫu
   `watchtower/config.example.json`. Chuỗi `auth` là base64 của `tênGitHub:token`, sinh
   trên PC bằng:
   `[Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("hoangan9999:TOKEN"))`
   File này chứa token thật — `.gitignore` đã chặn, đừng bao giờ commit.
   Phải tạo TRƯỚC khi chạy project: thiếu file thì Docker tự tạo một thư mục cùng tên và
   watchtower lặng lẽ không đăng nhập được.
5. **NAS** — đưa ảnh về máy lần đầu (watchtower chỉ cập nhật container đã có, không tạo
   mới): Container Manager → Registry → Settings → thêm `https://ghcr.io`, đăng nhập bằng
   token ở bước 3.
   Không có Docker trên PC nên **không còn đường `docker save` + copy file tar**. Nếu
   Container Manager không kéo nổi ảnh riêng tư thì bật SSH trên NAS rồi làm thẳng ở đó:
   ```
   sudo docker login ghcr.io -u hoangan9999
   sudo docker pull ghcr.io/hoangan9999/storechecking-api:latest
   ```
6. **NAS** — copy `docker-compose.yml` mới lên, tạo sẵn thư mục `watchtower/`,
   Project → Build. Container `storechecking-api` cũ phải **xoá** ở tab Container (Stop
   không xoá) thì mới bỏ được ảnh NAS tự build trước đây.

Xong bước 6 là hết đụng vào NAS. Từ đó: sửa code → commit → `.\tools\deploy.ps1` → xong.

Kiểm chứng: `curl https://storechecking.tail631d54.ts.net/health` phải có trường
`version` đúng bằng mã commit. Còn trả `{"ok":true,"db":true}` trống trơn nghĩa là NAS
vẫn chạy ảnh cũ nó tự build.

### Quay lại bản cũ

Mỗi lần build để lại một nhãn theo mã commit. Không có Docker ở PC nên lùi bản làm trên
GitHub: tab **Actions** → chọn lần chạy của commit muốn quay lại → **Re-run all jobs**.
Nó build lại đúng commit đó và gắn `latest`, watchtower kéo về trong một phút.

Muốn lùi hẳn cả lịch sử thì `git revert` rồi `.\tools\deploy.ps1` như bình thường.

### Thư mục trên NAS cần gì

Chỉ còn `docker-compose.yml`, `.env`, `db/`, `pgdata/`, `ts-config/`, `ts-state/`,
`watchtower/`. **`src/` và `Dockerfile` không còn cần trên NAS** vì NAS không build nữa.

---

## ↩️ ĐẢO CHIỀU 2026-08-27: chuyển TẤT CẢ sang .NET, trừ đơn hàng

Quyết định ngày 2026-08-25 (giữ mọi thứ ở Supabase) **đã bị thay thế**. Nay: kho hàng,
chi tiêu, marketing, video, ghi chú — **tất cả chuyển sang .NET trên NAS**. Chỉ `orders`
ở lại Supabase.

Lý do đổi ý: muốn gom về một nơi để **dễ bảo trì lâu dài**, chứ không phải vì Supabase
có vấn đề gì. Đó cũng là lý do làm Clean Architecture — với ~81 hàm thì kiến trúc trả
giá xứng đáng; với 12 endpoint như trước thì không.

### Lý do cũ nào đã được xử lý

- **Trang `/order` công khai** — xử lý bằng cách để `orders` ở lại Supabase. Khách quét QR
  vẫn dùng được, không phụ thuộc mạng nhà.
- **Mất RLS** — đang được thay bằng bộ test hợp đồng: mỗi bảng có test chứng minh user B
  không đọc/sửa/xoá được dòng của A, kể cả khi biết Id. Cộng thêm một test quét toàn bộ
  entity trong `AppDbContext` và **đỏ nếu có bảng nào thiếu `HasQueryFilter`** — biến quy
  ước phải-nhớ thành thứ máy tự bắt.

### Lý do cũ vẫn còn nguyên, chấp nhận đánh đổi

- **Nhà thành điểm chết duy nhất.** *Mất điện thì không lo* — có pin lưu trữ của hệ solar,
  NAS tự chạy lại sau ít phút. Còn lại vẫn đúng: đứt cáp/mất Internet, hỏng ổ cứng, hoặc
  Tailscale trục trặc là mất tất cả trừ trang đặt hàng. Đã biết và chấp nhận.
- **Viết lại 79 hàm không mang lại tính năng mới nào.** Giá trị nằm ở chỗ dễ bảo trì về
  sau, không nằm ở thứ người dùng nhìn thấy.

### Vẫn giữ

- `orders` **ở lại Supabase vĩnh viễn** — không bàn lại.
- Phần sinh câu bằng AI (`/api/english`, `/api/speaking`) **giữ trên Vercel** — không đụng
  database, `GEMINI_API_KEY` đã ở đó.
- Solar, video, file lớn vẫn ở NAS như cũ.

---

## Bản đồ migrate — 22 bảng/view, 79 hàm

Khảo sát ngày 2026-08-27 từ `D:\Dev\StoreChecking` (repo Angular, remote
`InventoryAndTrackingProfit`). Nguồn: `src/app/core/supabase.service.ts` (851 dòng) và
`supabase/*.sql`.

| Module | Bảng / view | Số hàm | Trạng thái |
|---|---|---|---|
| Lịch làm | `work_days`, `work_month_notes` | 5 | ✅ xong |
| Tiếng Anh | `english_words`, `speaking_saved` | 6 | ✅ xong |
| Ghi chú | `notes` | 4 | ✅ xong |
| Đóng gói | `packing_videos` | 7 | ✅ xong (2 hàm chết không port) |
| Chi tiêu | `expense_categories`, `expenses`, `monthly_income`, `v_expense_month_total`, `v_expense_month_category` | 11 | ✅ xong |
| Marketing | `marketing_groups`, `marketing_posts`, `marketing_post_targets`, `post_queue` | 16 | 🔒 **ở lại Supabase** — cron Vercel phụ thuộc |
| Kho hàng | `batches`, `products`, `sales`, `product_damages`, `product_stock`, `batch_summary` | 20 | ✅ xong |
| Đơn hàng | `orders` | 3 | 🔒 **ở lại Supabase vĩnh viễn** |

Thứ tự đã đi: **Ghi chú → Đóng gói → Chi tiêu → Kho hàng.** Nhỏ và ít giá trị trước, Kho
hàng sau cùng vì dữ liệu quý nhất và nhiều thứ khó nhất. Marketing bị bỏ ra giữa chừng khi
phát hiện cron Vercel phụ thuộc vào `post_queue`.

Thêm một endpoint không có trong bản đồ ban đầu: **`GET /api/backup`**, thay
`dumpAllData()`. Nó đọc 8 bảng bằng `row_to_json` và là **chỗ duy nhất trong repo viết SQL
tay, không đi qua owner filter của EF** — lý do và cách canh ghi ngay trong
`BackupRepository`.

### Ba thứ KHÔNG chỉ là "viết lại hàm"

**1. Trigger `check_stock()` là nghiệp vụ nằm trong database.** Nó chặn bán vượt tồn:
`còn lại = nhập − đã bán − đã hỏng`. Trên Supabase, database tự chặn nên lỗi ở app cũng
không bán âm được. Trigger viết bằng plpgsql thuần, **không đụng `auth.uid()`**, nên bê
nguyên sang NAS được. Nên làm cả hai: giữ trigger làm chốt chặn cuối, và kiểm ở tầng
Application để báo lỗi cho tử tế. Cùng lý lẽ với `HasQueryFilter` — đừng để một lớp duy
nhất gánh.

**2. Ảnh marketing nằm ở Supabase Storage, KHÔNG nằm trong Postgres.** Bucket `marketing`,
dùng bởi `uploadMarketingImage`. `pg_dump` không mang nó theo. Phải tải riêng rồi đẩy sang
NAS — đã có sẵn đường: `nas.service.ts` với endpoint `/upload`, đang dùng cho video đóng
gói. Kèm theo: `post_queue.image_url` đang chứa URL công khai của Supabase, chuyển xong
phải viết lại toàn bộ URL trong bảng đó.

**3. `api/cron-post.js` trên Vercel đọc/ghi `post_queue` bằng `SUPABASE_SERVICE_ROLE_KEY`,
bỏ qua RLS.** Đây là **máy gọi máy**, không có người đăng nhập. Khi `post_queue` chuyển
sang NAS, cron đó phải gọi API .NET — mà API .NET hiện chỉ chấp nhận JWT người dùng của
Supabase. **Cần thêm một đường xác thực mới cho máy** (API key hoặc token dịch vụ). Đây là
lỗ hổng thiết kế thật, phải giải trước khi chuyển module Marketing.

`api/order.js` cũng dùng service key, nhưng nó chỉ chạm `orders` — bảng ở lại Supabase,
nên không ảnh hưởng.

### Việc nhỏ hơn cần nhớ

- Video đóng gói **đã nằm trên NAS rồi**; Supabase chỉ giữ metadata. Chuyển nhẹ nhàng.
- 4 view (`product_stock`, `batch_summary`, `v_expense_month_*`) bê sang được, nhưng phải
  **bỏ `with (security_invoker = true)`** — đó là thứ của RLS, bên NAS không có.
- Mọi bảng đều có `user_id ... default auth.uid() references auth.users(id)`. Bỏ cả
  default lẫn khoá ngoại khi bê sang, y như đã làm ở `db/001` và `db/002`.
- View cũng có `user_id`, nên vẫn đặt `HasQueryFilter` được — và test canh gác sẽ đòi.

---

## Cách truy cập API từ ngoài — TAILSCALE + FUNNEL

`https://storechecking.tail631d54.ts.net`, có bật **Funnel**.

Ban đầu định để tailnet-only cho kín, nhưng KHÔNG KHẢ THI: app phục vụ từ Vercel là trang
công khai, mà trình duyệt cấm trang công khai gọi vào mạng nội bộ. Bật Funnel là cách duy
nhất để app trên Vercel gọi được API trên NAS.

Hệ quả kèm theo: **thiết bị không cần bật Tailscale nữa** — địa chỉ đã công khai. Bảo vệ
nằm ở JWT: mọi endpoint dữ liệu đều đòi token Supabase hợp lệ, chỉ `/health` là mở.

### ⚡ Nhưng BẬT Tailscale trên điện thoại thì nhanh hơn nhiều

Cửa ngõ Funnel nằm ở **Tokyo** — `nas-uploader` và `storechecking` cùng phân giải ra
`103.84.155.153` / `103.84.155.217`, tra ra NetActuate AS36236, Tokyo JP.

Nên khi **tắt** Tailscale, mọi byte đi: điện thoại → đường lên nhà mạng → Tokyo → đường
xuống → NAS. Cái NAS cách điện thoại vài mét mà dữ liệu bay sang Nhật rồi quay về.

Khi **bật** Tailscale, MagicDNS phân giải cùng tên đó ra địa chỉ tailnet `100.x`, hai máy
nối thẳng qua LAN. Cùng một URL, chỉ khác nó trỏ đi đâu.

**Đo được, 2026-08-27:** upload video đóng gói chậm hẳn khi tắt Tailscale, nhanh khi bật —
chủ repo tự thử ra. Với API thì biểu hiện nhẹ hơn nhưng cùng gốc: bắt tay TLS qua Funnel
luôn tốn ~1 giây, chính là mấy vòng đi-về Tokyo.

Kết luận thực dụng:

- **Ở nhà, quay clip đóng gói thì bật Tailscale trên điện thoại.** Đây là thứ quyết định
  tốc độ upload, không phải CPU của NAS hay chuyện đa luồng.
- Funnel vẫn để đó làm đường lui: đi ra ngoài, không có Tailscale, mọi thứ vẫn chạy —
  chỉ chậm hơn.
- Lưu ý câu ở trên cần đọc đúng: "không cần bật Tailscale" nghĩa là **vẫn dùng được**,
  không có nghĩa là **nhanh như nhau**.

Hai hướng còn lại nếu sau này muốn bỏ ràng buộc phải bật Tailscale:

- **Tailscale + Funnel** (đang dùng) — công khai, điện thoại không BẮT BUỘC bật app,
  nhưng bật thì nhanh hơn hẳn (xem mục trên)
- **Cloudflare Tunnel** — không cần cài gì trên điện thoại, không mở port, miễn phí.
  ⚠️ Điều khoản Cloudflare cấm dùng bản miễn phí để phục vụ video/file lớn, nên nếu chọn
  hướng này thì **chỉ đẩy API qua đó, video vẫn đi Tailscale như hiện tại**
- **DDNS Synology + Let's Encrypt** — phải mở port 443 ra internet

---

## 📥 Để dành làm sau — hạn mức Gemini

**Đo ngày 2026-08-30, tài khoản đang ở gói MIỄN PHÍ:**

| | Đã dùng / Hạn mức |
|---|---|
| RPD (lượt/ngày) | **18 / 20** ← đây là nút thắt |
| RPM (lượt/phút) | 2 / 5 |
| TPM (token/phút) | 1.09K / 250K ← chưa tới 1% |

**Nút thắt là SỐ LƯỢT GỌI, không phải dung lượng.** Mọi tối ưu cho gọn nhẹ đều
vô ích; chỉ giảm được số lượt mới có tác dụng.

Phân bổ hiện tại của 20 lượt/ngày: 5 cho video (mỗi video một kịch bản), 1 cho
bài đăng Facebook 19:00, còn **14 cho luyện tiếng Anh**.

**Quyết định 2026-08-30: GIỮ NGUYÊN 5 lượt cho 5 video.** Chủ nhà thấy 14 lượt
cho tiếng Anh là đủ dùng. Hai ý dưới đây đã bàn kỹ và để dành, KHÔNG phải việc
bỏ dở — có yêu cầu mới làm.

### Ý 1 — Gộp 5 kịch bản vào một lượt gọi

Gửi cả 5 bộ ảnh trong MỘT yêu cầu, mỗi bộ mở đầu bằng một dòng mốc
`===== ẢNH CHO VIDEO n =====`, và xin về một MẢNG 5 kịch bản qua `responseSchema`
kiểu ARRAY. **5 lượt → 1 lượt**, tiết kiệm 4 lượt mỗi ngày.

Token tăng khoảng năm lần nhưng token đang thừa mứa (dùng chưa tới 1%).

Đánh đổi: một lượt hỏng là hỏng cả mẻ. Chấp nhận được, vì thứ hay hỏng nhất
chính là chạm trần hạn mức — mà gộp lại là cách tránh nó.

Đã viết thử một lần rồi hoàn tác theo yêu cầu; không còn dấu vết trong code.

### Ý 2 — Model chạy tại chỗ cho phần tiếng Anh

Máy: **RTX 3050 Laptop 4GB VRAM, 16GB RAM**, chưa cài Ollama.

4GB VRAM chứa gọn model 3-4B; 7-8B phải đẩy bớt sang CPU và chậm hơn hẳn.

Chia việc theo thứ chịu được model yếu:
- **Luyện tiếng Anh → chạy tại chỗ.** Ngốn lượt nhất, và hội thoại luyện tập
  chấp nhận được model nhỏ.
- **Viết kịch bản video → PHẢI giữ Gemini.** Nó cần *nhìn ảnh nhận ra xe gì*,
  mà model thị giác vừa 4GB VRAM làm việc đó rất tệ.

### Nếu bật gói trả tiền thì hết chuyện

Giá thật (tới hết 2026): **$0.75/triệu token vào, $3.75/triệu token ra**.
Ước theo mức dùng hiện tại: video ~$2/tháng, tiếng Anh ~$3/tháng — **tổng chừng
$5, khoảng 130.000đ/tháng**. Rẻ hơn nhiều so với thời gian bỏ ra để né.

---


## Trừ tồn kho từ nhãn vận đơn — 2026-11-04

`db/018-product-kinds.sql`, `db/019-label-deduction.sql`, `LabelDeductionService`.

Nhãn vận đơn **không mang mã nào trỏ về kho**, chỉ mang chữ do người bán tự gõ bên
TikTok/SPX. Nên khoá chung không đi tìm được, phải tạo ra.

**`product_kinds` — danh tính của một mặt hàng.** Trước đây "Basic" không tồn tại như một
thứ gì: chỉ có mấy dòng `products`, mỗi lô một dòng, tình cờ trùng tên (thật: `Basic` ở 3
lô, `Premium` 3 lô, và có cả `'Basic'` lẫn `'Basic '`). `id` là danh tính, `name` chỉ là
chữ hiện ra. `products.kind_id` và `label_item_aliases.kind_id` đều trỏ vào `id`.

⚠️ **Chỉ còn MỘT phép so chuỗi**: unique index `(user_id, lower(btrim(name)))` trên
`product_kinds`, dùng **lúc tạo** để khỏi sinh hai "Basic". `IProductKindRepository.FindByKeyAsync`
là chỗ duy nhất được phép tra theo tên, và nó chỉ phục vụ việc đó. Thêm chỗ tra theo tên
là mở lại đúng cái bẫy vừa bỏ.

⚠️ **`products.name` không còn là danh tính nhưng cũng chưa phải bản chiếu tự động** — và
chưa cần, vì **chưa có đường nào đổi tên một mặt hàng**: chỗ ghi duy nhất là thêm/sửa sản
phẩm, và cả ba đường đó đi qua `InventoryService.KindForAsync` nên hai bên không lệch được.
Nếu sau này thêm chức năng đổi tên mặt hàng thì phải chọn một trong hai — cập nhật
`products.name` trong cùng transaction, hoặc chuyển view `product_stock` sang đọc tên từ
`product_kinds` rồi bỏ hẳn `products.name`.

**`label_item_aliases` — bảng BÚT DANH, không phải ánh xạ một-một.** Nhiều dòng cùng trỏ
một `kind_id`. Khoá tra cứu là (`source_name`, `variant`) chuẩn hoá bởi `LabelText.Key`.
`kind_id IS NULL` = **bỏ qua dòng này** (hàng không theo dõi tồn), nhờ vậy một chuỗi lạ chỉ
lạ đúng một lần. `units` = một món trên nhãn bằng mấy cái trong kho ("Combo 2 cái" = 2);
thiếu nó là trừ sai gấp đôi, gấp mười mà con số vẫn trông hợp lý.

⚠️ **`sku` trên nhãn KHÔNG dùng được làm khoá** — đo trên nhãn thật: rỗng trên mọi nhãn SPX
*và* rỗng trên chính dòng Protect của TikTok.

**`label_deductions` — chống trừ hai lần bằng khoá chính** `(user_id, order_code)`, không
phải bằng luật ai đó phải nhớ kiểm. Không để cờ này trong `labels/<mã>.json` trên NAS (tải
lại nhãn là ghi đè cả file), cũng không suy từ bảng `sales` (danh sách đó bị lọc và chặn số
dòng ở tầng trên). `sale_group_id` luôn có giá trị ở đường tự động, kể cả đơn một dòng, để
còn trả lời được "đơn này sinh ra những dòng bán nào".

**Luật lúc trừ:** chưa ghép thì không trừ; **thiếu tồn thì không trừ gì cả** và trả 400 (để
còn trừ lại được sau khi sửa tồn); trừ theo `batches.priority` rồi lô nhập trước, lô chưa
đặt ưu tiên xếp **sau**; giá lấy `products.sell_price` vì nhãn không in giá. Tất cả trong
**một** `SaveChangesAsync` — tách ra là đứt giữa đường thì hoặc mất tồn, hoặc chặn vĩnh viễn.

Endpoint: `GET kinds`, `GET/PUT/DELETE label-aliases`, `GET deducted-codes`,
`POST deduct-from-label`.

### `db/020` — chốt mọi đơn có trước, 2026-11-04

Số tồn của những đơn đó **đã nhập tay** rồi. Không chốt thì cứ tải lại một nhãn cũ để in
lại — việc vẫn làm thường xuyên — là đơn đó `packed = true`, app trừ thêm một lần nữa, **đè
lên con số đã nhập tay và không có gì báo**.

Chốt bằng đúng cơ chế đã có: ghi một dòng `label_deductions` cho từng đơn trong
`packing_videos`, `sale_group_id` để **NULL** = "chốt ngoài app" (gán một nhóm bịa ra là
một id trỏ vào chỗ không có gì), `units_total = 0`. Từ đó khoá chính lo phần còn lại.

Lấy theo `packing_videos` chứ không theo nhãn đã tải lên: bằng chứng "đơn này đã vào sổ
bằng tay" là đơn đã đóng gói, còn nhãn thì có thể tải sau hoặc chưa tải bao giờ. Đo trên
bản sao `pg_dump` của database thật: **264/264** đơn được chốt, tất cả `sale_group_id` rỗng
và `units_total` bằng 0.

⚠️ **Khối nạp của `db/020` chạy đúng một lần, và đó là điều kiện để nó đúng.** Chạy lại là
mọi đơn đóng gói MỚI cũng bị đánh dấu đã chốt, tức không bao giờ được trừ tồn nữa. Đừng sửa
file đó, và đừng xoá dòng của nó trong `schema_history`.

⚠️ **`null` trần trong `select` bị Postgres suy thành `text`** và từ chối ghi vào cột
`uuid`. Lần đầu viết `db/020` thiếu `null::uuid`: migration đổ, schema không dựng xong và
**160 contract test đỏ cùng lúc** — tức API cũng sẽ không khởi động nổi. Đó là lần bộ test
chặn được một lỗi lẽ ra làm sập production.

**Đo thật:** 165/165 contract test (10 mới). Sáu chốt đã thử phá, mỗi cái đúng số test đỏ nó
giữ. Nạp lần đầu `db/018` chạy trên bản sao `pg_dump` của database thật: 8 tên thô → 7 mặt
hàng, 0 dòng thiếu `kind_id`, chạy lại lần hai không sinh thêm.

## Phân loại chủ đề tiếng Anh — 2026-11-27

`db/025` thêm bảng `english_categories` và cột `english_topics.category_id`. Endpoint:
`GET/POST/PUT/DELETE /api/english/categories` và `PUT /api/english/topics/{id}/category`.

**Bảng riêng, không phải một cột text trên chủ đề** — đúng bài học đã rút ra ở `db/018` với
`product_kinds`: `id` là danh tính, `name` chỉ là chữ hiện ra. Để loại là chuỗi thì gõ lệch
một chữ là sinh loại mới mà không có gì báo (`'Basic'` / `'Basic '` đã gặp thật), và đổi tên
phải sửa từng chủ đề.

⚠️ **Chỉ còn đúng một phép so chuỗi**: unique index `(user_id, lower(btrim(name)))`, chỉ
chạy lúc tạo để khỏi sinh hai "Công việc". `FindByNameAsync` không được gọi ở chỗ nào khác.
Lúc đổi tên nó bỏ qua chính dòng đang sửa, không thì sửa hoa thường của một loại bị báo
là trùng với chính nó.

**Một danh sách dùng chung cho cả `kind='lesson'` lẫn `kind='translate'`**: loại nói về nội
dung, không nói về kiểu bài.

### Bốn chốt

- ⚠️ **`on delete set null`, KHÔNG phải cascade.** Xoá cái nhãn không phải xoá bài;
  cascade ở đây là một nút "xoá hết bài trong nhóm" nằm ngay cạnh nút Đổi tên.
- ⚠️ **`SetCategoryAsync` không đụng `UpdatedAt`** — cột đó nghĩa là "bài đã bị sửa" và là
  ngày danh sách hiện ra. Giống hệt `SetStudyingAsync`.
- ⚠️ **`SaveTopicAsync` không đụng `CategoryId`**, nên phân loại có endpoint riêng. Để
  trong `SaveTopicRequest` thì "không gửi trường đó" và "bỏ phân loại" trông y hệt nhau.
- ⚠️ **Loại của người khác bị từ chối** chứ không lưu lặng lẽ. Query filter làm `FindAsync`
  không thấy nó, mà lưu được thì database giữ một id không tra ra được trong khi màn hình
  đọc là "chưa phân loại".

### Muốn thử phá `db/025` thì phải reset database test

Mutation test trên một file migration **không chỉ là sửa file rồi chạy lại**: `schema_history`
đã giữ checksum của bản đã áp dụng, nên trả file về cũ là SchemaMigrator từ chối khởi động
và **mọi test DB đỏ vì một lý do không liên quan**. Phải drop/create lại `storechecking_test`
trước mỗi lần chạy. Đã mất một vòng vì đúng chuyện này.

**Đo thật:** 232/232 contract test (thêm 12). Sáu chốt đã thử phá, mỗi cái đúng một test đỏ và
đúng cái test giữ nó: cascade, trùng tên, `UpdatedAt`, lưu-bài-không-bỏ-loại, loại-người-khác,
và bỏ-qua-chính-nó-lúc-đổi-tên.

## Bài phỏng vấn kỹ thuật: hai loại dòng mới — 2026-11-27

`db/026` nới `english_lesson_lines.kind` thêm `'level'` và `'note'`. Không có bảng mới, không
có endpoint mới — đây vẫn là một chủ đề chứa danh sách dòng có thứ tự.

- `level` — nhãn mức của nhóm câu hỏi ngay sau nó. `en` giữ nhãn ("Junior"), `vi` giữ ghi
  chú đi kèm ("câu hỏi đào sâu").
- `note` — khối "Giải thích". Tiếng Việt thuần, nhiều dòng, có thể kèm code.

⚠️ **`note` là loại dòng ĐẦU TIÊN được phép có `en` rỗng.** `BuildLines` đổi sang đòi `vi`
cho đúng loại này chứ không bỏ hẳn phép kiểm — một khối giải thích rỗng là một ô trống trên
màn hình, không phân biệt được với một lần tách đã lặng lẽ làm mất chữ. Nhét cả khối vào `en`
để khỏi sửa phép kiểm thì nhút "Ẩn tiếng Việt" không ẩn được nó, và giọng en-US sẽ đọc nó lên.

⚠️ **Phải nới CẢ HAI ràng buộc, y như `db/024` đã phải làm với `'para'`.**
`..._speaker_fits_kind` viết bằng `case kind when ... end`: thêm loại mới mà không thêm nhánh
thì CASE trả NULL, mà **CHECK gặp NULL là coi như đạt**.

**`Vi` chỉ `.Trim()` hai đầu**, giữ nguyên xuống dòng và thụt đầu dòng bên trong — đó là thứ làm
một đoạn code dán vào còn đọc được. Có contract test so từng ký tự sau một vòng ghi/đọc.

**Đo thật:** 239/239 contract test (thêm 7). Ba chốt đã thử phá: miễn trừ `en` cho note (5 đỏ),
chặn khối rỗng, và chuẩn hoá `speaker` về rỗng cho loại không phải câu thoại.

⚠️ Nhánh `'level'`/`'note'` trong CHECK **không có test nào giết được**, vì tầng ứng dụng đã
chuẩn hoá `speaker` về rỗng trước khi ghi nên CHECK không bao giờ thấy giá trị xấu. Nó là lưới
thứ hai, không phải lưới đầu — thứ được test là phép chuẩn hoá ở `BuildLines`.

## Bài phỏng vấn, bản format thứ hai — 2026-11-27

`db/027` thêm loại dòng `'code'`. Định dạng dán vào đổi hai chỗ so với bản ở `db/026`:

- **Đoạn code đứng riêng**, ngay trước khối giải thích, thay vì nằm bên trong nó.
- **Khối giải thích là một cặp Anh–Việt**, nên dòng `note` dùng cả `en` lẫn `vi`. Không cần
  đổi gì trong database — hai cột vốn đã có.

⚠️ **Phép kiểm của `note` nới từ "phải có `vi`" thành "ít nhất một trong hai nửa có chữ".**
Đòi đủ cả hai thì bài dán theo bản đầu — giải thích chỉ có tiếng Việt — không sửa được nữa.

⚠️ **`Vi` của dòng `code` giữ TÊN NGÔN NGỮ ("csharp")**, chỗ duy nhất trong bảng mà cột đó
không mang tiếng Việt. `En` giữ nguyên văn code, chỉ `Trim()` hai đầu.

⚠️ Nới **CẢ HAI** ràng buộc, lần thứ ba liên tiếp (db/024 với 'para', db/026 với
'level'/'note'). CASE không khớp nhánh nào thì trả NULL, mà CHECK gặp NULL là coi như đạt.

**Đo thật:** 245/245 contract test (thêm 6). Bốn chốt đã thử phá; riêng "một nửa là đủ" làm
đỏ 6 test khi siết lại thành "đủ cả hai".

## Lưu kết quả sửa sai của phần luyện gõ — `db/028`, 2026-12-03

Người học gõ câu tiếng Anh của mình vào một bài học hoặc một đề luyện dịch, bấm chấm bằng
AI (hàm serverless bên Vercel, không đi qua đây), rồi app gọi `POST /api/english/attempts`
để giữ lại **câu của chính họ đã sửa** kèm lý do sai. Không giữ thì chấm xong là xong,
không còn gì để ôn.

Vì sao ở database chứ không localStorage: cùng lý do với dấu "đang học" ở `db/023` — gõ bài
trên điện thoại lúc rảnh rồi ôn lại trên PC là cách dùng thật, mà bài học vốn đã phải gọi
API mới có nên không thêm ràng buộc nào.

### Mỗi dòng là một BẢN CHỤP, không trỏ vào `english_lesson_lines`

Hai lý do, cái nào cũng đủ:

1. Phần luyện gõ bên client đánh số câu theo **chỉ số**, không theo id dòng — đề luyện dịch
   cũ cắt ra từ **một** dòng `para` nên mọi câu trong đó chung một id.
2. `PUT /topics/{id}` **thay sạch mọi dòng**, nên một id dòng lưu lại chỉ còn là may rủi.

Bản chụp thì sửa bài, xoá bài, dán lại bài đều không chạm tới. Có contract test cho đúng ca
sửa bài rồi đọc lại bản ghi.

### Bốn chốt

- ⚠️ **`on delete set null`, KHÔNG phải cascade.** Xoá bài học không được xoá lịch sử lỗi:
  người ta xoá bài vì học xong hoặc dán lại bản mới, chứ không phải để quên mình từng sai
  gì. Cascade ở đây là một nút "xoá sạch phần ôn tập" nằm ẩn trong nút Xoá bài.
- ⚠️ **`topic_title` được CHÉP vào dòng**, cố ý trùng lặp. Nhờ nó mà dòng ôn tập vẫn nói
  được "câu này ở bài nào" sau khi bài đã bị xoá — lúc đó `topic_id` đã null và không còn
  gì để join tới. Đổi tên bài thì dòng cũ giữ tên cũ, và đó là đúng: nó ghi hoàn cảnh lúc
  làm bài, không phải trạng thái hiện tại của bài.
- ⚠️ **`topicId` không tra ra được thì lưu NULL, không từ chối.** Khác hẳn
  `PUT /topics/{id}/category`, nơi id sai bị `ValidationException` — ở đó cái liên kết
  CHÍNH LÀ yêu cầu, còn ở đây bản sửa sai mới là thứ cần giữ và liên kết chỉ là hoàn cảnh.
  Xoá bài trên PC trong khi điện thoại còn mở bài là chuyện thường; mất luôn bài đã chấm vì
  chuyện đó thì vô lý. Query filter lo phần bảo mật: bài của người khác đơn giản là không
  tra ra được, nên cũng rơi về NULL.
- ⚠️ **Dòng thiếu đề / câu mẫu / bài làm thì BỎ RIÊNG nó**, không làm đổ cả lời gọi. Ngã vì
  một dòng là mất luôn những dòng tốt bên cạnh. Hết sạch dòng hợp lệ mới trả 400.

### KHÔNG có ràng buộc chống trùng — chỗ cố ý khác `db/019`

`db/019` chốt rằng "trừ tồn hai lần là lỗi database, không phải luật ai đó phải nhớ". Ở đây
làm khác, và chỗ khác nhau là **hậu quả**: trừ tồn hai lần là một con số sai lặng lẽ, không
dấu vết, không lấy lại được; một dòng ôn tập trùng thì **nhìn thấy ngay trên danh sách và
xoá được bằng một nút**.

Đổi lại, lưu cùng một câu sau khi sửa lần hai là chuyện **có ích** — thấy lần trước sai thế
nào và lần này sửa ra sao. Chặn trùng là mất đúng cái đó. Client cũng đã không gửi lại câu
nào không đổi từ lần chấm trước.

### Không lưu phần trăm tính tại client

Chỉ giữ `ok` và `score` của AI. Con số kia nói về **độ giống câu mẫu**, mà đo thật bên client
thì nó không phân biệt được một bản dịch đúng-nhưng-diễn-đạt-khác (50%) với một lỗi trật tự
từ thật (60%) — bày nó ra trong danh sách ôn tập là mời người học tin vào một con số đã biết
là không nói đúng điều gì. Nó cũng tính lại được bất cứ lúc nào từ `reference` + `answer`.

`score` được **kẹp 0-100** ở tầng service dù `db/028` đã có check constraint: một client gửi
120 thì nên lưu được, không nên nhận một lỗi 500 trần từ database.

### Đo thật

**261 contract test** (thêm 16) — ⚠️ **chưa chạy thật**: máy phát triển không có PostgreSQL
cũng không có Docker (xem `TestDatabase`), nên 256/261 skip tại chỗ. Mười sáu test mới biên
dịch và được phát hiện đầy đủ; chạy thật là ở GitHub Actions.

## Chấm bài tiếng Anh bằng model chạy TẠI MÁY — 2026-12-04

Hai endpoint mới, cả hai sau `[Authorize]` như mọi thứ khác:

| | |
|---|---|
| `GET /api/english/ai` | model có dùng được không, và là model nào |
| `POST /api/english/ai/grade` | chấm một mẻ câu dịch |

Code: `Infrastructure/Ai/OllamaAi.cs` (client), `Application/English/DrillGradeService.cs`
(vòng lặp + hạn giờ), `Application/Abstractions/ILocalAi.cs` (hợp đồng).

**Không có migration nào** — tính năng này không lưu gì. Kết quả chấm đi tiếp vào
`/api/english/attempts` (`db/028`) như trước.

### Vì sao API phải đứng giữa

App chạy HTTPS trên Vercel; model nghe ở địa chỉ riêng tư trên laptop. Trình duyệt **chặn**
một trang HTTPS công khai gọi vào địa chỉ riêng tư, chặn trước cả khi gửi — thử thật thì ra
`net::ERR_BLOCKED_BY_CLIENT`. Đó đúng là lý do `docker-compose.yml` phải bật Funnel, đã ghi
trong chính file đó.

API thì đã có HTTPS thật, đã kiểm token, và **đã nằm trên cùng cái máy với model** — nên nó
là chỗ duy nhất hợp lý. Đường ra ngoài container dùng `host.docker.internal`, y như giọng
Adam ở cổng 5050.

### ⚠️ Model KHÔNG cần nghe ở `0.0.0.0` — cứ để `127.0.0.1`

Nghe có vẻ ngược: trong container `host.docker.internal` ra **`192.168.65.2`**, nên nhìn
thì tưởng một listener gắn loopback sẽ không nhận được. **Sai.** Docker Desktop trên
Windows chuyển tiếp địa chỉ đó bằng một proxy chạy **trên máy thật**, nên nó nối vào
loopback của máy được.

Đo thật từ trong container, trong khi Ollama đang gắn `127.0.0.1:11434`:

```
GET http://host.docker.internal:11434/          -> "Ollama is running"
GET http://host.docker.internal:11434/api/tags  -> dung danh sach model
```

Nên **cứ để loopback**: model không hề mở ra mạng LAN mà vẫn gọi được từ container. Mở ra
`0.0.0.0` chỉ thêm chỗ phơi ra mà không được gì.

⚠️ Bản đầu của ghi chú này nói ngược lại, vì tôi **suy ra** từ chỗ `host.docker.internal`
ra `192.168.65.2` chứ không thử. Đúng cái bẫy mà mục `/upload` ở app đã dặn: *tin máy đang
chạy, đừng tin lần đọc source đó*.

Việc duy nhất phải làm bằng tay là dựng lại container API để nó nhận `Ai__Url` (compose đã
có dòng đó):

```
docker compose -f C:\Packing\StoreCheckingApi\docker-compose.yml up -d --no-deps api
```

⚠️ `--no-deps`, đừng bỏ — không thì compose chạm cả `storechecking-db` đang chạy.

### Cấu hình

| Biến | Mặc định | |
|---|---|---|
| `Ai__Url` | **rỗng** | trống = tắt hẳn, API chạy y như trước |
| `Ai__Model` | `qwen3.5:4b-q4_K_M` | ⚠️ phải chỉ định, xem dưới |
| `Ai__Think` | `false` | bật thì đúng hơn nhưng 295s cho ba câu |
| `Ai__DeadlineMs` | `60000` | hết giờ thì trả phần đã chấm — xem số đo dưới |
| `Ai__CallTimeoutMs` | `120000` | lần gọi đầu còn phải nạp model |
| `Ai__MaxItems` | `12` | cùng con số với hàm Gemini |

⚠️ **`Ai__Model` phải chỉ định, KHÔNG tự lấy model nào đang có.** Mỗi model chấm một kiểu;
tự đổi là lặng lẽ đổi chất lượng chấm mà không ai thấy. Thiếu đúng model đó thì
`GET /api/english/ai` nói ra (`hasModel: false` + câu `ollama pull ...`), không lấy cái khác
thay.

### ⚠️ Chấm TỪNG CÂU MỘT — ngược hàm Gemini, và có lý do

Hàm Gemini trên Vercel gộp cả bài vào một lời gọi vì free tier đếm theo **số lần gọi** mỗi
phút. Model tại máy không có hạn mức đó nên lý do gộp biến mất, còn lại hai cái lợi:

- đo thật: **~4,3s/câu** khi chấm riêng, **~10,2s/câu** khi gộp (gộp thì model viết dài hơn);
- **không còn chỗ nào để ghép lệch.** Bên Gemini buộc phải có `index` trong schema rồi lọc
  theo nó, vì AI đảo hay bỏ sót một phần tử là nhận xét dán nhầm câu — mà dán nhầm thì nhìn
  vẫn như chạy tốt. Ở đây `index` do **vòng lặp ở máy chủ** giữ, model không bao giờ chạm
  vào. Có test.

### ⚠️ `Ai__DeadlineMs` = 60s, chọn theo số đo

Đo thật một mẻ đầy 12 câu (`Ai__MaxItems`): **49,7 giây**, tức **4.142 ms/câu**. Để 45 giây
— con số `api/_gemini.js` dùng — thì một bài đủ 12 câu **luôn** về thiếu một câu, và người
học phải bấm chấm lần hai cho đúng một câu đó.

Và nó phải **nhỏ hơn** hạn chờ của client (90s, `LocalAiService.GRADE_TIMEOUT_MS`): ngược
lại là trình duyệt bỏ cuộc trước khi máy chủ kịp trả về phần đã chấm được. 60 so với 90 còn
chừa 30 giây cho lời gọi cuối đang dở.

### Ba chốt của `DrillGradeService`

- ⚠️ **Một câu hỏng KHÔNG chặn những câu còn lại** — cùng luật với hộp thư nhãn bên app,
  nơi một PDF 0 byte từng làm dừng cả mẻ. Lý do hỏng đi về trong `Detail`.
- ⚠️ **Không câu nào chấm được thì là HỎNG (502), không phải "mẻ rỗng" 200.** Trả rỗng kèm
  200 là giao diện hiện bảng trắng như thể bài không có gì sai.
- ⚠️ **Câu ĐẦU luôn được thử**, kể cả khi hạn giờ đặt quá chặt. Kiểm giờ ngay từ câu đầu
  thì một con số nhỏ trả về mẻ rỗng mà không nói được vì sao.

⚠️ **Kiểm thân request TRƯỚC khi nhìn cấu hình.** Ngược lại thì cùng một lỗi của client lúc
ra 400 lúc ra 503 tuỳ máy chủ có bật model hay không. Có test.

⚠️ **`DrillGradeService` không có logger** — tầng Application chỉ tham chiếu Domain, không
tham chiếu `Microsoft.Extensions.*` nào. Lý do hỏng không bị mất: nó đi về trong `Detail`,
tức là ra tới màn hình, nơi người dùng đọc được.

### ⚠️ Lời nhắc chép nguyên văn từ `api/grade-translation.js` bên app

Không phải cho gọn. Hai lời nhắc khác nhau là cùng một câu trả lời được chấm hai kiểu tuỳ
hôm đó máy chủ nào đang sống. Và chính đoạn *"câu mẫu chỉ là MỘT cách dịch"* là thứ sửa
được hai lỗi đã đo: với lời nhắc tự viết, model **đánh sai** một câu đúng nghĩa nhưng khác
từ (rồi bịa ra một luật ngữ pháp), và **bỏ sót** một lỗi chia thì. Đổi sang lời nhắc của
Gemini thì cả hai ca đều đúng.

### Đo thật

**10/11 câu đúng** trên `qwen3.5:4b-q4_K_M`, ~4,3s/câu (2,7-6,2s), không bật suy nghĩ. Bắt
được chia thì, giới từ `at`/`in`, mạo từ `a`/`an`, câu dịch sát tiếng Việt; nhận đúng hai
câu diễn đạt khác mà vẫn đúng nghĩa. ⚠️ **Trượt một ca quá khứ tiếp diễn, và trượt với
`score=100`** — đúng loại lỗi im lặng, nên giao diện bên app phải gọi tên engine đã chấm.

**278/278** contract test trên PostgreSQL thật (thêm 17).

⚠️ Ghi chú cũ trong repo nói máy dev *"không có PostgreSQL và không có Docker"* — **đã sai
từ 2026-12-04**: có Docker, và có container `sc-test-pg` (`postgres:16-alpine`, cổng
**55990**). Chạy test bằng:

```
TEST_POSTGRES="Host=localhost;Port=55990;Database=storechecking_test;Username=postgres;Password=postgres" dotnet test
```

Nhờ vậy 16 test của `db/028` — vốn chỉ skip ở máy — nay đã chạy thật và xanh.

## Giải thích ngữ pháp một câu — `/api/english/ai/explain`, 2026-12-04

`POST /api/english/ai/explain` nhận **MỘT** câu tiếng Anh (kèm nghĩa tiếng Việt nếu có),
trả về tên cấu trúc ngữ pháp + vì sao + tối đa 3 chỗ đáng chú ý. App gọi nó khi người học
double click vào một câu.

```
SentenceExplainService  -> ILocalAi.ExplainAsync  -> OllamaAi (Ollama trên cùng máy)
```

Dùng lại nguyên bộ dây đã có cho phần chấm bài: cùng `AiOptions`, cùng `ChatAsync` (đã
tách ra khỏi `GradeOneAsync` để hai việc dùng chung), cùng `Configured` → 503 khi chưa bật.

| Mã trả về | Khi nào |
|---|---|
| 400 | không có câu tiếng Anh nào |
| 503 | máy chủ chưa bật phần AI tại máy (thiếu `Ai__Url`) |
| 502 | model trả về rỗng hoặc mọi ý đều trích chữ không có trong câu |

### Hai chốt chống model bịa

Giải thích ngữ pháp là **tài liệu để học theo**. Cùng luật đã ghi cho phần ra đề: sai ở đó
thì người học học theo cái sai, và **không có gì báo lỗi**.

**1. `Structures` — danh sách cấu trúc ĐÓNG, 21 dòng.** Model phải chép lại đúng một dòng;
tên khác thì `Grammar` để trống. Đo thật trên `qwen3.5:4b-q4_K_M` với lời nhắc mở: nó gọi
`Do you check your emails before sending them?` là *"câu hỏi đuôi (question tag)"* và bịa
cả *"Nguy thức"*. Với lời nhắc mở, **8/10 câu sai**.

⚠️ **`Canon()` tha phần trong ngoặc — KHÔNG phải nới danh sách.** `Câu hỏi Yes/No` hay
`yes-no question` đều nhận ra thành dòng đầy đủ `Câu hỏi Yes/No (yes-no question)`. Mọi
đường ra vẫn là một dòng **có thật** trong `Structures`, nên model vẫn không có cách nào
bịa. Cần vì đo thật: **4/8 câu để trống trong khi chính `Why` gọi đúng tên** — model
*biết* mà không chép nổi cả dòng. Để trống phải có nghĩa là "không biết".

⚠️ **`Canon` phải so BẰNG, không `StartsWith`** — `StartsWith` thì `Hiện tại` khớp
`Hiện tại đơn`, và một mẩu chữ vô nghĩa thành một cái tên. Có test; đổi sang `StartsWith`
là đỏ đúng test đó.

⚠️ Và có test kiểm **không dòng nào trùng nửa tên với dòng khác** — trùng thì `Canon` im
lặng chọn dòng đầu tiên gặp, tức là chọn sai một trong hai mà không báo.

**2. `ParseExplain` — phép kiểm TRÍCH DẪN.** Mỗi `part` model nói là "trong câu" phải thật
sự có trong câu, so sau khi qua `Flat()`. Không có thì vứt và **ĐẾM** vào `Dropped` để giao
diện nói rõ vứt mấy ý. Mọi ý đều bị vứt thì ném, kèm câu nói rõ là *"N ý đều trích chữ
không có trong câu"* — khác hẳn câu cho ca model nói-không-ra-gì.

Vì vậy câu lệnh "TRÍCH NGUYÊN VĂN" trong lời nhắc không phải lời khuyên lịch sự: bỏ nó thì
model diễn đạt lại theo ý nó, phép kiểm vứt sạch, và tính năng trông như model câm.

⚠️ **`Flat()` gom dấu nháy cong `’` về `'`.** Dữ liệu bài học **thật** dùng dấu nháy cong
(`I’ve lived there since I was a child.`), nên thiếu dòng đó là mọi ý trích chữ có dấu nháy
bị vứt oan. Chỗ này chỉ lộ khi **thử phá**: bỏ phần dấu nháy khỏi `Flat()` mà **không test
nào đỏ** — đó là lúc thấy hai dạng dấu nháy chưa bao giờ được gom về một. Nay có test.

`Flat()` cũng coi `-` là ký tự của chữ (`yes-no`, `well-known`), và `ParseExplain` bỏ ý
thiếu `note` **mà không đếm là bịa** — thiếu lời giải thích thì không phải một ý, không
phải một lần bịa.

### ⚠️ DÙNG LẠI lời nhắc của Gemini, và phải giống TỪNG CHỮ

Bản Gemini ở `api/explain-sentence.js` bên repo Angular. Hai lời nhắc khác nhau nghĩa là
cùng một câu được giải thích hai kiểu tuỳ hôm đó engine nào đang sống, mà người học không
biết vì sao. **So bằng máy, không bằng mắt**: phần luật chọn cấu trúc dài **550 ký tự,
trùng khớp**. Sửa một bên thì so lại.

### Một câu một lời gọi — ngược với phần chấm bài, có lý do

Phần chấm gộp cả bài vào một lời gọi vì bậc miễn phí Gemini đếm theo **số lần gọi**. Ở đây
không có gì để gộp: người học bấm vào **đúng một câu**. Và nhờ vậy `index` **không bao giờ
đi vào tay model** — không còn chỗ nào để ghép lệch, đúng cái bẫy mà phần chấm phải chống
bằng schema + lọc theo index.

`numPredict: 500` (phần chấm dùng ít hơn) vì câu trả lời ở đây dài hơn: một đoạn `why` cộng
ba ý.

### Nhãn thì lấn hết nhãn dạng câu — hai luật trong lời nhắc

Câu vừa khớp một **thì** vừa khớp một **dạng câu** thì AI chọn cái thì: đúng mà **vô dụng**.
Đo thật trên Gemini trước khi sửa, bốn câu cùng một kiểu:

| Câu | Ra | Thứ đáng nói |
|---|---|---|
| `Do you check your emails before sending them?` | Hiện tại đơn (3/3) | câu hỏi Yes/No |
| `Where did you buy that shirt?` | Quá khứ đơn | câu hỏi Wh- |
| `I want to learn more about it.` | Hiện tại đơn | nguyên mẫu có to |
| `Reading every day helps a lot.` | Hiện tại đơn | danh động từ |

**Luật chung** ("khớp cả hai thì chọn DẠNG CÂU, nói cái thì ở mục why") kéo 0/6 lên khoảng
một nửa nhưng **không ổn định**: câu đầu ra đúng 2/2 ở một lượt đo rồi **sai 2/2 ở lượt
sau**.

⚠️ **Nên có luật thứ hai neo vào dấu `?`** — tín hiệu dứt khoát duy nhất ở chỗ này, và một
tín hiệu kiểm được bằng máy thì không lật. Sau khi thêm: Yes/No **4/4**, Wh- **3/3**, một
câu Yes/No mới **2/2**. Luật chỉ chặn nhãn **thì** cho câu hỏi, **không** chặn dạng câu
khác — `If it rains, will you stay home?` thì điều kiện mới là cái đáng nói.

### Công thức của cấu trúc — bảng HẰNG, model không viết ra nó

`AiExplainResult.Formula` kèm theo tên cấu trúc: `S + have/has been + V-ing`,
`If + S + V2/were, S + would + V`, …

⚠️ **Công thức là hằng số trong `Grammar`, model tuyệt đối không sinh ra nó.** Công thức
là thuộc tính của **cấu trúc** chứ không phải của **câu**, mà danh sách cấu trúc vốn đã
đóng — nên mỗi dòng có đúng một công thức, **đúng do cách dựng**. Để model tự viết là mở
lại đúng cái bẫy mà cả tính năng này sinh ra để đóng: một công thức sai thì người học chép
vào vở, và không có gì báo. Có test nhét sẵn một trường `formula` bịa vào JSON của model —
`ParseExplain` phải bỏ qua nó.

⚠️ **Tên và công thức nằm trong MỘT mảng `Grammar`, không phải hai bảng song song**, và
`Structures` **suy ra** từ nó (`Grammar.Select(x => x.Name)`). Hai bảng thì thêm một dòng
bên này mà quên bên kia là một cấu trúc không có công thức, chỉ lộ khi gặp đúng câu ấy.
Có test kiểm mọi dòng đều có công thức — bỏ trống một dòng là **2 đỏ**.

⚠️ **`FormulaFor` không đoán.** Tên ngoài danh sách, hay chuỗi rỗng (model không gọi được
tên nào), đều trả về rỗng. Trả về một công thức mặc định là **1 đỏ**.

Công thức đi theo tên **đã qua `Canon`**, nên model gõ thiếu phần trong ngoặc vẫn ra đúng
công thức.

⚠️ **Bảng bên `api/explain-sentence.js` được SINH RA từ bảng này, không gõ lại bằng tay.**
Đã so bằng máy: **21/21 dòng trùng khớp từng chữ**. Sửa ở đây thì sinh lại bên kia.

### Đo thật — và chỗ nó vẫn sai

Model tại máy, 8 câu qua đúng những class đang chạy: **6/8 đúng, 0 để trống, 2 sai**, trung
vị **~21s/câu** (11,9-25,3s). ⚠️ **Model này chạy lại ra kết quả khác**, nên một lượt 8 câu
**không tách được** tác dụng của `Canon` khỏi nhiễu — thứ chắc chắn về `Canon` là nó *chỉ
có thể* biến ô trống thành một dòng có thật, không bao giờ đổi dòng này thành dòng khác, và
đó là điều **test** chứng minh chứ không phải phép đo.

So với Gemini trên bản đã deploy (27 lượt, câu trung tính): **21/27 đúng**, trung vị
**3,35s** — tức model tại máy **chậm hơn 6 lần và sai nhiều hơn**. Vì vậy phía app, chế độ
`auto` của phần **giải thích** ưu tiên **Gemini**, ngược với phần **chấm bài** (ưu tiên máy
này, 10/11). Model tại máy ở đây là **lưới hứng** — và nó có việc thật: Gemini đã 504 một
lần trong lúc làm tính năng này.

### Gán vai lên từng mẩu chữ của câu — `parts`, 2026-12-04

Câu trả lời nay kèm `src` + `parts[]`, mỗi mẩu là `{at, len, slot, gloss}`, để app **tô
lên chính câu đó**: chữ nào là `S`, chữ nào là `V2/V-ed`.

⚠️ **`Slots` là danh sách ĐÓNG 30 vai**, đúng một lý do với `Structures`: một nhãn gán sai
lên một chữ thì **không có gì báo** — người học đọc "was" là V2 rồi học theo. Nhãn lạ thì
vứt cả mẩu và **đếm lại** (`DroppedParts`). `CanonSlot` tha hoa thường và tha khoảng trắng
(`to+V` = `to + V`), không tha gì khác — có test là không nhãn nào trùng nhãn khác sau khi
bỏ khoảng trắng, vì trùng thì phép tha này im lặng chọn dòng gặp trước.

⚠️ **Mọi nhãn phải CÓ MẶT trong ít nhất một công thức** ở `Grammar`. Đó là thứ nối cái tô
trên câu với công thức in ngay bên trên nó: một nhãn không nằm trong công thức nào là ký
hiệu người học không biết dò vào đâu. Có test.

⚠️ **KHÔNG lọc nhãn theo công thức của riêng cấu trúc đã chọn** — nghe chặt hơn nhưng sai
hướng. Công thức hiện tại tiếp diễn viết `am/is/are` chứ không viết `be`, nên lọc như vậy
là vứt nhãn `be` model gán cho chữ "is": một nhãn **ĐÚNG** bị vứt, tức hỏng về phía làm
tính năng trông như không chạy. Danh sách gộp thì mỗi nhãn vẫn là ký hiệu có thật, chỉ là
người học dò nó qua bảng nghĩa app in bên dưới.

⚠️ **Trả về CHỈ SỐ, không trả về chữ.** Client chỉ việc cắt từ `Src`, và nó **không được
tự tìm lại bằng `IndexOf`**: phép tìm ở đây tha dấu nháy cong nên "I've" khớp câu "I’ve",
mà client so thẳng thì trượt mất, hoặc bắt đúng chữ đó ở **một lần xuất hiện khác** — cả
hai đều không để lại dấu vết nào.

⚠️ **`Soft()` KHÁC `Flat()`, và đó là cả lý do nó tồn tại.** `Flat` gom khoảng trắng và bỏ
dấu câu nên nó **đổi độ dài**: Flat trả lời "mẩu này có trong câu không", còn Soft trả lời
"ở chỗ nào". Dùng Flat để tìm chỗ thì "was" trong `I’ve lived there, since I was a child.`
ra 25 thay vì 26, và nhãn rơi sang chữ bên cạnh. Có test.

⚠️ **Mỗi mẩu tìm TỪ CHỖ MẨU TRƯỚC KẾT THÚC**, không tìm lại từ đầu câu. Nhờ vậy vừa đúng
thứ tự vừa không chồng nhau, mà cả hai đều cần: hai mẩu chồng nhau thì app không có cách
nào tô ra, còn tìm lại từ đầu thì "That" và "that" trong cùng một câu đều trỏ về lần xuất
hiện đầu. Có test, phá ra **2 đỏ**.

⚠️ **Câu chỉ tô được vai mà không gọi được tên cấu trúc thì VẪN trả về.** Phép kiểm "model
không nói được gì" phải tính cả `Parts`, nếu không thì một câu tô đủ vai bị báo là model im
lặng — nói dối, và mất luôn phần tô.

**Bảng `Slots` bên `api/explain-sentence.js` được SINH RA từ bảng này**, không gõ lại bằng
tay. Đã so bằng máy: **30/30 dòng trùng từng chữ**, `readParts` của JS ra **đúng chỉ số**
với cả 7 ca của test C#, và đoạn lời nhắc về `parts` trùng khớp từng chữ (**495 ký tự**).

### Tô vai: đo thật

Model tại máy, 8 câu qua đúng những class đang chạy (~16-39s/câu), chạy **hai lượt**: tô
được, nhưng **gán nhầm nhiều** ở cả hai lượt — `[S] "A"` cho "A value type", `[S] "we will
stay at home"`, `[N] "Reading"` cho một danh động từ, `[V-ing] "have been working"` gộp cả
trợ động từ vào, `[S] "The"` tách rời `[O] "report"`, `[modal] "want"`, và rõ nhất là
**`[N] ","`** — gán nhãn danh từ cho một dấu phẩy.

Dấu phẩy đó lọt qua **cả hai** phép lọc một cách hoàn toàn hợp lệ: nó CÓ THẬT trong câu, và
`N` CÓ THẬT trong danh sách. Không phép kiểm bằng máy nào bắt được nó.

⚠️ **Danh sách đóng chặn được BỊA NHÃN, không chặn được GÁN NHẦM** — mà gán nhầm mới là
thứ hay xảy ra ở model nhỏ. Đó là lý do thứ hai để `auto` của phần giải thích ưu tiên
Gemini, và là lý do popup phải gọi tên engine đã trả lời.

Gemini trên bản deploy, 10 câu: **10/10 câu có nhãn, 31 mẩu (3,1 mẩu/câu), 0 mẩu bị vứt,
0 mẩu sai thứ tự**, trung vị 4,8s. Mọi mẩu cắt thẳng từ `src` ra đúng chữ.

⚠️ **Đã thử thêm một câu "luôn gán S và động từ chính" vào lời nhắc rồi GỠ LẠI.** Chạy lại
đúng 10 câu đó: mẩu mỗi câu **3,1 → 3,1**, số câu có nhãn `S` **7/10 → 6/9**. Nó không tăng
gì, chỉ đổi chỗ nhãn này sang nhãn khác — Gemini vốn lật qua lật lại giữa các lượt, đúng
như đã ghi cho luật "chọn dạng câu". Đổi lại, lượt đó sinh một nhãn **sai**: "that one" ra
`N` thay vì `O`. **Nhãn thiếu thì nhìn thấy và vô hại; nhãn sai thì không có gì báo.**

### Đo thật phần còn lại

**313/313** contract test trên PostgreSQL thật (thêm 35: 33 cho `LocalAiExplainTests`, 2
cho `LocalAiContractTests`). Mười ba chốt đã thử phá, mỗi cái đúng số đỏ nó giữ:

| Chốt thử phá | Đỏ |
|---|---|
| nhận bừa mọi tên cấu trúc | 2 |
| bỏ hẳn phép khớp nửa tên (`Canon`) | 1 |
| `Equals` → `StartsWith` trong `Canon` | 1 |
| bỏ dấu nháy cong khỏi `Flat()` | 1 (test viết thêm sau khi thử phá lần đầu **không đỏ**) |
| `FormulaFor` đoán bừa khi không biết cấu trúc | 1 |
| lấy công thức từ model thay vì từ bảng | 1 |
| một dòng trong `Grammar` thiếu công thức | 2 |
| nhận bừa mọi nhãn vai | 1 |
| dùng `Flat` thay `Soft` để tìm chỗ | 1 |
| tìm lại mẩu từ đầu câu | 2 |
| thêm một nhãn không có trong công thức nào | 1 |
| `GlossFor` đoán nghĩa cho nhãn lạ | 1 |
| bỏ `Parts` khỏi phép kiểm "không nói được gì" | 1 |

⚠️ **Chốt dấu nháy cong lúc đầu KHÔNG có test nào giữ** — thử phá mới lộ ra, và đó cũng là
lúc phát hiện `’` và `'` chưa bao giờ được gom về một.

## Giọng đọc tiếng Anh bằng model chạy TẠI MÁY — `/api/english/voice`, 2026-12-04

Kokoro (`kokoro-v1.0.onnx`, 82M tham số) chạy ngoài Docker qua `tools/kokoro-server.py`;
API chỉ là đường ống. `GET /api/english/voice` hỏi trạng thái, `POST /api/english/voice/speak`
đọc một câu và trả về **byte WAV**.

### Vì sao tồn tại: HẠN MỨC, không phải chất giọng

Gemini TTS (hàm `api/speak.js` bên app) nghe tự nhiên nhưng đo thật 2026-12-04 trên bậc
miễn phí: **10 lượt mỗi NGÀY cho mỗi model**, hai model TTS là **20 đoạn tiếng một ngày** —
đúng bằng một bài học 20 dòng. Còn `speechSynthesis` trên laptop này chỉ có ba giọng SAPI
đời cũ (David / Mark / Zira), đúng cái "đọc liền liền không tự nhiên" đã than.

Kokoro tại máy **không có hạn mức**. Đo thật trên laptop này:

| | Số đo |
|---|---|
| Nạp model | **1,00s**, một lần lúc khởi động |
| Mỗi câu | **~0,7-1,2s** (744ms cho 1,96s tiếng; 851ms cho 2,26s tiếng) |
| Nhanh hơn thực | **2,6-2,9 lần** |
| Định dạng | WAV 24 kHz mono 16-bit — **y hệt Gemini trả về**, nên client không phải đổi gì |

⚠️ **Chỗ "nhanh hơn thực" mới là thứ làm nên cả thiết kế bên client.** Câu sau sinh xong
*trước khi* câu trước ngưng, nên app đọc cả bài **sinh tiếng ngay trong lúc đọc** và không
có khoảng im nào — khác hẳn đường Gemini (~4s/câu, phải tải sẵn cả bài trước).

### Cấu hình

| Biến | Mặc định | |
|---|---|---|
| `Kokoro__Url` | **rỗng** | trống = tắt hẳn, API chạy y như trước |
| `Kokoro__CallTimeoutMs` | `15000` | rộng gấp hơn mười lần số đo |
| `Kokoro__Speed` | `0.95` | khớp `RATE` của giọng máy bên app |

⚠️ **`Kokoro__Url` KHÔNG phải `Media__TtsUrl`.** Cái kia ở cổng 5050 là **giọng Adam** —
một bản clone giọng **tiếng Việt** dựng cho video marketing. Đưa câu tiếng Anh vào đó thì
chữ được phát âm theo luật tiếng Việt, nghe méo; đã hỏng đúng vậy một lần (xem CLAUDE.md
của app, mục 2026-11-13). Hai đường khác nhau, khác cổng, khác tên — đừng gộp.

⚠️ **Máy chủ đọc nghe ở `127.0.0.1`, đừng mở ra `0.0.0.0`.** Cùng chuyện đã đo cho Ollama:
Docker Desktop trên Windows chuyển tiếp `host.docker.internal` bằng một proxy chạy **trên
máy thật**, nên nó nối vào loopback được. Đo thật từ trong một container, trong khi máy đọc
đang gắn `127.0.0.1:5055`:

```
GET  http://host.docker.internal:5055/health -> {"ok": true, "model": "kokoro-v1.0.onnx", ...}
POST http://host.docker.internal:5055/speak  -> http=200 type=audio/wav bytes=129068
```

### ⚠️ Dựng lại container để nhận biến mới — và PHẢI kiểm `/health` sau đó

Watchtower dựng lại container với **đúng cấu hình cũ** mà container đang có, nó không đọc
lại `docker-compose.yml`. Nên một biến môi trường mới chỉ vào máy bằng lệnh compose:

```
docker compose -f C:\Packing\StoreCheckingApi\docker-compose.yml up -d --no-deps api
```

⚠️ **Lệnh này đo thật ngày 2026-12-04 thì để container ở trạng thái `Created` mà KHÔNG
chạy**, và in thêm một dòng `no such service: db` sau khi đã `Recreated`. API chết hẳn
(mọi lời gọi 502) tới khi:

```
docker start storechecking-api
```

Vì vậy **sau lệnh compose phải hỏi `/health`**, đừng tin dòng "Recreated". Trên máy này
`keep-backend-up.ps1` cũng tự dựng lại trong vòng 5 phút, nhưng một máy không có vòng canh
đó thì API nằm chết mà không có gì báo.

### `keep-backend-up.ps1` nay canh luôn máy đọc

`Invoke-VoiceCheck` hỏi `http://127.0.0.1:5055/health`, không trả lời thì bật lại bằng
`Start-Process -WindowStyle Hidden`, log ở `%LOCALAPPDATA%\storechecking-kokoro.log`.

Gộp vào vòng canh đang có thay vì thêm một lối tắt Startup thứ hai: cùng một luật "máy bật
thì nó trả lời", mà một lối tắt nữa là một thứ nữa để quên cài trên máy sau.

- ⚠️ **Hỏi `/health`, đừng tìm tiến trình python.** Một tiến trình còn sống mà model chưa
  nạp xong thì chưa đọc được, và "có tiến trình" sẽ gọi đó là bình thường.
  Thêm một lý do nữa, đo thật: **một máy đọc hiện ra thành HAI tiến trình python**, vì
  `C:/Packing/tts/Scripts/python.exe` chỉ là shim của venv, nó chạy tiếp
  `C:/Python312/python.exe` (tiến trình con) và chính con mới giữ cổng 5055 cùng ~550MB
  model. Nhìn danh sách tiến trình thì tưởng có hai máy chủ đang tranh cổng; tắt "cái dư"
  là tắt luôn máy đọc. Kiểm cha-con bằng `ParentProcessId` trước khi tắt bất cứ cái nào.
- ⚠️ **Hỏng ở phần máy đọc KHÔNG được chạm tới phần container** (try/catch riêng trong vòng
  lặp). App còn giọng của máy để lùi về nên không đọc được là chuyện nhỏ; API chết là cả
  app chết.
- ⚠️ **Sửa file script thì phải khởi động lại vòng canh** — PowerShell đọc cả file một lần
  lúc chạy, nên tiến trình đang chạy giữ bản cũ mãi. Khởi động lại bằng chính
  `wscript.exe "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\storechecking-backend.vbs"`.
- Ollama thì **không cần canh**: nó tự đặt mục khởi động của riêng nó (khoá `Run` của
  HKCU *và* `Ollama.lnk` trong thư mục Startup) — đã kiểm.

### ⚠️ Vòng canh đó ĐÃ CHẾT, và không có gì canh nó — 2026-12-09

Người dùng báo: *"xin giọng AI không thành công. connection refused. lỗi này hay bị."*
Đo thật, không đoán:

| Đo gì | Ra gì |
|---|---|
| `GET /health` lúc 23:21 | `Could not connect to server` |
| Máy bật được bao lâu | **1043,8 giờ (43,5 ngày)** — không hề khởi động lại |
| Sự kiện ngủ/thức 2 ngày | **không có cái nào** — máy chưa hề ngủ |
| Tiến trình chạy `keep-backend-up.ps1` | **không còn cái nào** |
| Dòng cuối của `keepalive.log` **và** `kokoro.log` | **cùng 17:43:47** |
| Event log 17:47:57 | `Application Hang — The program python.exe … stopped interacting with Windows and was closed` |

Nên bức tranh là: máy đọc **treo** (không phải chết), Windows đóng nó, và vòng canh biến
mất cùng lúc đó. Từ đó tới khi có người đi tìm là **hơn 5 tiếng rưỡi** giọng AI tắt hẳn.

⚠️ **ĐO LẠI CẢ FILE LOG, và chỗ hỏng còn sâu hơn: `Invoke-VoiceCheck` CHƯA BAO GIỜ CHẠY
một lượt nào.** Câu đầu tôi viết ở đây — *"trong 5 ngày vòng canh chỉ ghi «Máy đọc đang
chạy» chứ chưa lần nào bật lại gì"* — **là sai**. Đọc cả `keepalive.log` (**5.226 dòng,
24 ngày**, 16/11 → 10/12) thì dòng `Máy đọc đang chạy` **đầu tiên trong cả file** là
2026-12-09 23:31:43, đúng lúc tôi khởi động lại vòng canh. Trước đó không một dòng nào về
máy đọc.

Lý do: **PowerShell đọc file script một lần lúc khởi động.** Vòng canh đó đã chạy 43 ngày,
tức là từ trước khi `Invoke-VoiceCheck` được thêm vào (04/12) — nên bản nằm trong bộ nhớ
của nó **không có phép kiểm máy đọc**. Sửa file script không chạm được vào một vòng đang
chạy.

Bằng chứng chéo trong cùng file log: dòng `Chạy sao lưu database hằng ngày` **có đủ** từ
26/11, nên vòng canh đó vẫn sống và vẫn làm việc — chỉ là làm theo bản cũ. Và container
chỉ phải dựng lại **một lần trong 24 ngày** (04/12 08:45), nên phần API thì ổn; chỗ hỏng
đúng là máy đọc.

Nên câu trả lời cho *"lỗi này hay bị"* là: **giọng AI chưa từng có ai canh kể từ ngày nó
ra đời.** Máy đọc được bật bằng tay, lần nào nó chết thì không có gì bật lại, và người
dùng là thứ duy nhất phát hiện ra.

⚠️ **Hai bài học, và cái thứ hai mới là cái đã tốn 5 ngày:**

- **Một cơ chế dự phòng chưa bao giờ chạy thì chưa phải là cơ chế dự phòng** — nó chỉ là
  một dòng log làm người đọc an tâm.
- **Sửa script KHÔNG sửa được tiến trình đang chạy.** Mọi lần sửa `keep-backend-up.ps1`
  phải kèm một lần khởi động lại vòng canh; không thì phần vừa sửa nằm trên đĩa mà không
  ai chạy nó, và `git log` đọc ra như đã sửa xong. Tác vụ theo lịch bỏ hẳn cái bẫy này, vì
  mỗi lượt là một tiến trình MỚI đọc lại file.

⚠️ **Phép đo đầu tiên của tôi cho ca này cũng sai, và sai hai lần** — ghi ra đây vì cùng
một loài với mấy lần "0 đỏ thì nghi phép đo trước":

- Lần đầu tôi tra log bằng `-like '*Máy đọc không trả lời*'` nhưng gõ `lỏi` thay vì `lời`,
  nên nó báo "không có lần nào" trong khi dòng đó nằm ngay trong đuôi file. **Một phép
  tra ra 0 kết quả trong khi bạn vừa nhìn thấy kết quả thì lỗi ở phép tra.** Cách chắc ăn
  là **không gõ chữ có dấu**: nhóm theo chính nội dung dòng (`Group-Object`) rồi đọc, thay
  vì tự gõ lại mẫu khớp.
- Script `.ps1` do Bash ghi ra là UTF-8 **không BOM**, mà PowerShell 5.1 đọc `.ps1` theo
  ANSI — chữ có dấu thành rác và nó **lỗi cú pháp** chứ không chỉ hiện sai. Ghi kèm BOM
  (`utf-8-sig`) là xong.

Ba thứ sửa, mỗi thứ cho một chỗ hỏng khác nhau:

**1. `Stop-StaleVoice` — ca TREO, khác hẳn ca chết.** `/health` im mà tiến trình còn sống
nghĩa là treo, và một máy đọc treo **vẫn giữ cổng 5055**. Nên máy đọc mới không bind được,
chết ngay, để lại đúng cái treo cũ — vòng canh sẽ bật lại mãi mãi mà **không bao giờ đọc
được câu nào**, và log mỗi lượt vẫn ghi "đang bật lại" nên nhìn như nó đang làm việc.

⚠️ Khớp theo **dòng lệnh** (`*kokoro-server.py*`), đừng tắt mọi `python.exe`: máy này còn
**giọng Adam** (một `server.py` khác, cổng 5050) đang chạy, tắt nó là hỏng phần video
marketing. Khớp tên file bắt đúng **cả hai** tiến trình của máy đọc — shim của venv và
tiến trình con thật — vì dòng lệnh của cả hai đều có tên đó. Đo thật: PID 11676 (shim) +
PID 33808 (**507 MB**, chính nó giữ model).

**2. Bật rồi phải HỎI LẠI mới dám nói là đã bật.** Trước đây ghi "Đã bật máy đọc" ngay sau
`Start-Process`, mà cái đó chỉ nghĩa là tiến trình đã sinh ra — không nghĩa là nó bind
được cổng hay nạp nổi model. Một dòng log như vậy trong khi máy đọc vừa chết là dòng log
tệ nhất có thể: nó đẩy người đi sửa sang chỗ khác. Nay chờ `/health` tối đa 20s rồi mới
nói, và nói luôn lên sau mấy giây.

**3. `install-backend-watch.ps1` — chuyển người canh thành TÁC VỤ CỦA WINDOWS.** Đây mới
là chỗ sửa gốc. `-Loop` là **một tiến trình `while($true)` sống trong phiên người dùng, và
không có gì canh chính nó** — nó chết là mọi thứ dưới nó chết theo, âm thầm. Tác vụ theo
lịch thì mỗi lượt là một tiến trình sống vài giây rồi thoát: một lượt treo hay bị giết thì
**lượt sau vẫn chạy**, vì phần giữ nhịp nằm ở Task Scheduler chứ không nằm trong mã của ta.

```
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Packing\StoreCheckingApi\tools\install-backend-watch.ps1
```

- **Không cần quyền quản trị**: tác vụ chạy bằng token tương tác của chính người đang đăng
  nhập, nên không phải lưu mật khẩu.
- ⚠️ **Phải qua `check-backend-once.vbs`, đừng gọi `powershell.exe` thẳng từ tác vụ.** Tác
  vụ chạy bằng token tương tác, mà `powershell.exe -WindowStyle Hidden` **vẫn nhảy cửa sổ
  một nhịp** — hai phút một cái nhảy thì tác vụ sẽ bị tắt đi bằng tay, rồi mọi thứ quay về
  như cũ. Đúng lý do mà lối tắt Startup cũ cũng dùng VBS.
- ⚠️ **Hai trigger, không phải một.** Chỉ `LogonTrigger` thì trên máy **đang** đăng nhập —
  tức là ngay lúc cài — nó không chạy gì cho tới lần đăng nhập sau, và người cài tưởng đã
  xong. Nên có thêm `TimeTrigger` với `StartBoundary` ở quá khứ và `Repetition` không có
  `Duration`: chạy ngay rồi lặp mãi.
- ⚠️ **Chỉ gỡ lối tắt Startup cũ SAU KHI `schtasks` trả về 0.** Gỡ trước mà đăng ký hỏng
  thì máy không còn gì canh cả — tệ hơn hẳn trước khi làm gì. Và gỡ bằng cách **đổi tên
  sang `.disabled`**, không xoá: `-Remove` chỉ cần đổi tên trở lại.
- **Hai phút thay vì năm.** Mỗi lượt chỉ là một `GET /health` cộng hai lệnh docker nên rẻ;
  còn con số đó CHÍNH LÀ cửa sổ tối đa mà giọng AI im sau khi máy đọc chết, và đo thật thì
  người dùng gặp đúng cửa sổ đó. Mặc định của `-IntervalMinutes` cũng đã hạ xuống **2**,
  nên lối tắt Startup (không truyền tham số) được hưởng luôn — dùng được ngay mà không
  phải cài tác vụ.
- ⚠️ **Đừng chạy cả hai cơ chế cùng lúc.** `Invoke-Check` có file lock, nhưng
  `Invoke-VoiceCheck` **không** — hai lượt song song là hai máy đọc cùng tranh cổng 5055.
  Vì vậy script tắt vòng canh `-Loop` đang chạy ngay sau khi đăng ký xong.

### Đã thử thật một lần phục hồi — 2026-12-10

Đúng bài học ngay trên: một cơ chế dự phòng chưa chạy thì chưa phải là cơ chế dự phòng.
Nên lần này nó được cho chạy thật, **đúng đường mà tác vụ theo lịch sẽ dùng**:

| Bước | Ra gì |
|---|---|
| Phép chọn của `Stop-StaleVoice` | bắt đúng **2** tiến trình máy đọc (PID 11676 shim + 33808 thật), **để yên cả 2 tiến trình giọng Adam** |
| Giết máy đọc | `/health` im |
| Chạy một lượt kiểm | log: `Máy đọc không trả lời — đang bật lại.` → `Đã bật máy đọc, lên sau 1s.` |
| Hỏi lại `/health` | **HTTP 200** |
| Sinh tiếng thật sau đó | 103.468 byte RIFF/WAVE 24 kHz mono 16-bit, 2,15s tiếng trong **921 ms** (nhanh hơn thực 2,3 lần) |

⚠️ Phép thử này phải **khởi động lại vòng canh trước**, nếu không nó vẫn chạy bản script
cũ trong bộ nhớ — chính cái bẫy vừa ghi ở trên, và lần đầu tôi gần như dính lại.

### Tác vụ theo lịch: đã cài và đã tự phục hồi một lần — 2026-12-10

Cài xong thì phải thử bằng cách **giết máy đọc rồi KHÔNG can thiệp gì** — nếu tự đi bật
lại thì phép thử chỉ chứng minh chính mình, không chứng minh tác vụ.

| Đo gì | Ra gì |
|---|---|
| `schtasks /query` | `Status: Ready`, `Next Run Time` cách 2 phút |
| Tiến trình `-Loop` còn lại | **0** |
| Lối tắt Startup cũ | đã đổi tên thành `.disabled` (`-Remove` đổi lại được) |
| Giết máy đọc lúc 07:20:57 | `/health` im |
| **Không làm gì cả** | 07:21:06 log ghi `Máy đọc không trả lời — đang bật lại.` → 07:21:08 `Đã bật máy đọc, lên sau 1s.` |
| `/health` hỏi lại | **lên sau 15 giây**, không ai can thiệp |
| Đọc thử một câu | 75.820 byte trong 692 ms |

Nên cửa sổ tối đa mà giọng AI im sau khi máy đọc chết nay là **~2 phút**, và thứ giữ nhịp
đó nằm ở Task Scheduler chứ không nằm trong mã của ta.

### Máy chủ đọc: ba chốt

- ⚠️ **Danh sách giọng CHỈ CÓ tiếng Anh.** Model có **54 giọng** nhưng phần lớn là tiếng
  khác (`ef_`/`em_` Tây Ban Nha, `ff_` Pháp, `hf_`/`hm_` Hindi, `if_`/`im_` Ý, `jf_`/`jm_`
  Nhật, `pf_`/`pm_` Bồ, `zf_`/`zm_` Trung). File này gọi `create(..., lang='en-us')` nên
  một câu tiếng Anh đọc bằng giọng Nhật là **đúng cái lỗi đã gặp với giọng Adam**. Lọc còn
  **28 giọng** (`af_`/`am_` Mỹ, `bf_`/`bm_` Anh). Lọc ở máy chủ chứ không ở client: phép
  kiểm tên giọng trong `/speak` đọc chính danh sách này, nên một cái lọc vừa cắt bớt ở chỗ
  chọn vừa **từ chối** ở chỗ gọi.
- ⚠️ **Model nạp MỘT LẦN rồi giữ** (gọi `load()` trước `serve_forever`). Nạp mất ~1 giây;
  nạp lại mỗi request là tăng gấp đôi thời gian chờ mỗi câu cho một việc không cần làm lại.
- ⚠️ **Một lúc chỉ sinh MỘT câu (`LOCK`).** Phiên ONNX không hứa là gọi song song được an
  toàn, và máy này chỉ có một CPU — hai câu cùng lúc không nhanh hơn, chỉ thêm chỗ để vỡ.

### `KokoroVoice`: hai chốt

- ⚠️ **Kiểm đúng là WAV trước khi chuyển tiếp** (`wav.Length >= 44` và 4 byte đầu là
  `RIFF`). Một thân rỗng hay một trang lỗi HTML mà cứ chuyển tiếp thì client phát ra **im
  lặng** — nhìn y như câu bị bỏ qua, và không có gì báo. Có test; phá ra 1 đỏ.
- ⚠️ **Lý do của máy chủ đọc đi THẲNG ra client**, không bị gói lại thành một mã số. Câu
  của nó nói đúng việc cần làm ("không có giọng …", "câu dài quá 600 ký tự"), còn "lỗi 502"
  thì không. Có test; phá ra 1 đỏ.
- ⚠️ **`ok: false` ở `/health` nghĩa là máy chủ đã lên nhưng model CHƯA nạp xong** — chưa
  đọc được. Gộp nó vào "gọi tới được" thì client bày nút đọc ra rồi lời gọi đầu hỏng, mà
  nó chỉ cần chờ thêm một giây. Cửa sổ đó có thật mỗi lần máy chủ đọc vừa khởi động (1,00s).
  Có test; phá ra 1 đỏ.

### Endpoint: cùng cách trả lời với `ai/grade`

400 cho request sai (**kiểm thân request TRƯỚC khi nhìn cấu hình**), 503 khi chưa bật
(`thiếu Kokoro__Url`), 502 khi thứ phía sau hỏng. `GET /api/english/voice` **không bao giờ
trả lỗi** — "không gọi tới được" là một câu trả lời hợp lệ mà client cần.

⚠️ **KHÔNG có mức chặn độ dài câu ở API.** Máy chủ đọc đã có mức của chính nó (600 ký tự)
và nó mới là bên biết model chịu được bao nhiêu. Đặt thêm một con số ở đây là hai mức chặn
cho cùng một việc, rồi hai câu báo lỗi khác nhau cho cùng một nguyên nhân. Có test; thêm
một mức chặn vào là 1 đỏ.

⚠️ **`voices` luôn là một MẢNG, kể cả rỗng — không phải `null`.** Client lặp qua nó để vẽ ô
chọn; một lần trả `null` là chỗ đó ném lỗi ngay khi mở bài, mà lỗi đó chỉ xảy ra trên máy
chưa bật máy đọc — đúng cái máy mà người viết code không ngồi trước. Có test; phá ra 1 đỏ.

### ⚠️ `StringContent`, KHÔNG phải `PostAsJsonAsync` — gửi chunked là câu tới tay model RỖNG

`JsonContent` không biết trước độ dài nên `HttpClient` gửi `Transfer-Encoding: chunked`, mà
`http.server` của Python **chỉ đọc đúng `Content-Length`**. Thân request tới tay máy đọc là
rỗng, và nó trả về `khong co cau nao de doc` — nhìn như lỗi của app chứ không như lỗi truyền
tin, nên là loại hỏng mất nhiều thời gian nhất để lần ra.

⚠️ **Lỗi này chỉ lộ ra khi chạy qua máy đọc THẬT.** Đo thật bằng cách thử phá (đổi lại
thành `PostAsJsonAsync`):

| Bộ test | Kết quả |
|---|---|
| `EnglishVoiceRealModelTests` (máy đọc thật) | **2 đỏ** |
| `EnglishVoiceLiveTests` (máy đọc giả bằng Kestrel) | **0 đỏ — xanh hết** |

Kestrel đọc chunked bình thường nên máy chủ giả **không bao giờ** thấy. Đây là lý do có cả
hai lớp test, không phải một.

Máy chủ đọc nay cũng **nói thẳng ra** khi gặp `Transfer-Encoding: chunked` (400 kèm "đặt
Content-Length đi") thay vì im lặng đọc ra thân rỗng.

### Đo thật

**326/326** contract test trên PostgreSQL thật (thêm 13: 6 cho trạng thái "chưa bật", 5
cho `EnglishVoiceLiveTests`, 2 cho `EnglishVoiceRealModelTests`).

⚠️ **`[VoiceFact]` tự bỏ qua khi không có máy đọc nào đang chạy** — cùng luật với
`[DbFact]`: không có phép bỏ qua này thì cả bộ test đỏ trên CI và trên mọi máy chưa dựng
Kokoro, mà một lần đỏ như vậy nghĩa là hai chuyện hoàn toàn khác nhau. Đã kiểm cả hai
nhánh: máy đọc chạy → **2 passed**; tắt máy đọc → **2 skipped**, không đỏ. Nó hỏi
**một lần** cho cả lần chạy (`Lazy`), vì mỗi test một lần hỏi là mỗi test một lần chờ hết
hạn trên máy không có máy đọc.

⚠️ **`EnglishVoiceLiveTests` dựng một máy chủ đọc GIẢ bằng Kestrel trên cổng loopback tự
chọn**, rồi trỏ `KokoroOptions` vào đó qua `WithWebHostBuilder`. Phải có lớp này vì hai
chốt quan trọng nhất của đường ống — "thân không phải WAV" và "lý do đi thẳng ra client" —
**không thể** kiểm bằng trạng thái `Kokoro__Url` rỗng. Cổng 0 chứ không phải cổng cố định:
đặt cứng là test hỏng ngẫu nhiên trên máy đang có thứ khác nghe ở đó.

**Sáu chốt đã thử phá, mỗi cái đúng 1 đỏ:** bỏ phép kiểm RIFF, gói lý do lại thành mã số,
coi `ok:false` là gọi tới được, kiểm cấu hình trước thân request, API tự đặt thêm mức chặn
độ dài, và trả `voices: null` khi rỗng.

Đã đo qua **model thật**: controller → `KokoroVoice` → Kokoro đang chạy, ra WAV thật
(`RIFF`/`WAVE`, 24 kHz, 1 kênh, 16 bit, >20 KB) kèm `X-Tts-Voice` và `X-Tts-Ms` > 0; và một
tên giọng **có thật trong model nhưng là tiếng Nhật** (`jf_alpha`) bị **từ chối** đúng như
luật danh sách đóng.

Chưa đo được đúng một mắt: lời gọi từ **container đang chạy** (chứ không phải host test)
tới máy đọc, qua endpoint này — nó đứng sau đăng nhập nên cần token của người dùng. Hai nửa
của chính mắt đó thì đã đo: controller + `KokoroVoice` + model thật (ngay trên), và
container → máy đọc thật (curl từ trong container, bảng số ở trên).

## Việc chưa xong, không thuộc giai đoạn nào

- [ ] **Lỗi JWT "issued at future"** bên Supabase vẫn chưa tìm ra nguyên nhân. API .NET
      đã đặt `ClockSkew = 60s` nên tính năng nào chuyển sang đây là hết lỗi — nhưng gốc
      rễ thì vẫn chưa rõ.
- [x] ~~Angular còn 3 migration Supabase chưa chạy~~ — **không còn cần**. Cả ba
      (`migration-work-calendar.sql`, `migration-work-month-notes.sql`,
      `migration-speaking-saved.sql`) đều thuộc bảng nay đã sang NAS, và schema bên NAS
      dựng từ `db/*.sql` chứ không từ mấy file đó. Giữ lại trong repo Angular như dấu vết
      lịch sử.
