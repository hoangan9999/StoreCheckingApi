namespace StoreChecking.Infrastructure.Ai;

/// <summary>
/// Cấu hình model chạy tại máy. Thiếu <see cref="Url"/> thì tính năng tắt, không làm hỏng
/// lúc khởi động — giống <c>FacebookOptions</c>.
/// </summary>
public sealed class AiOptions
{
    /// <summary>
    /// Địa chỉ máy chủ model, nhìn từ TRONG container.
    ///
    /// <para>Mặc định là <c>host.docker.internal</c> vì model chạy ngoài Docker, trên chính
    /// máy thật — y như giọng Adam ở cổng 5050, và đường đó đã được thử từ trong container
    /// rồi (xem <c>AdamVoice</c>).</para>
    ///
    /// <para>⚠️ <b>Model KHÔNG cần nghe ở <c>0.0.0.0</c> — cứ để <c>127.0.0.1</c>.</b> Nghe
    /// có vẻ ngược, vì trong container <c>host.docker.internal</c> ra <c>192.168.65.2</c>.
    /// Nhưng Docker Desktop trên Windows chuyển tiếp chỗ đó bằng một proxy chạy TRÊN MÁY
    /// THẬT, nên nó nối vào loopback của máy được. Đo thật từ trong container với Ollama
    /// đang gắn <c>127.0.0.1:11434</c>: <c>GET /</c> trả "Ollama is running" và
    /// <c>/api/tags</c> trả đúng danh sách model.</para>
    ///
    /// <para>Nên cứ để loopback: như vậy model <b>không hề mở ra mạng LAN</b>, mà vẫn gọi
    /// được từ container. Mở ra <c>0.0.0.0</c> chỉ thêm chỗ phơi ra mà không được gì.</para>
    /// </summary>
    public string Url { get; init; } = "";

    /// <summary>
    /// Model đem ra chấm, ghi rõ cả mức lượng tử hoá.
    ///
    /// <para>⚠️ <b>Phải chỉ định, KHÔNG tự chọn lấy model nào đang có.</b> Mỗi model chấm
    /// một kiểu; tự đổi model là lặng lẽ đổi chất lượng chấm mà không ai thấy. Thiếu đúng
    /// model này thì báo ra, không lấy cái khác thay.</para>
    /// </summary>
    public string Model { get; init; } = "qwen3.5:4b-q4_K_M";

    /// <summary>
    /// Cho model "suy nghĩ" trước khi trả lời hay không.
    ///
    /// <para>⚠️ <b>Mặc định TẮT, và đó là kết quả đo chứ không phải tiết kiệm bừa.</b> Trên
    /// máy này model 4B chỉ nhét được một phần vào VRAM (3,2 GiB dùng được) nên chạy
    /// ~12 token/giây. Bật suy nghĩ: chấm đúng cả ba câu thử nhưng mất <b>295 giây</b> cho
    /// ba câu — không ai chờ nổi. Tắt: ~4,3s/câu, đúng khoảng 3/4 số câu. Bật lên thì phải
    /// nâng cả <see cref="DeadlineMs"/>, không thì chỉ kịp chấm một câu rồi hết giờ.</para>
    /// </summary>
    public bool Think { get; init; }

    /// <summary>
    /// Hết giờ cho CẢ MẺ. Quá hạn thì trả về phần đã chấm kèm cờ báo còn sót, không hỏng cả mẻ.
    ///
    /// <para>⚠️ <b>60 giây, chọn theo số đo chứ không phải lấy tròn.</b> Đo thật một mẻ đầy
    /// 12 câu (<see cref="MaxItems"/>): <b>49,7 giây</b>, tức 4.142 ms/câu. Để 45 giây —
    /// con số mà <c>api/_gemini.js</c> dùng — thì một bài đủ 12 câu <b>luôn</b> về thiếu
    /// một câu, và người học phải bấm chấm lần hai cho đúng một câu.</para>
    ///
    /// <para>⚠️ Và nó phải NHỎ HƠN hạn chờ của client (90 giây, xem
    /// <c>LocalAiService.GRADE_TIMEOUT_MS</c>). Ngược lại là trình duyệt bỏ cuộc trước khi
    /// máy chủ kịp trả về phần đã chấm được — phần làm được một nửa không bao giờ hiện ra,
    /// trong khi máy chủ vẫn chạy nốt cho không ai xem. 60 so với 90 còn chừa 30 giây cho
    /// lời gọi cuối đang dở.</para>
    /// </summary>
    public int DeadlineMs { get; init; } = 60_000;

    /// <summary>Hết giờ cho MỘT câu. Lần gọi đầu còn phải nạp model vào bộ nhớ nên để rộng.</summary>
    public int CallTimeoutMs { get; init; } = 120_000;

    /// <summary>Nhiều hơn thế thì người học cũng không đọc hết nổi. Cùng con số với hàm Gemini.</summary>
    public int MaxItems { get; init; } = 12;

    public bool Enabled => !string.IsNullOrWhiteSpace(Url);
}
