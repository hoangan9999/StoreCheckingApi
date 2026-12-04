using System.Diagnostics;
using System.Text;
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
                "Thường là chưa chạy Ollama, hoặc máy đang ngủ.");
        }
    }

    public async Task<AiGradeResult> GradeOneAsync(AiGradeItem item, CancellationToken ct = default)
    {
        var content = await ChatAsync(PromptFor(item), OneSchema, 512, $"chấm câu {item.Index}", ct);
        return Parse(item.Index, content);
    }

    /// <summary>
    /// Một lượt hỏi model: gửi lời nhắc, buộc ra JSON đúng schema, trả về chuỗi JSON đó.
    ///
    /// <para>Dùng chung cho chấm bài và giải thích ngữ pháp. Gộp vì phần bắt lỗi ở đây
    /// không hiển nhiên — mã trạng thái, rồi ca "trả về rỗng kèm done_reason" — mà chép
    /// đôi thì sớm muộn chỉ một bên được sửa.</para>
    /// </summary>
    /// <param name="numPredict">Trần số token trả lời. Giải thích dài hơn chấm nên cần trần cao hơn.</param>
    /// <param name="what">Việc đang làm, chỉ để ghi log.</param>
    private async Task<string> ChatAsync(
        string prompt, object schema, int numPredict, string what, CancellationToken ct)
    {
        if (!Configured) throw new InvalidOperationException("Chưa đặt Ai__Url.");

        var body = new
        {
            model = options.Model,
            messages = new[] { new { role = "user", content = prompt } },
            stream = false,
            think = options.Think,
            // Buộc ra JSON đúng schema. Nhờ nó mà không phải gỡ dấu ```json quanh câu trả lời.
            format = schema,
            options = new { num_ctx = 4096, num_predict = numPredict },
        };

        using var client = http.CreateClient();
        client.Timeout = TimeSpan.FromMilliseconds(options.CallTimeoutMs);

        // Đo từng lượt. Đây là con số cần khi ai đó nói "chậm": model 4B trên máy này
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

        log.LogInformation("Model {Model} {What} mất {Ms} ms.", options.Model, what, sw.ElapsedMilliseconds);
        return content;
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


    // ---------- Giải thích ngữ pháp một câu ----------

    /// <summary>Hình dạng câu trả lời cho phần giải thích.</summary>
    private static readonly object ExplainSchema = new
    {
        type = "object",
        properties = new
        {
            grammar = new { type = "string" },
            why = new { type = "string" },
            points = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    properties = new { part = new { type = "string" }, note = new { type = "string" } },
                    required = new[] { "part", "note" },
                },
            },
            parts = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    properties = new { text = new { type = "string" }, slot = new { type = "string" } },
                    required = new[] { "text", "slot" },
                },
            },
        },
        required = new[] { "grammar", "why", "points", "parts" },
    };

    public async Task<AiExplainResult> ExplainAsync(AiExplainItem item, CancellationToken ct = default)
    {
        var content = await ChatAsync(ExplainPromptFor(item), ExplainSchema, 700, "giải thích ngữ pháp", ct);
        return ParseExplain(item.En, content);
    }

    /// <summary>
    /// Đọc câu trả lời, và VỨT mọi ý trích chữ không có trong câu.
    ///
    /// <para>Tách riêng, <c>public static</c>, để test đọc được chính phép đối chiếu này
    /// mà không cần một máy chủ model đang chạy — giống <see cref="Parse"/>.</para>
    /// </summary>
    /// <summary>
    /// Đưa tên model nói về ĐÚNG một dòng trong <see cref="Structures"/>, hoặc chuỗi rỗng.
    ///
    /// <para>Nhận ba cách viết của cùng một dòng: nguyên dòng, chỉ nửa tiếng Việt, chỉ
    /// nửa tiếng Anh trong ngoặc. Hoa thường không tính.</para>
    ///
    /// <para>⚠️ <b>Đây KHÔNG phải nới danh sách đóng.</b> Mọi đường ra vẫn là một dòng CÓ
    /// THẬT trong danh sách, nên model vẫn không có cách nào bịa ra một cái tên — chỉ là
    /// tha cho chuyện nó quên chép phần trong ngoặc. Nới thật (nhận bừa tên nào nghe
    /// giống) là mở lại đúng cái bẫy mà danh sách này sinh ra để đóng.</para>
    ///
    /// <para>Vì sao cần: đo thật trên model tại máy, 4/8 câu bị để trống trong khi chính
    /// mục <c>why</c> gọi đúng tên ("Câu này dùng mệnh đề quan hệ để giới thiệu thêm thông
    /// tin về chủ ngữ..."). Nó BIẾT câu trả lời mà không chép nổi đúng dòng, và cái để
    /// trống đó làm mất thông tin nó đã có. Để trống phải có nghĩa là "không biết", chứ
    /// không phải "biết mà gõ thiếu bốn chữ trong ngoặc".</para>
    /// </summary>
    public static string Canon(string? said)
    {
        var s = (said ?? "").Trim();
        if (s.Length == 0) return "";

        foreach (var x in Structures)
        {
            if (x.Equals(s, StringComparison.OrdinalIgnoreCase)) return x;

            var open = x.IndexOf(" (", StringComparison.Ordinal);
            if (open < 0) continue;
            if (x[..open].Equals(s, StringComparison.OrdinalIgnoreCase)) return x;
            if (x[(open + 2)..^1].Equals(s, StringComparison.OrdinalIgnoreCase)) return x;
        }
        return "";
    }

    public static AiExplainResult ParseExplain(string en, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;

        var kept = new List<AiExplainPoint>();
        var dropped = 0;
        var flatEn = Flat(en);

        if (r.TryGetProperty("points", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in arr.EnumerateArray())
            {
                var part = (p.TryGetProperty("part", out var pt) ? pt.GetString() ?? "" : "").Trim();
                var note = (p.TryGetProperty("note", out var nt) ? nt.GetString() ?? "" : "").Trim();

                // Một ý không có lời giải thích thì không phải một ý. Không tính là bịa.
                if (note.Length == 0) continue;

                var flatPart = Flat(part);
                if (flatPart.Length == 0 || !flatEn.Contains(flatPart, StringComparison.Ordinal))
                {
                    dropped++;
                    continue;
                }
                kept.Add(new AiExplainPoint(part, note));
            }
        }

        // ⚠️ Tên cấu trúc không có trong danh sách đóng thì BỎ, không hiện lên. Model tự
        // đặt tên là chỗ nó sai nhiều nhất (xem `Structures`), và một cái tên sai in đậm
        // ở đầu popup là thứ người học nhớ lâu nhất.
        // Khớp thì lấy ĐÚNG dòng trong danh sách, không lấy dạng model gõ ra: cùng một cấu
        // trúc phải hiện ra cùng một chuỗi, dù model viết hoa viết thường kiểu gì.
        var said = (r.TryGetProperty("grammar", out var g) ? g.GetString() ?? "" : "").Trim();
        var grammar = Canon(said);
        var (parts, droppedParts) = ParseParts(en, r);

        return new AiExplainResult(
            grammar,
            // Công thức lấy từ bảng, không từ model. Tên để trống thì công thức cũng trống.
            FormulaFor(grammar),
            (r.TryGetProperty("why", out var w) ? w.GetString() ?? "" : "").Trim(),
            kept,
            dropped,
            en,
            parts,
            droppedParts);
    }

    /// <summary>
    /// Đọc phần gán vai, và VỨT mẩu nào nhãn không có trong danh sách hoặc chữ không có
    /// trong câu. Trả về chỉ số trong <paramref name="en"/>.
    ///
    /// <para>⚠️ <b>Mỗi mẩu phải nằm SAU mẩu trước</b> — tìm từ chỗ mẩu trước kết thúc, chứ
    /// không tìm từ đầu câu. Nhờ vậy vừa đúng thứ tự vừa không chồng nhau, mà cả hai đều
    /// cần: hai mẩu chồng nhau thì không có cách nào tô lên câu, còn tìm từ đầu câu thì
    /// hai mẩu cùng chữ ("that") đều trỏ về lần xuất hiện đầu.</para>
    ///
    /// <para>⚠️ <b>Dùng <see cref="Soft"/>, KHÔNG dùng <see cref="Flat"/>.</b> Flat gom
    /// khoảng trắng và bỏ dấu câu nên nó ĐỔI ĐỘ DÀI chuỗi, mà đổi độ dài thì chỉ số tìm
    /// được không còn trỏ đúng chỗ trong câu gốc — mẩu tô ra sẽ lệch sang chữ bên cạnh.
    /// Có test với câu có dấu phẩy và dấu nháy cong.</para>
    /// </summary>
    private static (IReadOnlyList<AiExplainPart>, int) ParseParts(string en, JsonElement r)
    {
        var kept = new List<AiExplainPart>();
        var dropped = 0;

        if (!r.TryGetProperty("parts", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return (kept, dropped);

        var soft = Soft(en);
        var from = 0;

        foreach (var p in arr.EnumerateArray())
        {
            var text = (p.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : "").Trim();
            var slot = CanonSlot(p.TryGetProperty("slot", out var sl) ? sl.GetString() : null);

            // ⚠️ Nhãn không có trong danh sách đóng thì VỨT, không hiện ra. Cùng lý do với
            // tên cấu trúc: một nhãn sai tô lên chữ là thứ người học nhìn rồi học theo, và
            // không có gì báo. Đo thật trên model 4B với lời nhắc mở: nó bịa cả "Nguy thức".
            if (text.Length == 0 || slot.Length == 0)
            {
                dropped++;
                continue;
            }

            var at = from <= soft.Length
                ? soft.IndexOf(Soft(text), from, StringComparison.Ordinal)
                : -1;
            if (at < 0)
            {
                dropped++;
                continue;
            }

            kept.Add(new AiExplainPart(at, text.Length, slot, GlossFor(slot)));
            from = at + text.Length;
        }

        return (kept, dropped);
    }

    /// <summary>
    /// Dạng để TÌM CHỖ: hạ chữ thường và gom dấu nháy cong về dấu nháy thẳng, <b>giữ nguyên
    /// độ dài</b> — mỗi ký tự vào một ký tự ra.
    ///
    /// <para>Khác <see cref="Flat"/> ở đúng chỗ đó, và đó là cả lý do nó tồn tại: Flat dùng
    /// để trả lời "mẩu này có trong câu không", còn Soft dùng để trả lời "ở chỗ nào".</para>
    /// </summary>
    private static string Soft(string? s)
    {
        var sb = new StringBuilder((s ?? "").Length);
        foreach (var ch in s ?? "")
        {
            sb.Append(ch == '\u2019' ? '\'' : char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Dạng đem đi đối chiếu: hạ chữ thường, bỏ dấu câu, gom khoảng trắng về một dấu cách.
    ///
    /// <para>Bỏ dấu câu vì model hay trích kèm hoặc bỏ bớt dấu phẩy cuối mẩu, mà dấu phẩy
    /// không phải thứ quyết định mẩu đó có thật hay không.</para>
    ///
    /// <para>⚠️ <b>Dấu nháy CONG và dấu nháy THẲNG phải gom về một.</b> Bài học dán từ chỗ
    /// khác thường mang dấu cong (<c>’</c>), còn model thì gõ dấu thẳng (<c>'</c>) — không
    /// gom lại thì "I’ve" trong câu và "I've" model trích ra là hai chuỗi khác nhau, nên
    /// mọi ý về chữ viết tắt bị vứt oan mà nhìn như model bịa. Có test.</para>
    ///
    /// <para>Giữ dấu nháy và gạch nối làm KÝ TỰ CỦA CHỮ, không đổi thành dấu cách: nhờ vậy
    /// "well known" không khớp "well-known". Model viết lại mẩu chữ theo ý nó đúng là thứ
    /// phép đối chiếu này sinh ra để chặn. Có test.</para>
    /// </summary>
    private static string Flat(string s)
    {
        var sb = new StringBuilder((s ?? "").Length);
        foreach (var ch in (s ?? "").ToLowerInvariant())
        {
            if (ch == '\u2019') { sb.Append('\''); continue; }
            sb.Append(char.IsLetterOrDigit(ch) || ch is '\'' or '-' ? ch : ' ');
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Danh sách cấu trúc ĐÓNG mà model phải chọn một.
    ///
    /// <para>⚠️ <b>Để model tự đặt tên cấu trúc là chỗ nó sai nhiều nhất.</b> Đo thật trên
    /// 10 câu lấy từ chính bài học: với lời nhắc mở, nó gọi câu
    /// <c>"Do you check your emails before sending them?"</c> là <i>"câu hỏi đuôi
    /// (question tag)"</i> — trong câu không có tag nào — và gọi
    /// <c>"I think I would sell model cars"</c> là <i>"hiện tại đơn"</i>. Nó còn đẻ ra
    /// những cái tên không phải tiếng Việt ("Nguy thức", "Hỏi hành động").</para>
    ///
    /// <para>Cùng một cách chữa với <c>codeLang()</c> bên bộ tách bài: đối chiếu với một
    /// danh sách đóng. Tên nào không có trong danh sách thì bỏ đi chứ không hiện lên —
    /// xem <see cref="ParseExplain"/>.</para>
    /// </summary>
    /// <summary>
    /// Danh sách cấu trúc đóng, kèm CÔNG THỨC của từng cái.
    ///
    /// <para>⚠️ <b>Công thức là HẰNG SỐ ở đây, model KHÔNG BAO GIỜ viết ra nó.</b> Công
    /// thức là thuộc tính của cấu trúc chứ không phải của câu, mà danh sách cấu trúc đã
    /// đóng — nên mỗi dòng có đúng một công thức, đúng do cách dựng chứ không do model
    /// đoán. Để model tự viết là mở lại đúng cái bẫy mà cả tính năng này sinh ra để
    /// đóng: một công thức sai thì người học chép vào vở và không có gì báo.</para>
    ///
    /// <para>Ghép tên với công thức trong MỘT mảng, không phải hai bảng song song: hai
    /// bảng thì thêm một dòng ở bảng này mà quên bảng kia là một cấu trúc không có công
    /// thức, và không có gì báo.</para>
    /// </summary>
    private static readonly (string Name, string Formula)[] Grammar =
    [
        ("Hiện tại đơn (present simple)", "S + V(s/es)  —  phủ định: S + do/does not + V"),
        ("Hiện tại tiếp diễn (present continuous)", "S + am/is/are + V-ing"),
        ("Hiện tại hoàn thành (present perfect)", "S + have/has + V3/V-ed"),
        ("Hiện tại hoàn thành tiếp diễn (present perfect continuous)", "S + have/has been + V-ing"),
        ("Quá khứ đơn (past simple)", "S + V2/V-ed  —  phủ định: S + did not + V"),
        ("Quá khứ tiếp diễn (past continuous)", "S + was/were + V-ing"),
        ("Quá khứ hoàn thành (past perfect)", "S + had + V3/V-ed"),
        ("Tương lai đơn (future simple)", "S + will + V"),
        ("Tương lai gần (be going to)", "S + am/is/are going to + V"),
        ("Câu điều kiện loại 1 (first conditional)", "If + S + V(s/es), S + will + V"),
        ("Câu điều kiện loại 2 (second conditional)", "If + S + V2/were, S + would + V"),
        ("Câu điều kiện loại 3 (third conditional)", "If + S + had + V3, S + would have + V3"),
        ("Câu bị động (passive voice)", "S + be + V3/V-ed (+ by + O)"),
        ("Câu hỏi Yes/No (yes-no question)", "Do/Does/Did/Am/Is/Are/Have/Will… + S + V ?"),
        ("Câu hỏi Wh- (wh-question)", "Wh- + do/does/did/be/modal + S + V ?"),
        ("Mệnh đề quan hệ (relative clause)", "N + who/which/that (+ S) + V…"),
        ("Động từ khuyết thiếu (modal verb)", "S + can/could/may/might/must/should/would + V"),
        ("Câu mệnh lệnh (imperative)", "V + O…  —  phủ định: Do not + V"),
        ("So sánh hơn hoặc nhất (comparative or superlative)",
            "hơn: S + be + adj-er / more adj + than + O  —  nhất: S + be + the adj-est / the most adj"),
        ("Động từ nguyên mẫu có to (to-infinitive)", "S + V + to + V"),
        ("Danh động từ (gerund)", "V-ing làm chủ ngữ: V-ing + V…  —  làm tân ngữ: S + V + V-ing"),
    ];

    /// <summary>
    /// Tên của 21 cấu trúc, đúng thứ tự trong <see cref="Grammar"/>. Lời nhắc liệt kê
    /// danh sách này ra, và <see cref="Canon"/> đối chiếu với nó.
    /// </summary>
    public static readonly IReadOnlyList<string> Structures = Grammar.Select(x => x.Name).ToArray();

    /// <summary>
    /// Công thức của một cấu trúc. Tên không có trong danh sách (kể cả chuỗi rỗng, nghĩa
    /// là model không gọi được tên nào) thì trả về chuỗi rỗng — <b>không đoán</b>.
    /// </summary>
    public static string FormulaFor(string? structure)
    {
        var s = (structure ?? "").Trim();
        foreach (var g in Grammar)
        {
            if (g.Name.Equals(s, StringComparison.OrdinalIgnoreCase)) return g.Formula;
        }
        return "";
    }


    /// <summary>
    /// Vai ngữ pháp mà model được phép gán cho một mẩu chữ, kèm nghĩa của nhãn.
    ///
    /// <para>⚠️ <b>Danh sách ĐÓNG, đúng một lý do với <see cref="Structures"/>:</b> một nhãn
    /// gán sai lên một chữ thì KHÔNG CÓ GÌ BÁO — người học đọc "was" là V2 rồi học theo, và
    /// chỉ biết rất lâu sau. Nhãn nào không có trong danh sách này thì vứt cả mẩu đó, và
    /// đếm lại để màn hình nói ra. Đo thật trên model 4B với lời nhắc mở: nó bịa ra được cả
    /// những cái tên không phải tên ngữ pháp nào.</para>
    ///
    /// <para>⚠️ <b>Mọi nhãn ở đây phải CÓ MẶT trong ít nhất một công thức</b> ở
    /// <see cref="Grammar"/>. Đó là thứ nối cái tô trên câu với công thức in ngay bên trên:
    /// một nhãn không nằm trong công thức nào là một ký hiệu người học không biết dò vào
    /// đâu. Có test.</para>
    ///
    /// <para>⚠️ <b>Vì sao KHÔNG lọc theo công thức của riêng cấu trúc đã chọn</b> — nghe
    /// chặt hơn nhưng sai hướng: công thức của hiện tại tiếp diễn viết <c>am/is/are</c> chứ
    /// không viết <c>be</c>, nên lọc như vậy sẽ vứt nhãn <c>be</c> model gán cho chữ "is" —
    /// một nhãn ĐÚNG bị vứt. Vứt nhãn đúng là hỏng về phía làm tính năng trông như không
    /// chạy, mà đó là hướng hỏng tệ hơn ở đây: danh sách gộp thì mỗi nhãn vẫn là một ký
    /// hiệu CÓ THẬT, chỉ là người học dò nó qua bảng nghĩa in bên dưới.</para>
    /// </summary>
    private static readonly (string Slot, string Gloss)[] Slots =
    [
        ("S", "chủ ngữ — ai hoặc cái gì"),
        ("V", "động từ, dạng nguyên thể"),
        ("O", "tân ngữ — chịu tác động của động từ"),
        ("N", "danh từ được bổ nghĩa"),
        ("V(s/es)", "động từ chia theo chủ ngữ số ít"),
        ("V2/V-ed", "động từ ở dạng quá khứ"),
        ("V3/V-ed", "động từ ở dạng phân từ hai"),
        ("V-ing", "động từ thêm -ing"),
        ("be", "động từ to be"),
        ("am/is/are", "to be ở hiện tại"),
        ("was/were", "to be ở quá khứ"),
        ("have/has", "trợ động từ have của thì hoàn thành"),
        ("have/has been", "have/has + been của hoàn thành tiếp diễn"),
        ("had", "trợ động từ had của quá khứ hoàn thành"),
        ("do/does/did", "trợ động từ do, dùng cho câu hỏi và câu phủ định"),
        ("will", "trợ động từ của tương lai"),
        ("would", "trợ động từ của điều kiện và lời nói lịch sự"),
        ("modal", "động từ khuyết thiếu: can, could, may, might, must, should"),
        ("going to", "sắp làm gì — dự định đã có"),
        ("to + V", "động từ nguyên mẫu có to"),
        ("not", "từ phủ định"),
        ("If", "liên từ mở mệnh đề điều kiện"),
        ("than", "từ nối của so sánh hơn"),
        ("by", "giới từ chỉ người làm, trong câu bị động"),
        ("Wh-", "từ hỏi: what, where, when, why, who, how"),
        ("who/which/that", "đại từ quan hệ"),
        ("adj-er", "tính từ ngắn, dạng so sánh hơn"),
        ("more adj", "tính từ dài, dạng so sánh hơn"),
        ("the adj-est", "tính từ ngắn, dạng so sánh nhất"),
        ("the most adj", "tính từ dài, dạng so sánh nhất"),
    ];

    /// <summary>Tên của các vai, đúng thứ tự trong <see cref="Slots"/>. Lời nhắc liệt kê nó ra.</summary>
    public static readonly IReadOnlyList<string> SlotNames = Slots.Select(x => x.Slot).ToArray();

    /// <summary>
    /// Đưa nhãn model nói về ĐÚNG một dòng trong <see cref="Slots"/>, hoặc chuỗi rỗng.
    ///
    /// <para>Tha hoa thường và tha khoảng trắng (<c>to+V</c>, <c>to + V</c>, <c>TO  +  V</c>
    /// là một). Không tha gì khác: mọi đường ra vẫn là một nhãn CÓ THẬT trong danh sách, nên
    /// model không có cách nào bịa ra một vai mới. Có test là không nhãn nào trùng nhãn khác
    /// sau khi bỏ khoảng trắng — trùng thì phép tha này im lặng chọn dòng gặp trước.</para>
    /// </summary>
    public static string CanonSlot(string? said)
    {
        var s = Tight(said);
        if (s.Length == 0) return "";

        foreach (var x in Slots)
        {
            if (Tight(x.Slot) == s) return x.Slot;
        }
        return "";
    }

    /// <summary>
    /// Nhãn đó nghĩa là gì. Nhãn không có trong danh sách thì trả về chuỗi rỗng —
    /// <b>không đoán</b>, giống <see cref="FormulaFor"/>.
    /// </summary>
    public static string GlossFor(string? slot)
    {
        var s = (slot ?? "").Trim();
        foreach (var x in Slots)
        {
            if (x.Slot.Equals(s, StringComparison.OrdinalIgnoreCase)) return x.Gloss;
        }
        return "";
    }

    /// <summary>Hạ chữ thường và bỏ sạch khoảng trắng — chỉ để đối chiếu nhãn vai.</summary>
    private static string Tight(string? s)
    {
        var sb = new StringBuilder((s ?? "").Length);
        foreach (var ch in s ?? "")
        {
            if (!char.IsWhiteSpace(ch)) sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Lời nhắc cho phần giải thích.
    ///
    /// <para>⚠️ <b>MỘT CÂU một lần, không đưa cả đoạn.</b> Dòng trong bài thường có hai ba
    /// câu khác thì nhau ("I live in Bình Tân district. I’ve lived there since I was a
    /// child."), mà đòi một tên cấu trúc cho cả đoạn thì chính câu hỏi đã sai. Đo thật:
    /// đưa cả dòng mất 18-49 giây một lời gọi, đưa một câu thì nhanh hơn hẳn.</para>
    ///
    /// <para>⚠️ <b>Tối đa 3 ý, và nói rõ thà ít còn hơn sai.</b> Với "0 đến 4 ý" model lấp
    /// cho đủ: trong lần đo đầu nó viết <i>"'enjoy' được dùng ở ngôi thứ nhất số nhiều"</i>
    /// và <i>"động từ 'sleep' mang nghĩa chuyển động tức thời"</i> — hai câu vô nghĩa, sinh
    /// ra chỉ vì còn chỗ trống phải điền.</para>
    ///
    /// <para>⚠️ <b>Câu lệnh "trích nguyên văn" không phải lời khuyên lịch sự</b> — nó là
    /// thứ làm cho phép đối chiếu ở <see cref="ParseExplain"/> dùng được. Bỏ nó đi thì
    /// model diễn đạt lại mẩu chữ theo ý nó, phép đối chiếu vứt sạch mọi ý, và tính năng
    /// trông như model không nói được gì.</para>
    /// <para>⚠️ <b>Luật "khớp cả thì lẫn dạng câu thì chọn DẠNG CÂU" là chốt về giá trị
    /// của cả tính năng, không phải chuyện văn phong.</b> Đo thật trên Gemini đã deploy,
    /// bốn câu cùng một kiểu sai: <c>Do you check your emails before sending them?</c> ra
    /// "Hiện tại đơn" 3/3 lần (không phải câu hỏi Yes/No), <c>Where did you buy that
    /// shirt?</c> ra "Quá khứ đơn", còn <c>I want to learn more about it.</c> và
    /// <c>Reading every day helps a lot.</c> đều ra "Hiện tại đơn". Mọi câu đó ĐÚNG mà VÔ
    /// DỤNG: người học bấm vào để biết câu này có gì đặc biệt, lại nhận câu trả lời nhạt
    /// nhất trong những câu cùng đúng. Nhãn thì không mất, chỉ chuyển xuống mục why.</para>
    /// </summary>
    private static string ExplainPromptFor(AiExplainItem it) =>
        "Bạn là giáo viên tiếng Anh, giải thích cho một người Việt đang học.\n\n" +
        $"Câu tiếng Anh: {it.En}\n" +
        (string.IsNullOrWhiteSpace(it.Vi) ? "" : $"Nghĩa tiếng Việt: {it.Vi}\n") +
        "\nNói xem câu đó đang dùng ngữ pháp gì:\n" +
        "- grammar: CHÉP ĐÚNG MỘT dòng trong danh sách dưới đây, không được viết tên khác, " +
        "không được tự đặt tên. Không dòng nào đúng thì để chuỗi rỗng.\n" +
        string.Concat(Structures.Select(x => $"    {x}\n")) +
        "  Câu vừa khớp một THÌ (hiện tại đơn, quá khứ đơn...) vừa khớp một DẠNG CÂU (câu " +
        "hỏi, bị động, điều kiện, mệnh đề quan hệ, danh động từ, nguyên mẫu có to, mệnh " +
        "lệnh, so sánh, động từ khuyết thiếu) thì chọn DẠNG CÂU, rồi nói cái thì ở mục why. " +
        "Cái thì là cái ít nói lên điều gì hơn trong hai cái cùng đúng.\n" +
        "  Câu kết thúc bằng dấu ? thì KHÔNG BAO GIỜ chọn một cái thì: mở đầu bằng từ hỏi " +
        "(what, where, when, why, who, how...) thì chọn câu hỏi Wh-, còn lại chọn câu hỏi " +
        "Yes/No — trừ khi một dạng câu khác (bị động, điều kiện...) mới là cái đáng nói.\n" +
        "- why: vì sao câu này dùng cấu trúc đó và nó diễn đạt ý gì. TIẾNG VIỆT, tối đa 2 câu.\n" +
        "- points: TỐI ĐA 3 chỗ đáng chú ý, và chỉ những chỗ bạn CHẮC CHẮN. Thà ít còn hơn " +
        "sai: không chắc thì bỏ, danh sách rỗng vẫn tốt hơn một ý đoán bừa. Ưu tiên chia " +
        "thì và dạng động từ, mạo từ, giới từ, cụm từ cố định. Mỗi chỗ gồm:\n" +
        "  - part: TRÍCH NGUYÊN VĂN một mẩu chữ CÓ THẬT trong câu tiếng Anh ở trên, chép " +
        "đúng từng chữ. TUYỆT ĐỐI không viết lại, không dịch, không bịa mẩu chữ không có " +
        "trong câu.\n" +
        "  - note: giải thích mẩu đó bằng TIẾNG VIỆT, tối đa 2 câu.\n" +
        "- parts: gán vai ngữ pháp cho các mẩu chữ của câu, để TÔ LÊN câu. Chỉ gán những " +
        "mẩu thuộc công thức của cấu trúc bạn chọn ở trên — không cần gán hết câu, mẩu nào " +
        "không chắc thì bỏ. Các mẩu phải đi TỪ TRÁI SANG PHẢI và không chồng lên nhau. " +
        "Mỗi mẩu gồm:\n" +
        "  - text: TRÍCH NGUYÊN VĂN một mẩu chữ liền nhau CÓ THẬT trong câu tiếng Anh ở " +
        "trên, chép đúng từng chữ. TUYỆT ĐỐI không viết lại, không chia lại động từ.\n" +
        "  - slot: CHÉP ĐÚNG MỘT nhãn trong danh sách dưới đây, không được tự đặt nhãn khác:\n" +
        string.Concat(SlotNames.Select(x => $"      {x}\n")) +
        "\nTrả về đúng JSON theo schema.";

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
