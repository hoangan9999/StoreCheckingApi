namespace StoreChecking.Infrastructure.Ai;

/// <summary>
/// Cấu hình máy đọc tiếng Anh chạy tại máy. Thiếu <see cref="Url"/> thì tính năng tắt,
/// không làm hỏng lúc khởi động — giống <see cref="AiOptions"/>.
/// </summary>
public sealed class KokoroOptions
{
    /// <summary>
    /// Địa chỉ máy chủ đọc, nhìn từ TRONG container.
    ///
    /// <para>⚠️ <b>Đây KHÔNG phải <c>Media:TtsUrl</c>.</b> Cái kia ở cổng 5050 là giọng
    /// Adam — một bản clone giọng <b>tiếng Việt</b>, dựng cho video marketing. Đưa câu
    /// tiếng Anh vào đó thì chữ được phát âm theo luật tiếng Việt, nghe méo; đã thử và
    /// hỏng đúng vậy một lần (xem CLAUDE.md của app). Hai đường khác nhau, khác cổng,
    /// khác tên — đừng gộp.</para>
    ///
    /// <para>⚠️ <b>Máy đọc KHÔNG cần nghe ở <c>0.0.0.0</c> — cứ để <c>127.0.0.1</c>.</b>
    /// Cùng lý do đã đo cho Ollama ở <see cref="AiOptions.Url"/>: Docker Desktop trên
    /// Windows chuyển tiếp <c>host.docker.internal</c> bằng một proxy chạy trên máy thật,
    /// nên nó nối vào loopback được. Như vậy máy đọc không hề mở ra mạng LAN.</para>
    /// </summary>
    public string Url { get; init; } = "";

    /// <summary>
    /// Hết giờ cho MỘT câu.
    ///
    /// <para>⚠️ Chọn theo số đo, không lấy tròn: đo thật trên laptop này mỗi câu
    /// <b>~0,7-1,2 giây</b> (2,6-2,9 lần nhanh hơn thực). 15 giây là rộng gấp hơn mười
    /// lần, đủ cho cả lần gọi đầu khi máy đang bận việc khác, mà vẫn ngắn để một máy chủ
    /// đã chết không giữ client chờ lâu — client còn giọng của máy để lùi về, nên chờ lâu
    /// là tệ hơn lùi sớm.</para>
    /// </summary>
    public int CallTimeoutMs { get; init; } = 15_000;

    /// <summary>
    /// Nhanh chậm. 1.0 là tốc độ thường.
    ///
    /// <para>0.95 khớp với <c>RATE</c> của giọng máy bên app và với mức nhịp đọc đã chọn
    /// cho Gemini — đây là bài học, không phải tin tức. Đo trên Kokoro: 1.0 ra 2,94s cho
    /// một câu 10 chữ, 0.9 ra 3,18s, 0.8 ra 3,71s.</para>
    /// </summary>
    public double Speed { get; init; } = 0.95;

    public bool Enabled => !string.IsNullOrWhiteSpace(Url);
}
