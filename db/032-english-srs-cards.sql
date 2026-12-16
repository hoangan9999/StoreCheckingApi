-- ============================================================
--  Flashcards theo khoảng cách tăng dần (SRS) — một dòng cho mỗi thẻ của mỗi người.
--
--  Đây là bảng ĐẦU TIÊN trong phần tiếng Anh giữ *lịch*, không giữ *log*. Khác hẳn
--  db/029 (một dòng cho mỗi lần trả lời) và db/028 (một bản chụp cho mỗi lần sửa sai):
--  ở đây cái cần biết là "hôm nào thì cho xem lại thẻ này", tức là MỘT trạng thái hiện
--  tại cho mỗi thẻ, không phải một chuỗi sự kiện.
--
--  ⚠️ Vì vậy nó KHÔNG dùng được cách gộp của db/029, và cũng không cần: hai máy cùng ôn
--  một thẻ lúc mất mạng thì lấy bản ôn SAU là đúng — lịch là trạng thái, không phải số
--  đếm. Cột `reviewed_at` là thứ quyết, và client gửi nó lên chứ không để máy chủ đoán.
-- ============================================================

create table if not exists public.english_srs_cards (
  user_id      uuid        not null,

  -- ⚠️ Khoá là NỘI DUNG thẻ đã chuẩn hoá, KHÔNG phải id của dòng bài học.
  --
  -- `PUT /topics/{id}` thay sạch mọi dòng (xem db/028), nên một id dòng lưu lại chỉ còn
  -- là may rủi: dán lại bài là mọi thẻ mất hết lịch sử ôn và quay về ngày đầu. Khoá theo
  -- nội dung thì sửa bài, dán lại bài, đổi tên bài đều không chạm tới lịch.
  --
  -- Client sinh khoá (hạ chữ thường, bóp khoảng trắng của mặt trước). Máy chủ không tự
  -- tính lại: phép chuẩn hoá nằm ở client, và hai bản của cùng một phép chuẩn hoá là hai
  -- chỗ để trôi.
  card_id      text        not null,

  -- ⚠️ BẢN CHỤP nội dung thẻ, trùng lặp có chủ đích — cùng lý do với `topic_title` ở
  -- db/028. Nhờ nó mà một thẻ vẫn ôn được sau khi bài gốc đã bị xoá hay dán đè; nếu chỉ
  -- giữ khoá thì tới hôm đến hạn, thẻ không còn mặt nào để hiện.
  front        text        not null,
  back         text        not null,

  -- Bài nào, chỉ để hiện cho biết. Rỗng là thẻ của một bài đã xoá.
  topic_title  text        not null default '',

  -- Khi nào cho xem lại. Đây là cột cả tính năng xoay quanh.
  due          timestamptz not null,

  -- Khoảng cách hiện tại, tính bằng ngày. 0 nghĩa là "học lại trong phiên này".
  interval_days int       not null default 0,

  -- ⚠️ Hệ số dễ, nhân 1000 và lưu bằng SỐ NGUYÊN.
  --
  -- SM-2 dùng số thực (2.5, 1.3…). Lưu `double precision` thì hai máy cộng dồn sai số
  -- khác nhau và cùng một chuỗi câu trả lời ra hai cái lịch hơi lệch nhau — không sai đủ
  -- để ai thấy, chỉ đủ để không bao giờ giải thích được. Số nguyên thì không có chuyện đó.
  ease         int         not null default 2500,

  reps         int         not null default 0,
  lapses       int         not null default 0,

  -- Lúc người học bấm, theo đồng hồ của máy họ. Đây là thứ quyết khi hai máy cùng gửi:
  -- bản ôn sau thắng. Khác `updated_at` đúng ở ca ôn lúc mất mạng rồi gửi lên sau hàng giờ.
  reviewed_at  timestamptz not null,
  updated_at   timestamptz not null default now(),

  -- ⚠️ Một thẻ cho mỗi người, nên khoá chính gồm `user_id` — cùng lý do đã ghi ở db/029:
  -- khoá chỉ có `card_id` thì hai người học cùng một cụm từ sẽ đụng nhau.
  constraint english_srs_cards_pkey primary key (user_id, card_id),
  constraint english_srs_cards_ease check (ease between 1300 and 3000),
  constraint english_srs_cards_interval check (interval_days >= 0)
);

-- Phép đọc chính: "hôm nay có thẻ nào tới hạn".
create index if not exists english_srs_cards_user_due_idx
  on public.english_srs_cards (user_id, due);
