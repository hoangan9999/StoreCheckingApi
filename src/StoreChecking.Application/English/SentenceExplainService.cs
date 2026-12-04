using System.Diagnostics;
using StoreChecking.Application.Abstractions;

namespace StoreChecking.Application.English;

/// <summary>Thân request: câu tiếng Anh, và nghĩa tiếng Việt nếu bài có sẵn.</summary>
public sealed record ExplainSentenceRequest(string? En, string? Vi);

/// <summary>Câu trả lời đưa ra màn hình.</summary>
/// <param name="Dropped">Số ý bị vứt vì trích chữ không có trong câu. Xem <see cref="ILocalAi.ExplainAsync"/>.</param>
public sealed record ExplainSentenceReply(
    string Grammar,
    /// <summary>Công thức của cấu trúc, lấy từ bảng hằng — model không viết ra nó.</summary>
    string Formula,
    string Why,
    IReadOnlyList<AiExplainPoint> Points,
    int Dropped,
    /// <summary>Chuỗi mà <see cref="AiExplainPart.At"/> đếm theo. Giao diện phải tô lên CHÍNH nó.</summary>
    string Src,
    IReadOnlyList<AiExplainPart> Parts,
    /// <summary>Số mẩu bị vứt vì nhãn không có trong danh sách, hoặc chữ không có trong câu.</summary>
    int DroppedParts,
    string Model,
    long Ms);

/// <summary>
/// Giải thích ngữ pháp MỘT câu.
///
/// <para>Nằm ở tầng Application cùng lý do với <see cref="DrillGradeService"/>: đây là chỗ
/// duy nhất có luật, nên là chỗ duy nhất cần test, và test được bằng một
/// <see cref="ILocalAi"/> giả.</para>
/// </summary>
public sealed class SentenceExplainService(ILocalAi ai)
{
    /// <summary>
    /// Dài hơn thế thì cắt.
    ///
    /// <para>Rộng hơn mức 600 của phần chấm vì ở đây cả câu là một đầu vào duy nhất, mà
    /// một câu trả lời dài trong bài phỏng vấn kỹ thuật thường vượt 600 ký tự.</para>
    /// </summary>
    private const int MaxChars = 1000;

    /// <summary>Có một câu tiếng Anh để nói về hay không.</summary>
    public static string CleanEn(string? en) => (en ?? "").Trim() is var t && t.Length > MaxChars
        ? t[..MaxChars] : (en ?? "").Trim();

    /// <summary>Nghĩa tiếng Việt là thứ có cũng được — nó chỉ giúp model đoán đúng ngữ cảnh.</summary>
    public static string CleanVi(string? vi) => (vi ?? "").Trim() is var t && t.Length > MaxChars
        ? t[..MaxChars] : (vi ?? "").Trim();

    /// <summary>
    /// Hỏi model, rồi kiểm xem nó có nói được gì không.
    ///
    /// <para>⚠️ <b>Một câu trả lời RỖNG phải thành lỗi, không được thành một popup trống.</b>
    /// Popup trống thì người học không biết là model chưa chạy, hay câu này không có gì để
    /// nói — hai chuyện đòi hai việc khác hẳn nhau.</para>
    /// </summary>
    public async Task<ExplainSentenceReply> ExplainAsync(string en, string vi, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var r = await ai.ExplainAsync(new AiExplainItem(en, vi), ct);

        // ⚠️ Câu đã được TÔ VAI cũng là có nói được điều gì, nên nó phải nằm trong phép
        // kiểm này. Thiếu nó thì một câu tô đủ vai mà không gọi được tên cấu trúc sẽ bị
        // báo là "model không nói được gì" — nói dối, và mất luôn phần tô.
        if (r.Grammar.Length == 0 && r.Why.Length == 0 && r.Points.Count == 0 && r.Parts.Count == 0)
        {
            throw new InvalidOperationException(r.Dropped > 0
                // Vứt sạch mọi ý nghĩa là model đã trích toàn chữ không có trong câu. Nói
                // thẳng ra: đó là chất lượng của model, không phải máy chủ hỏng.
                ? $"Model có trả lời nhưng {r.Dropped} ý đều trích chữ không có trong câu, nên không dùng được ý nào."
                : "Model không nói được gì về câu này.");
        }

        return new ExplainSentenceReply(
            r.Grammar, r.Formula, r.Why, r.Points, r.Dropped,
            r.Src, r.Parts, r.DroppedParts, ai.Model, sw.ElapsedMilliseconds);
    }
}
