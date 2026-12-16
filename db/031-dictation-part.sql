-- ============================================================
--  Thêm phần `dict` (tab Chép chính tả) vào danh sách phần hợp lệ của db/030.
--
--  ⚠️ Vì sao nó là một PHẦN RIÊNG chứ không mượn `p2`/`p34`.
--
--  Câu đọc lên lấy từ chính bộ đề Part 2 và Part 3-4, nên mượn mã phần của chúng thì
--  không phải thêm gì cả. Nhưng hai việc đó đo HAI KỸ NĂNG khác nhau: "chọn đúng câu đáp"
--  và "nghe ra từng chữ". Gộp lại thì một người nghe tốt mà chép kém sẽ thấy thứ tự ôn
--  của tab Part 2 bị xáo theo lỗi chính tả của mình, và ngược lại — con số vẫn ra, chỉ là
--  nó trả lời một câu hỏi không ai đặt.
--
--  ⚠️ File này KHÔNG sửa db/030. `SchemaMigrator` so checksum và ném khi một file đã chạy
--  mà nội dung khác đi, nên mở rộng là tạo file số kế tiếp, không bao giờ sửa file cũ.
-- ============================================================

alter table public.english_tense_answers
  drop constraint if exists english_tense_answers_part;
alter table public.english_tense_answers
  add constraint english_tense_answers_part
  check (part in ('tense', 'p1', 'p2', 'p34', 'p5', 'p6', 'p7', 'dict'));
