-- ============================================================
--  Lưu kết quả sửa sai của phần luyện gõ.
--
--  Người học gõ câu tiếng Anh của mình vào bài học hoặc đề luyện dịch, bấm chấm bằng AI,
--  và nhận lại CÂU CỦA MÌNH ĐÃ SỬA kèm lý do sai. Thứ đáng giữ chính là cái đó: sai ở
--  đâu và sửa thành gì. Không giữ thì mỗi lần chấm xong là xong, không còn gì để ôn và
--  cũng không nhìn ra mình hay sai cái gì.
--
--  Vì sao nằm ở database chứ không phải localStorage: cùng lý do với dấu "đang học" ở
--  db/023 và thứ tự ghi chú ở db/017. Gõ bài trên điện thoại lúc rảnh rồi ôn lại trên PC
--  là cách dùng thật; danh sách lỗi chỉ nằm ở một máy thì vô dụng đúng lúc cần. Và bản
--  thân bài học vốn đã phải gọi API mới có nên không thêm ràng buộc nào.
-- ============================================================

create table if not exists public.english_attempts (
  id         uuid        not null default gen_random_uuid(),
  user_id    uuid        not null,

  -- ⚠️ `on delete set null`, KHÔNG phải cascade. Xoá một bài học không được xoá lịch sử
  -- lỗi của mình: hai thứ khác nhau hẳn. Người ta xoá bài vì đã học xong hoặc dán lại
  -- bản mới, chứ không phải để quên mình từng sai gì. Cascade ở đây là một nút "xoá sạch
  -- phần ôn tập" nằm ẩn trong nút Xoá bài, không có gì báo trước.
  topic_id   uuid            references public.english_topics(id) on delete set null,

  -- ⚠️ Chép lại TÊN BÀI, cố ý trùng lặp dữ liệu.
  --
  -- Nhờ nó mà dòng ôn tập vẫn nói được "câu này ở bài nào" sau khi bài đã bị xoá — lúc
  -- `topic_id` đã thành null và không còn gì để join tới. Đổi tên bài thì dòng cũ giữ tên
  -- cũ, và đó là điều đúng: nó ghi lại hoàn cảnh lúc làm bài, không phải trạng thái hiện
  -- tại của bài.
  topic_title text       not null default '',

  -- Một bản chụp đủ để tự đứng một mình, không cần quay lại bài gốc.
  --
  -- ⚠️ KHÔNG trỏ vào `english_lesson_lines`. Hai lý do, cái nào cũng đủ: (1) phần luyện
  -- gõ đánh số câu theo CHỈ SỐ chứ không theo id dòng, vì đề luyện dịch cũ cắt ra từ MỘT
  -- dòng `para` nên mọi câu trong đó chung một id; (2) sửa bài là mọi dòng bị thay sạch
  -- (PUT /topics/{id} ghi lại toàn phần), nên một id dòng trỏ tới chỗ nào đó chỉ còn là
  -- may rủi. Bản chụp thì sửa bài, xoá bài, dán lại bài đều không chạm tới.
  vi         text        not null,         -- đề: câu tiếng Việt
  reference  text        not null,         -- câu mẫu trong bài
  answer     text        not null,         -- câu người học tự gõ
  fixed      text        not null default '',  -- câu của họ đã được sửa lỗi
  note       text        not null default '',  -- sai ở đâu, vì sao (tiếng Việt)

  -- ⚠️ Chỉ giữ điểm của AI, KHÔNG giữ phần trăm giống câu mẫu tính tại máy.
  --
  -- Con số kia nói về mức giống chữ, mà đo thật thì một bản dịch đúng nhưng diễn đạt khác
  -- ra 50% còn một câu sai trật tự từ ra 60% — bày nó ra trong danh sách ôn tập là mời
  -- người học tin vào một con số đã biết là không nói đúng điều gì. Nó cũng tính lại được
  -- bất cứ lúc nào từ `reference` + `answer`.
  ok         boolean     not null default false,  -- có truyền đạt đúng ý không
  score      integer     not null default 0,      -- 0-100 về nội dung và ngữ pháp

  created_at timestamptz not null default now(),

  constraint english_attempts_pkey primary key (id),
  constraint english_attempts_score_range check (score between 0 and 100)
);

-- Danh sách ôn tập là "mới nhất trước". Thêm `id` vào vì `created_at` KHÔNG duy nhất:
-- now() là thời điểm transaction, mà cả bài được ghi trong một transaction nên mọi dòng
-- của một lần chấm trùng nhau đúng từng micro-giây. Trùng thì thứ tự không xác định và
-- trang 2 lặp lại dòng của trang 1.
create index if not exists english_attempts_user_time_idx
  on public.english_attempts (user_id, created_at desc, id desc);

create index if not exists english_attempts_topic_idx
  on public.english_attempts (topic_id);

-- ------------------------------------------------------------
--  Vì sao KHÔNG có ràng buộc chống trùng.
--
--  db/019 chốt rằng "trừ tồn hai lần là lỗi database, không phải luật ai đó phải nhớ".
--  Ở đây cố ý làm khác, và chỗ khác nhau là HẬU QUẢ: trừ tồn hai lần là một con số sai
--  lặng lẽ, không dấu vết, không lấy lại được. Một dòng ôn tập trùng thì nhìn thấy ngay
--  trên danh sách và xoá được bằng một nút.
--
--  Đổi lại, lưu lại cùng một câu đã sửa lần hai là chuyện CÓ ÍCH chứ không phải rác: nó
--  cho thấy lần trước sai thế nào và lần này đã sửa ra sao. Chặn trùng là mất đúng cái
--  đó. Phía client cũng đã không gửi lại câu nào không đổi từ lần chấm trước.
-- ------------------------------------------------------------
