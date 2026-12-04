using StoreChecking.Application.Abstractions;
using StoreChecking.Application.English;
using StoreChecking.Infrastructure.Ai;

namespace StoreChecking.ContractTests;

/// <summary>
/// Chấm bài bằng model chạy tại máy — phần có luật.
///
/// <para>Không cần database và không cần máy chủ model nào, nên chạy được ở mọi máy. Đây
/// là chỗ duy nhất có luật trong cả tính năng: cắt bớt đầu vào, một câu hỏng không chặn
/// câu khác, hết giờ thì trả phần đã chấm.</para>
/// </summary>
public class LocalAiGradeTests
{
    /// <summary>Model giả: không gọi mạng, và đếm được đã bị gọi mấy lần.</summary>
    private sealed class FakeAi : ILocalAi
    {
        public bool Configured => true;
        public string Model => "fake-model";
        public int MaxItems { get; init; } = 12;
        public int DeadlineMs { get; init; } = 45_000;
        public int Calls { get; private set; }
        public Func<AiGradeItem, AiGradeResult>? OnGrade { get; init; }
        public Func<AiExplainItem, AiExplainResult>? OnExplain { get; init; }
        public TimeSpan Delay { get; init; } = TimeSpan.Zero;

        public Task<LocalAiStatus> ProbeAsync(CancellationToken ct = default) =>
            Task.FromResult(new LocalAiStatus(true, true, Model, [Model], ""));

        public async Task<AiGradeResult> GradeOneAsync(AiGradeItem item, CancellationToken ct = default)
        {
            Calls++;
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            return OnGrade is null
                ? new AiGradeResult(item.Index, true, 100, item.Answer, "")
                : OnGrade(item);
        }

        public Task<AiExplainResult> ExplainAsync(AiExplainItem item, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(OnExplain is null
                ? new AiExplainResult("Thì hiện tại đơn (present simple)", "", "Việc thường ngày.", [], 0, "", [], 0)
                : OnExplain(item));
        }
    }

    private static AiGradeItem Item(int i, string answer = "I woke up late.") =>
        new(i, "Sáng nay tôi thức dậy muộn.", "This morning I woke up late.", answer);

    // ---------- Cắt bớt đầu vào ----------

    /// <summary>Thiếu một trong ba thì không có gì để chấm — bỏ, không gửi đi.</summary>
    [Fact]
    public void Bo_cau_thieu_de_cau_mau_hay_bai_lam()
    {
        var svc = new DrillGradeService(new FakeAi());

        var kept = svc.Clean([
            new AiGradeItem(0, "đề", "mẫu", "bài làm"),
            new AiGradeItem(1, "", "mẫu", "bài làm"),
            new AiGradeItem(2, "đề", "", "bài làm"),
            new AiGradeItem(3, "đề", "mẫu", "   "),
        ]);

        Assert.Single(kept);
        Assert.Equal(0, kept[0].Index);
    }

    [Fact]
    public void Cat_bot_khi_nhieu_hon_MaxItems()
    {
        var svc = new DrillGradeService(new FakeAi { MaxItems = 3 });

        Assert.Equal(3, svc.Clean(Enumerable.Range(0, 10).Select(i => Item(i)).ToList()).Count);
    }

    /// <summary>Chuỗi dài bị cắt, không bị bỏ — cắt còn chấm được, bỏ thì mất câu.</summary>
    [Fact]
    public void Cat_chu_qua_dai_chu_khong_bo_cau()
    {
        var svc = new DrillGradeService(new FakeAi());
        var kept = svc.Clean([new AiGradeItem(0, new string('a', 900), "mẫu", "bài làm")]);

        Assert.Single(kept);
        Assert.Equal(600, kept[0].Vi.Length);
    }

    // ---------- Một câu hỏng không chặn cả mẻ ----------

    /// <summary>
    /// ⚠️ Cùng luật với hộp thư nhãn: một PDF 0 byte từng làm dừng cả mẻ. Ở đây một câu
    /// model không chấm nổi không được làm mất những câu đã chấm xong.
    /// </summary>
    [Fact]
    public async Task Mot_cau_hong_thi_nhung_cau_con_lai_van_co_ket_qua()
    {
        var ai = new FakeAi
        {
            OnGrade = it => it.Index == 1
                ? throw new InvalidOperationException("model nghẹn")
                : new AiGradeResult(it.Index, true, 90, it.Answer, ""),
        };
        var svc = new DrillGradeService(ai);

        var reply = await svc.GradeAsync([Item(0), Item(1), Item(2)]);

        Assert.Equal(3, ai.Calls);                       // câu hỏng không làm dừng vòng lặp
        Assert.Equal([0, 2], reply.Results.Select(r => r.Index));
        Assert.True(reply.Partial);
        Assert.Equal(1, reply.Skipped);
        Assert.Contains("model nghẹn", reply.Detail);    // lý do đi ra tới màn hình
    }

