namespace StoreChecking.Application.Abstractions;

/// <summary>Một câu cần chấm: đề tiếng Việt, câu mẫu, và câu người học viết.</summary>
/// <param name="Index">Số thứ tự câu do client đặt. Chỉ đi vòng trong máy chủ, xem <see cref="ILocalAi"/>.</param>
public sealed record AiGradeItem(int Index, string Vi, string Reference, string Answer);

/// <summary>Kết quả chấm một câu. Trùng tên trường với hàm Gemini trên Vercel, cố ý.</summary>
public sealed record AiGradeResult(int Index, bool Ok, int Score, string Fixed, string Note);

/// <summary>Một câu cần giải thích ngữ pháp, kèm nghĩa tiếng Việt nếu bài có sẵn.</summary>
public sealed record AiExplainItem(string En, string Vi);

/// <summary>
/// Một điểm đáng chú ý trong câu.
/// </summary>
/// <param name="Part">
/// Mẩu chữ TRÍCH NGUYÊN VĂN từ câu tiếng Anh. ⚠️ Máy chủ đối chiếu lại mẩu này với chính
/// câu đó và VỨT ý nào trích chữ không có trong câu — xem <see cref="ILocalAi.ExplainAsync"/>.
/// </param>
/// <param name="Note">Lời giải thích bằng tiếng Việt cho riêng mẩu đó.</param>
public sealed record AiExplainPoint(string Part, string Note);

/// <summary>Câu đó đang dùng ngữ pháp gì.</summary>
/// <param name="Grammar">Tên cấu trúc chính, ví dụ "Hiện tại hoàn thành (present perfect)".</param>
/// <param name="Why">Vì sao câu dùng cấu trúc đó, tối đa hai câu tiếng Việt.</param>
/// <param name="Points">Những chỗ đáng chú ý đã qua được phép đối chiếu.</param>
/// <param name="Dropped">
/// Bao nhiêu ý bị vứt vì trích chữ không có trong câu. Khác 0 nghĩa là model vừa bịa —
/// giao diện nói ra, vì một con số im lặng ở đây là dấu hiệu chất lượng bị giấu đi.
/// </param>
public sealed record AiExplainResult(
    string Grammar, string Formula, string Why, IReadOnlyList<AiExplainPoint> Points, int Dropped,
    string Src, IReadOnlyList<AiExplainPart> Parts, int DroppedParts);

/// <summary>
/// Một mẩu của câu đã được gán vai ngữ pháp, để TÔ LÊN chính câu đó.
///
/// <para>⚠️ <b><paramref name="At"/> và <paramref name="Len"/> là chỉ số trong
/// <see cref="AiExplainResult.Src"/></b>, không phải trong câu người gọi gửi đi. Máy chủ
/// tìm chỗ MỘT LẦN rồi trả về chỉ số, vì phép tìm có tha dấu nháy cong — client tự tìm lại
/// bằng phép so thẳng thì có thể trượt, hoặc bắt đúng chữ đó ở một lần xuất hiện khác, mà
/// cả hai đều không để lại dấu vết nào.</para>
///
/// <para>Các mẩu đi từ trái sang phải và KHÔNG chồng lên nhau — đó là thứ làm cho việc tô
/// lên câu dựng được bằng một vòng lặp.</para>
/// </summary>
/// <param name="Slot">Nhãn vai, lấy từ một danh sách ĐÓNG. Ví dụ <c>S</c>, <c>V2/V-ed</c>.</param>
/// <param name="Gloss">Nhãn đó nghĩa là gì, bằng tiếng Việt. Cũng lấy từ bảng, không từ model.</param>
public sealed record AiExplainPart(int At, int Len, string Slot, string Gloss);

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

    /// <summary>
    /// Nói xem một câu tiếng Anh đang dùng ngữ pháp gì.
    ///
    /// <para>⚠️ <b>Mọi mẩu chữ model trích ra đều được ĐỐI CHIẾU lại với chính câu đó, và
    /// ý nào trích chữ không có trong câu thì bị vứt.</b> Đây là chốt chống bịa duy nhất
    /// của cả tính năng, và nó cần có vì một lời giải thích ngữ pháp sai thì KHÔNG CÓ GÌ
    /// BÁO: người học đọc xong tin là đúng rồi học theo. Model này đã bịa một luật ngữ
    /// pháp thật trong lần đo đầu (xem ghi chú ở <c>PromptFor</c>), nên chỗ nào kiểm được
    /// bằng máy thì phải kiểm — và "mẩu này có nằm trong câu không" thì kiểm được.</para>
    ///
    /// <para>Nó không bắt được lời giải thích sai về một mẩu CÓ THẬT, nên giao diện vẫn
    /// phải gọi tên model đã trả lời.</para>
    /// </summary>
    Task<AiExplainResult> ExplainAsync(AiExplainItem item, CancellationToken ct = default);
}
