-- ============================================================
--  Thống kê đúng/sai của SÁU tab TOEIC (Part 1, 2, 3-4, 5, 6, 7) — thêm một cột `part`
--  vào bảng đã có, KHÔNG dựng bảng thứ hai.
--
--  ⚠️ Vì sao mở rộng chứ không thêm bảng mới.
--
--  Hai bảng gần giống nhau là hai bộ repository, hai service, hai cặp endpoint và hai
--  đường đồng bộ ở client — tức là mọi luật phải sửa hai chỗ, và chỗ quên sẽ là chỗ hỏng.
--  Repo này đã trả giá đúng chuyện đó một lần: phép kiểm hoà hợp số bị chép vào hai spec
--  rồi hai bản trôi khác nhau, mỗi bản bắt được những khung mà bản kia cho qua.
--
--  Mà hình dạng thì giống nhau THẬT, không phải ép cho giống: cả hai đều là "một lần trả
--  lời một câu, thuộc một nhóm". Ở tab Luyện thì nhóm là cái THÌ (`tense_id`); ở Part 5
--  nhóm là NHÁNH (từ loại, đại từ, liên từ…), ở Part 2 và Part 7 là DẠNG CÂU HỎI. Cùng
--  một vai trò, và cùng lý do phải chép vào từng dòng: nhờ nó mà phần "nhóm nào yếu nhất"
--  còn cộng được sau khi bộ đề đã đánh số lại.
--
--  ⚠️ Tên bảng vẫn là `english_tense_answers` dù giờ nó chứa cả câu Part 7. Đổi tên thì
--  sạch nghĩa hơn, nhưng `SchemaMigrator` so checksum và ném khi một file đã chạy mà nội
--  dung khác đi, nên việc đó kéo theo sửa entity, repo và cả lịch sử migration — rủi ro
--  thật để đổi lấy một cái tên. Ghi rõ ở đây còn hơn một lần đổi tên có thể hỏng.
--
--  ⚠️ Mặc định `'tense'` là thứ giữ cho CLIENT CŨ chạy nguyên. Bản app đang deploy không
--  biết cột này: nó POST không kèm `part` và GET `/tense-stats` không kèm query. Cả hai
--  rơi về `'tense'`, đúng thứ nó vẫn nhận. Cùng chốt với `GET /topics` mặc định
--  `kind = 'lesson'`.
-- ============================================================

alter table public.english_tense_answers
  add column if not exists part text not null default 'tense';

-- Danh sách ĐÓNG. Một `part` gõ sai thì dòng đó không bao giờ được cộng vào đâu cả, và
-- trên màn hình nó đọc ra là "chưa luyện câu này" — không có gì báo. Thà 400 ngay.
alter table public.english_tense_answers
  drop constraint if exists english_tense_answers_part;
alter table public.english_tense_answers
  add constraint english_tense_answers_part
  check (part in ('tense', 'p1', 'p2', 'p34', 'p5', 'p6', 'p7'));

-- Mọi lời gọi đọc thống kê đều lọc theo (user_id, part), nên đây là chỉ mục của chính
-- truy vấn đó. Không bỏ chỉ mục `(user_id, item_id)` cũ: nó phục vụ việc khác.
create index if not exists english_tense_answers_user_part
  on public.english_tense_answers (user_id, part);