    /// <summary>
    /// Rỗng mà báo thành công là giao diện hiện một bảng trắng như thể bài không có gì sai.
    /// </summary>
    [Fact]
    public async Task Khong_cham_duoc_cau_nao_thi_la_HONG_chu_khong_phai_me_rong()
    {
        var svc = new DrillGradeService(new FakeAi
        {
            OnGrade = _ => throw new InvalidOperationException("model chết"),
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.GradeAsync([Item(0), Item(1)]));

        Assert.Contains("model chết", ex.Message);
    }

    // ---------- Hết giờ ----------

    /// <summary>
    /// ⚠️ Câu ĐẦU luôn được thử, kể cả khi hạn mức đặt quá chặt. Kiểm giờ ngay từ câu đầu
    /// thì một con số nhỏ trả về mẻ rỗng mà không nói được vì sao.
    /// </summary>
    [Fact]
    public async Task Het_gio_thi_tra_phan_da_cham_va_cau_dau_luon_duoc_thu()
    {
        var ai = new FakeAi { DeadlineMs = 1, Delay = TimeSpan.FromMilliseconds(30) };
        var svc = new DrillGradeService(ai);

        var reply = await svc.GradeAsync([Item(0), Item(1), Item(2)]);

        Assert.Equal(1, ai.Calls);
        Assert.Single(reply.Results);
        Assert.True(reply.Partial);
        Assert.Equal(2, reply.Skipped);
        Assert.Contains("Hết giờ", reply.Detail);
    }

    [Fact]
    public async Task Cham_het_thi_khong_bao_la_con_sot()
    {
        var reply = await new DrillGradeService(new FakeAi()).GradeAsync([Item(0), Item(1)]);

        Assert.Equal(2, reply.Results.Count);
        Assert.False(reply.Partial);
        Assert.Equal(0, reply.Skipped);
        Assert.Equal("fake-model", reply.Model);
    }

    // ---------- Đọc câu trả lời của model ----------

    /// <summary>
    /// ⚠️ <b>Số thứ tự do VÒNG LẶP giữ, không lấy từ model.</b> Đây là chỗ khác hẳn hàm
    /// Gemini: bên đó chấm cả mẻ nên buộc phải tin `index` model trả về rồi lọc lại. Chấm
    /// từng câu thì model không có cách nào làm lệch — và lệch thì nhận xét dán sang câu
    /// khác mà nhìn vẫn như đang chạy tốt.
    /// </summary>
    [Fact]
    public void Index_lay_tu_vong_lap_du_model_tu_bia_ra_so_khac()
    {
        var r = OllamaAi.Parse(7, """{"index":99,"ok":true,"score":80,"fixed":"X","note":"Y"}""");

        Assert.Equal(7, r.Index);
    }

    [Fact]
    public void Diem_bi_kep_ve_khoang_0_100()
    {
        Assert.Equal(100, OllamaAi.Parse(0, """{"ok":true,"score":180,"fixed":"","note":""}""").Score);
        Assert.Equal(0, OllamaAi.Parse(0, """{"ok":true,"score":-5,"fixed":"","note":""}""").Score);
    }

    /// <summary>Model trả thiếu trường thì vẫn đọc được — thiếu không phải là hỏng.</summary>
    [Fact]
    public void Thieu_truong_thi_khong_nem_loi()
    {
        var r = OllamaAi.Parse(3, """{"ok":false}""");

        Assert.Equal(3, r.Index);
        Assert.False(r.Ok);
        Assert.Equal(0, r.Score);
        Assert.Equal("", r.Fixed);
        Assert.Equal("", r.Note);
    }

    [Fact]
    public void Cat_khoang_trang_hai_dau_cau_da_sua()
    {
        var r = OllamaAi.Parse(0, """{"ok":false,"score":60,"fixed":"  I woke up late.  ","note":" sai thì "}""");

        Assert.Equal("I woke up late.", r.Fixed);
        Assert.Equal("sai thì", r.Note);
    }
}
