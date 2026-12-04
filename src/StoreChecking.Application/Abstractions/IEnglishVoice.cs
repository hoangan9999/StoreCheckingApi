namespace StoreChecking.Application.Abstractions;

/// <summary>Máy đọc được hay không, và bằng model nào.</summary>
/// <param name="Reachable">Gọi tới được máy chủ đọc.</param>
/// <param name="Voices">Những giọng đang có, để client bày ra đúng cái dùng được.</param>
public sealed record EnglishVoiceStatus(
    bool Reachable, string Model, IReadOnlyList<string> Voices, string Detail);

/// <summary>Một đoạn tiếng đã sinh xong.</summary>
/// <param name="Wav">Byte của file WAV, đã có header.</param>
/// <param name="Voice">Giọng đã dùng, để màn hình gọi tên được.</param>
/// <param name="Ms">Sinh mất bao lâu, tính bằng milli-giây.</param>
public sealed record EnglishVoiceClip(byte[] Wav, string Voice, int Ms);

/// <summary>
/// Đọc một câu tiếng Anh thành tiếng, bằng model chạy NGAY TRÊN MÁY NÀY.
///
/// <para>Vì sao tồn tại, bằng số đo: Gemini TTS nghe tự nhiên nhưng bậc miễn phí chỉ cho
/// <b>20 đoạn tiếng mỗi ngày</b> (10 lượt/ngày cho mỗi model, đo 2026-12-04) — đúng bằng
/// một bài học 20 dòng. Còn giọng `speechSynthesis` của máy thì trên laptop này chỉ có ba
/// giọng SAPI đời cũ (David / Mark / Zira), đúng cái "đọc liền liền không tự nhiên" đã
/// than. Kokoro chạy tại máy thì <b>không có hạn mức</b>.</para>
///
/// <para>Đi qua API chứ không để trình duyệt gọi thẳng, cùng lý do đã ghi ở
/// <see cref="ILocalAi"/>: app chạy HTTPS trên Vercel còn model nghe ở địa chỉ riêng tư,
/// mà trình duyệt chặn đường đó trước cả khi gửi.</para>
///
/// <para>⚠️ <b>MỘT câu một lời gọi, và đó không phải là chỗ để "tối ưu" bằng cách gộp.</b>
/// Đo thật trên laptop này: mỗi câu <b>~0,7-1,2 giây</b>, tức <b>2,6-2,9 lần nhanh hơn
/// thực</b>. Nhanh hơn thực là thứ làm nên cả thiết kế bên client: câu sau sinh xong
/// <i>trước khi</i> câu trước ngưng, nên đọc cả bài không có khoảng im nào mà vẫn giữ được
/// phần tô sáng từng dòng. Gộp cả bài vào một lời gọi thì được một khối audio
/// <b>không có mốc thời gian</b> — mất hẳn phần tô sáng, mà đó là thứ để dò theo bằng
/// ngón tay.</para>
/// </summary>
public interface IEnglishVoice
{
    /// <summary>Có đặt địa chỉ hay không. Không đặt thì cả tính năng im lặng tắt.</summary>
    bool Configured { get; }

    /// <summary>Hỏi máy chủ đọc xem còn sống và có những giọng nào.</summary>
    Task<EnglishVoiceStatus> ProbeAsync(CancellationToken ct = default);

    /// <summary>
    /// Đọc một câu. Ném <see cref="InvalidOperationException"/> khi không đọc được —
    /// người gọi quyết định xử lý, vì client còn giọng của máy để lùi về.
    /// </summary>
    Task<EnglishVoiceClip> SpeakAsync(
        string text, string voice, double speed, CancellationToken ct = default);
}
