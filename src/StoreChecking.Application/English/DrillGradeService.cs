using System.Diagnostics;
using StoreChecking.Application.Abstractions;

namespace StoreChecking.Application.English;

/// <summary>Thân request chấm bài. Tên trường trùng hàm Gemini để client gửi đúng một thứ.</summary>
public sealed record GradeDrillRequest(List<AiGradeItem>? Items);

/// <summary>Kết quả chấm cả mẻ.</summary>
/// <param name="Partial">Còn câu chưa chấm — hết giờ hoặc lỗi giữa đường.</param>
/// <param name="Skipped">Số câu không có kết quả.</param>
public sealed record DrillGradeReply(
    IReadOnlyList<AiGradeResult> Results,
    string Model,
    long Ms,
    bool Partial,
    int Skipped,
    string Detail);

/// <summary>
/// Chấm một mẻ câu bằng model tại máy: cắt bớt, lặp từng câu, và dừng khi hết giờ.
///
/// <para>Nằm ở tầng Application chứ không ở trong <see cref="ILocalAi"/> vì đây là chỗ
/// DUY NHẤT có luật, nên cũng là chỗ duy nhất cần test — và test được bằng một
/// <see cref="ILocalAi"/> giả, không cần máy chủ model nào.</para>
///
/// <para>Không có logger ở đây: tầng Application chỉ tham chiếu Domain, không tham chiếu
/// Microsoft.Extensions.* nào. Lý do hỏng không bị mất — nó đi về trong
/// <see cref="DrillGradeReply.Detail"/>, tức là ra tới màn hình, nơi người dùng đọc được,
/// thay vì nằm trong một dòng log không ai mở.</para>
/// </summary>
public sealed class DrillGradeService(ILocalAi ai)
{
    /// <summary>Dài hơn thế thì cắt. Cùng mức với hàm Gemini.</summary>
    private const int MaxChars = 600;

    /// <summary>
    /// Chỉ giữ câu có đủ đề, câu mẫu và bài làm — thiếu một trong ba thì không có gì để chấm.
    /// <para>Giống <c>clean()</c> của hàm Gemini, để hai đường chấm nhận cùng một thứ.</para>
    /// </summary>
    public IReadOnlyList<AiGradeItem> Clean(IEnumerable<AiGradeItem>? items)
    {
        return (items ?? [])
            .Select(it => new AiGradeItem(
                it.Index,
                Cut(it.Vi),
                Cut(it.Reference),
                Cut(it.Answer)))
            .Where(it => it.Vi.Length > 0 && it.Reference.Length > 0 && it.Answer.Length > 0)
            .Take(Math.Max(ai.MaxItems, 1))
            .ToList();

        static string Cut(string? s)
        {
            var t = (s ?? "").Trim();
            return t.Length <= MaxChars ? t : t[..MaxChars];
        }
    }

    public async Task<DrillGradeReply> GradeAsync(
        IReadOnlyList<AiGradeItem> items, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var results = new List<AiGradeResult>(items.Count);
        var faults = new List<string>();

        for (var i = 0; i < items.Count; i++)
        {
            // ⚠️ Hỏi giờ TRƯỚC mỗi câu, nhưng câu ĐẦU luôn được thử. Kiểm cả ở câu đầu thì
            // một hạn mức đặt quá chặt trả về mẻ rỗng mà không nói được vì sao.
            if (i > 0 && sw.ElapsedMilliseconds > ai.DeadlineMs)
            {
                faults.Add($"Hết giờ sau {results.Count}/{items.Count} câu.");
                break;
            }

            try
            {
                results.Add(await ai.GradeOneAsync(items[i], ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Người dùng đóng trang. Không phải lỗi của model, và không còn ai đọc.
                throw;
            }
            catch (Exception ex)
            {
                // ⚠️ Một câu hỏng KHÔNG được chặn những câu còn lại — cùng luật với hộp thư
                // nhãn, nơi một PDF 0 byte từng làm dừng cả mẻ.
                faults.Add(ex.Message);
            }
        }

        var skipped = items.Count - results.Count;

        // Không câu nào chấm được thì đó là HỎNG, không phải "chấm xong mà rỗng". Trả về
        // rỗng kèm mã 200 là giao diện hiện một bảng trắng như thể bài không có gì sai.
        if (results.Count == 0)
        {
            throw new InvalidOperationException(faults.Count > 0
                ? $"Model tại máy không chấm được câu nào: {faults[0]}"
                : "Model tại máy không chấm được câu nào.");
        }

        return new DrillGradeReply(
            results,
            ai.Model,
            sw.ElapsedMilliseconds,
            skipped > 0,
            skipped,
            faults.Count > 0 ? faults[0] : "");
    }
}
