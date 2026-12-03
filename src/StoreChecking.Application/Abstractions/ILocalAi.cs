namespace StoreChecking.Application.Abstractions;

/// <summary>Một câu cần chấm: đề tiếng Việt, câu mẫu, và câu người học viết.</summary>
/// <param name="Index">Số thứ tự câu do client đặt. Chỉ đi vòng trong máy chủ, xem <see cref="ILocalAi"/>.</param>
public sealed record AiGradeItem(int Index, string Vi, string Reference, string Answer);

/// <summary>Kết quả chấm một câu. Trùng tên trường với hàm Gemini trên Vercel, cố ý.</summary>
public sealed record AiGradeResult(int Index, bool Ok, int Score, string Fixed, string Note);

/// <summary>Máy đọc được hay không, và bằng model nào.</summary>
/// <param name="Reachable">Gọi tới được máy chủ model.</param>
/// <param name="HasModel">Model đã cấu hình có thật trên máy đó.</param>
/// <param name="Installed">Những model đang có, để báo khi thiếu đúng cái cần.</param>
public sealed record LocalAiStatus(
    bool Reachable, bool HasModel, string Model, IReadOnlyList<string> Installed, string Detail);

/// <summary>
/// Model AI chạy NGAY TRÊN MÁY NÀY, không gọi ra ngoài.
///
/// <para>Vì sao đi qua API chứ không để trình duyệt gọi thẳng vào model: app chạy trên
/// Vercel bằng HTTPS, còn model nghe ở một địa chỉ riêng tư trên máy. Trình duyệt CHẶN
/// một trang HTTPS công khai gọi vào địa chỉ riêng tư — chặn trước cả khi gửi. Đó đúng là
/// lý do `docker-compose.yml` phải bật Funnel cho chính API này, ghi ngay trong đó. API
/// thì đã có HTTPS thật, đã có token, và đã nằm sẵn trên cùng máy với model.</para>
///
/// <para>⚠️ <b>Chấm TỪNG CÂU MỘT, không gộp cả mẻ vào một lời gọi.</b> Hàm Gemini trên
/// Vercel thì gộp, và đó là đúng với nó: hạn mức free tier đếm theo SỐ LẦN GỌI mỗi phút,
/// nên gộp lại là tiết kiệm. Model chạy tại máy KHÔNG có hạn mức đó, nên lý do gộp biến
/// mất — còn lại hai cái lợi của việc tách: (1) đo thật trên máy này, chấm riêng từng câu
/// mất ~4,3s/câu còn gộp cả mẻ mất ~10,2s/câu, vì gộp thì model viết dài hơn hẳn;
/// (2) không còn chỗ nào để ghép lệch. Bên Gemini phải có `index` trong schema rồi lọc
/// theo nó, vì AI đảo hay bỏ sót một phần tử là mọi nhận xét từ đó trở đi dán nhầm câu —
/// mà dán nhầm thì nhìn vẫn như đang chạy tốt. Chấm từng câu thì `index` không bao giờ
/// đi vào tay model: nó do vòng lặp ở máy chủ giữ, nên không có gì để lệch.</para>
/// </summary>
public interface ILocalAi
{
    /// <summary>Có đặt địa chỉ model hay không. Không đặt thì cả tính năng im lặng tắt.</summary>
    bool Configured { get; }

    /// <summary>Tên model đang cấu hình.</summary>
    string Model { get; }

    /// <summary>Tối đa bao nhiêu câu một lần. Nằm ở đây vì tầng Application cần biết để cắt bớt.</summary>
    int MaxItems { get; }

    /// <summary>Hết giờ cho cả mẻ, tính bằng milli-giây.</summary>
    int DeadlineMs { get; }

    /// <summary>Hỏi máy chủ model xem còn sống và có đúng model cần không.</summary>
    Task<LocalAiStatus> ProbeAsync(CancellationToken ct = default);

    /// <summary>Chấm đúng MỘT câu. Ném lỗi khi không chấm được — người gọi quyết định xử lý.</summary>
    Task<AiGradeResult> GradeOneAsync(AiGradeItem item, CancellationToken ct = default);
}
