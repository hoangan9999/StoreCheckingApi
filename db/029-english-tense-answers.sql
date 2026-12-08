-- ============================================================
--  Mỗi lần trả lời một câu Luyện thì, ghi một dòng.
--
--  Thống kê đúng/sai của từng câu là thứ quyết định THỨ TỰ ÔN ở lượt sau: câu sai nhiều
--  lên trước. Nằm ở một máy thôi thì thứ tự đó sai ngay khi đổi máy — luyện trên điện
--  thoại lúc rảnh rồi mở lại trên PC là cách dùng thật (cùng lý do với dấu "đang học" ở
--  db/023, thứ tự ghi chú ở db/017, và lịch sử sửa sai ở db/028).
--
--  ⚠️ GHI TỪNG LẦN TRẢ LỜI, không lưu hai con số đếm.
--
--  Nghe thì một bảng `(item_id -> đúng, sai)` là đủ và nhỏ hơn nhiều. Nhưng hai con số
--  đếm thì KHÔNG GỘP ĐƯỢC khi hai máy đều luyện lúc mất mạng: máy A thêm 5, máy B thêm 3,
--  bên nào gửi sau cũng chỉ còn một trong hai. Lấy `greatest()` thì mất 3 của máy B, lấy
--  bản gửi sau thì mất 5 của máy A — và mất kiểu nào cũng **không có gì báo**, chỉ là thứ
--  tự ôn lặng lẽ sai. Một dòng cho một lần trả lời thì cộng lại bao giờ cũng đúng, dù hai
--  máy gửi cách nhau mấy ngày.
--
--  Đổi lại là số dòng: 65 câu, luyện 50 câu một buổi, một năm khoảng 18 nghìn dòng. Không
--  đáng kể, và nhờ có log nên về sau muốn xem tiến bộ theo ngày thì dữ liệu đã nằm đó.
-- ============================================================

create table if not exists public.english_tense_answers (
  -- ⚠️ `id` do CLIENT sinh, và đó là chốt chống đếm hai lần.
  --
  -- Đường tới laptop hay chập (xem ghi chú Tailscale trong CLAUDE.md của app), nên ca
  -- "máy chủ đã ghi xong, phản hồi mất trên đường về" là chuyện sẽ xảy ra — và client
  -- buộc phải gửi lại, vì bỏ qua là mất hẳn. Khoá do client sinh làm lần gửi lại thành
  -- không-làm-gì. Chỗ này cố ý KHÁC ghi chú ở db/028 ("một dòng trùng thì nhìn thấy ngay
  -- và xoá được"): dòng ôn tập trùng thì đọc ra ngay trên danh sách, còn một lần trả lời
  -- bị đếm hai lần thì không hiện ở đâu cả, nó chỉ làm con số sai.
  id          uuid        not null,
  user_id     uuid        not null,

  -- Mã câu hỏi trong bộ đề, ví dụ 'pc-5'. ⚠️ KHÔNG có khoá ngoại: bộ đề nằm trong code
  -- của client (`tense.bank.ts`), không có bảng nào ở đây để trỏ tới. Đổi lại, xoá hay
  -- đánh số lại một câu trong bộ đề thì dòng cũ trỏ vào một mã không còn — client bỏ qua
  -- mã lạ, nên nó chỉ là thống kê của một câu không còn tồn tại.
  item_id     text        not null,

  -- Thì đúng của câu đó, ví dụ 'pres-cont'. Trùng lặp có chủ đích, giống `topic_title` ở
  -- db/028: nhờ nó mà phần "thì nào mình yếu nhất" vẫn cộng được sau khi bộ đề đã đánh số
  -- lại — lúc đó `item_id` không còn tra ra thì nào nữa.
  tense_id    text        not null,

  ok          boolean     not null,

  -- 'choose' (chọn 1 trong 4) hay 'type' (tự gõ dạng). Giữ lại vì hai bậc khó khác nhau
  -- hẳn: sai khi tự gõ không nói cùng một điều với sai khi chọn giữa bốn đáp án.
  mode        text        not null default 'choose',

  -- Lúc người học bấm, theo đồng hồ của máy họ. Khác `created_at` đúng ở ca luyện lúc mất
  -- mạng: dòng được gửi lên sau đó hàng giờ, mà thứ cần biết là lúc trả lời.
  answered_at timestamptz not null,
  created_at  timestamptz not null default now(),

  -- ⚠️ Khoá chính gồm `user_id`, không phải `id` một mình.
  --
  -- Không phải vì sợ hai uuid trùng nhau. Là vì nếu một bản client có lỗi và sinh ra khoá
  -- không ngẫu nhiên (một hằng số, một số đếm), thì với khoá chỉ có `id`, người thứ hai
  -- gửi lên sẽ đụng dòng của người thứ nhất và nhận một lỗi 500 không giải thích được.
  -- Thêm `user_id` vào thì mỗi người một không gian khoá riêng, hỏng cũng chỉ hỏng của
  -- mình.
  constraint english_tense_answers_pkey primary key (user_id, id),
  constraint english_tense_answers_mode check (mode in ('choose', 'type'))
);

-- Phép cộng chính: đúng/sai của từng câu cho một người.
create index if not exists english_tense_answers_user_item_idx
  on public.english_tense_answers (user_id, item_id);

-- Cho phần xem theo thời gian về sau, và cho việc dọn dòng quá cũ nếu có ngày cần.
create index if not exists english_tense_answers_user_time_idx
  on public.english_tense_answers (user_id, answered_at desc);
