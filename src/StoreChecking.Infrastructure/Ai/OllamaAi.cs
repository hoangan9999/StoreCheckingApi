using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StoreChecking.Application.Abstractions;

namespace StoreChecking.Infrastructure.Ai;

/// <summary>
/// Chấm bài bằng model chạy tại máy, qua Ollama.
///
/// <para>Lý do tồn tại: không phải để thay Gemini cho nhanh hơn — Gemini chấm giỏi hơn
/// hẳn. Nó để bài vẫn chấm được khi Gemini không trả lời, và đã có hai ngày như vậy
/// (hết hạn mức, rồi "high demand" trả 503 cho mọi lời gọi).</para>
/// </summary>
public sealed class OllamaAi(
    IHttpClientFactory http,
    ILogger<OllamaAi> log,
    AiOptions options) : ILocalAi
{
    public bool Configured => options.Enabled;
    public string Model => options.Model;
    public int MaxItems => options.MaxItems;
    public int DeadlineMs => options.DeadlineMs;

    /// <summary>
    /// Schema cho MỘT câu — không có <c>index</c>, và đó là điểm chính.
    /// <para>Vòng lặp ở máy chủ giữ số thứ tự, nên model không bao giờ chạm vào nó. Bên
    /// Gemini chấm cả mẻ nên buộc phải có <c>index</c> trong schema rồi lọc lại theo nó.</para>
    /// </summary>
    private static readonly object OneSchema = new
    {
        type = "object",
        properties = new
        {
            ok = new { type = "boolean" },
            score = new { type = "integer" },
            @fixed = new { type = "string" },
            note = new { type = "string" },
        },
        required = new[] { "ok", "score", "fixed", "note" },
    };

    private Uri At(string path) =>
        new(new Uri(options.Url.EndsWith('/') ? options.Url : options.Url + "/"), path);

    public async Task<LocalAiStatus> ProbeAsync(CancellationToken ct = default)
    {
        if (!Configured)
            return new LocalAiStatus(false, false, options.Model, [],
                "Chưa đặt Ai__Url nên phần chấm tại máy đang tắt.");

        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);

            using var res = await client.GetAsync(At("api/tags"), ct);
            if (!res.IsSuccessStatusCode)
                return new LocalAiStatus(false, false, options.Model, [],
                    $"Máy chủ model trả {(int)res.StatusCode}.");

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var installed = doc.RootElement.TryGetProperty("models", out var arr) && arr.ValueKind == JsonValueKind.Array
                ? arr.EnumerateArray()
                    .Select(m => m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "")
                    .Where(s => s.Length > 0)
                    .ToList()
                : [];

            // So khớp cả dạng ghi thiếu đuôi ":latest", vì Ollama tự thêm đuôi đó vào tên.
            var has = installed.Any(m =>
                m.Equals(options.Model, StringComparison.OrdinalIgnoreCase) ||
                m.Equals(options.Model + ":latest", StringComparison.OrdinalIgnoreCase));

            return new LocalAiStatus(true, has, options.Model, installed,
                has ? "" : $"Máy chủ model sống nhưng chưa có '{options.Model}'. Kéo về bằng: ollama pull {options.Model}");
        }
        catch (Exception ex)
        {
            // Hỏng ở đây là chuyện thường (máy ngủ, model chưa chạy) nên KHÔNG ném lên —
            // trạng thái "không gọi tới được" chính là câu trả lời mà giao diện cần.
            return new LocalAiStatus(false, false, options.Model, [],
                $"Không gọi tới được máy chủ model ({ex.GetType().Name}). " +
                "Thường là chưa chạy, hoặc còn nghe ở 127.0.0.1 nên container không với tới.");
        }
    }

    public async Task<AiGradeResult> GradeOneAsync(AiGradeItem item, CancellationToken ct = default)
    {
        if (!Configured) throw new InvalidOperationException("Chưa đặt Ai__Url.");

        var body = new
        {
            model = options.Model,
            messages = new[] { new { role = "user", content = PromptFor(item) } },
            stream = false,
            think = options.Think,
            // Buộc ra JSON đúng schema. Nhờ nó mà không phải gỡ dấu ```json quanh câu trả lời.
            format = OneSchema,
            options = new { num_ctx = 4096, num_predict = 512 },
        };

        using var client = http.CreateClient();
        client.Timeout = TimeSpan.FromMilliseconds(options.CallTimeoutMs);

        // Đo từng câu. Đây là con số cần khi ai đó nói "chấm chậm": model 4B trên máy này
        // chỉ nhét được một phần vào VRAM nên ~4,3s/câu là bình thường, còn hàng chục giây
        // một câu nghĩa là nó đang chạy hẳn trên CPU.
        var sw = Stopwatch.StartNew();
        using var res = await client.PostAsJsonAsync(At("api/chat"), body, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(
                $"Model trả {(int)res.StatusCode}: {(err.Length <= 200 ? err : err[..200])}");
        }

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var content = doc.RootElement.TryGetProperty("message", out var msg)
            && msg.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";

        if (string.IsNullOrWhiteSpace(content))
        {
            // Bật suy nghĩ mà chặn num_predict là ra đúng cảnh này: nghĩ hết chỗ rồi
            // không còn chỗ để trả lời. Đo thật trên máy này với think ở mức "low".
            var why = doc.RootElement.TryGetProperty("done_reason", out var dr) ? dr.GetString() : null;
            throw new InvalidOperationException(
                $"Model không trả về nội dung nào{(why is null ? "" : $" (done_reason={why})")}.");
        }

        log.LogInformation("Chấm câu {Index} bằng {Model} mất {Ms} ms.",
            item.Index, options.Model, sw.ElapsedMilliseconds);

        return Parse(item.Index, content);
    }

    /// <summary>
    /// Đọc câu trả lời thành kết quả, kẹp mọi con số về khoảng hợp lệ.
    /// <para>Tách riêng để test đọc được chính phép đọc này mà không cần một máy chủ model.</para>
    /// </summary>
    public static AiGradeResult Parse(int index, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;

        var score = r.TryGetProperty("score", out var s) && s.TryGetInt32(out var n) ? n : 0;
        return new AiGradeResult(
            index,
            r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True,
            Math.Clamp(score, 0, 100),
            (r.TryGetProperty("fixed", out var f) ? f.GetString() ?? "" : "").Trim(),
            (r.TryGetProperty("note", out var nt) ? nt.GetString() ?? "" : "").Trim());
    }

    /// <summary>
    /// Lời nhắc cho một câu.
    ///
    /// <para>⚠️ <b>Chép đúng cách diễn đạt của lời nhắc Gemini</b> trong
    /// <c>api/grade-translation.js</c>, chỉ bỏ phần nói về nhiều câu. Không phải cho gọn:
    /// hai lời nhắc khác nhau là cùng một câu trả lời được chấm hai kiểu tuỳ hôm đó máy
    /// chủ nào đang sống, mà người học thì không biết vì sao điểm đổi.</para>
    ///
    /// <para>Và chính đoạn "câu mẫu chỉ là MỘT cách dịch" là thứ sửa được lỗi đã đo được ở
    /// model này: với lời nhắc tự viết, nó bắt lỗi một câu dịch đúng nghĩa nhưng dùng từ
    /// khác ("Step by step, I am training myself to sleep earlier") và còn bịa ra một luật
    /// ngữ pháp để giải thích.</para>
    /// </summary>
    private static string PromptFor(AiGradeItem it) =>
        "Bạn là giáo viên tiếng Anh, chấm bài dịch Việt - Anh của một người Việt.\n\n" +
        "Chấm câu NGƯỜI HỌC VIẾT dưới đây:\n" +
        "- ok: true nếu câu người học TRUYỀN ĐẠT ĐÚNG ý của câu tiếng Việt và tiếng Anh tự " +
        "nhiên, dù dùng từ ngữ hay cấu trúc KHÁC câu mẫu. Câu mẫu chỉ là MỘT cách dịch, " +
        "không phải đáp án duy nhất — diễn đạt khác mà đúng nghĩa thì vẫn ok: true.\n" +
        "- score: 0-100 cho mức đúng về NỘI DUNG và ngữ pháp. Đừng trừ điểm chỉ vì khác câu mẫu.\n" +
        "- fixed: câu người học đã được sửa lỗi. GIỮ NGUYÊN cách diễn đạt và cấu trúc của họ, " +
        "chỉ sửa chỗ sai (chia thì, mạo từ, giới từ, chính tả, trật tự từ). TUYỆT ĐỐI KHÔNG " +
        "thay bằng câu mẫu. Nếu câu đã đúng thì chép lại y nguyên.\n" +
        "- note: giải thích NGẮN bằng TIẾNG VIỆT sai ở đâu và vì sao, tối đa 2 câu. Nếu câu " +
        "đã đúng thì để chuỗi rỗng.\n\n" +
        $"Tiếng Việt: {it.Vi}\n" +
        $"Câu mẫu: {it.Reference}\n" +
        $"Người học viết: {it.Answer}\n\n" +
        "Trả về đúng JSON theo schema.";
}
