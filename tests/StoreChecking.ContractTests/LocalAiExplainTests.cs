using System.Text.Json;
using StoreChecking.Application.Abstractions;
using StoreChecking.Application.English;
using StoreChecking.Infrastructure.Ai;

namespace StoreChecking.ContractTests;

/// <summary>
/// Giải thích ngữ pháp một câu — phần có luật.
///
/// <para>Không cần database, không cần máy chủ model, nên chạy được ở mọi máy. Luật duy
/// nhất ở đây cũng là chốt quan trọng nhất của cả tính năng: <b>mẩu chữ model trích ra
/// phải CÓ THẬT trong câu</b>. Một lời giải thích ngữ pháp sai thì không có gì báo —
/// người học đọc xong tin là đúng rồi học theo — nên chỗ nào kiểm được bằng máy thì
/// phải kiểm.</para>
/// </summary>
public class LocalAiExplainTests
{
    private const string En = "I have been working here for three years.";

    private static string Json(string grammar, string why, params (string part, string note)[] points)
    {
        var ps = string.Join(",", points.Select(p =>
            $"{{\"part\":{JsonSerializer.Serialize(p.part)},\"note\":{JsonSerializer.Serialize(p.note)}}}"));
        return $"{{\"grammar\":{JsonSerializer.Serialize(grammar)},"
             + $"\"why\":{JsonSerializer.Serialize(why)},\"points\":[{ps}]}}";
    }

    /// <summary>Model giả, trả về đúng thứ test bày ra.</summary>
    private sealed class FakeAi(AiExplainResult result) : ILocalAi
    {
        public bool Configured => true;
        public string Model => "fake-model";
        public int MaxItems => 12;
        public int DeadlineMs => 45_000;
        public AiExplainItem? Got { get; private set; }

        public Task<LocalAiStatus> ProbeAsync(CancellationToken ct = default) =>
            Task.FromResult(new LocalAiStatus(true, true, Model, [Model], ""));

        public Task<AiGradeResult> GradeOneAsync(AiGradeItem item, CancellationToken ct = default) =>
            Task.FromResult(new AiGradeResult(item.Index, true, 100, item.Answer, ""));

        public Task<AiExplainResult> ExplainAsync(AiExplainItem item, CancellationToken ct = default)
        {
            Got = item;
            return Task.FromResult(result);
        }
    }

    // ---------- Chốt chính: mẩu trích phải có thật trong câu ----------

    /// <summary>
    /// ⚠️ Ý nào trích chữ KHÔNG có trong câu thì bị vứt, và số bị vứt được đếm.
    ///
    /// <para>Đây là chốt chống bịa duy nhất kiểm được bằng máy. Bỏ nó đi thì một mẩu chữ
    /// model tự nghĩ ra vẫn hiện lên màn hình như thể nó nằm trong câu, và người học đi
    /// tìm mẩu đó trong câu mãi không thấy.</para>
    /// </summary>
    [Fact]
    public void Vut_y_trich_chu_khong_co_trong_cau()
    {
        var r = OllamaAi.ParseExplain(En, Json(
            "Hiện tại hoàn thành tiếp diễn", "Bắt đầu trong quá khứ, vẫn đang tiếp tục.",
            ("have been working", "have been + V-ing"),
            ("will be working", "tương lai tiếp diễn")));

        Assert.Single(r.Points);
        Assert.Equal("have been working", r.Points[0].Part);
        Assert.Equal(1, r.Dropped);
    }

    /// <summary>Khác hoa thường và dấu câu thì vẫn là cùng một mẩu — đừng vứt oan.</summary>
    [Fact]
    public void Giu_y_chi_khac_hoa_thuong_va_dau_cau()
    {
        var r = OllamaAi.ParseExplain(En, Json("x", "y",
            ("For three years,", "`for` + khoảng thời gian"),
            ("I HAVE BEEN", "trợ động từ")));

        Assert.Equal(2, r.Points.Count);
        Assert.Equal(0, r.Dropped);
    }

    /// <summary>
    /// ⚠️ Viết tắt KHÔNG được coi là bằng dạng đầy đủ. "I have" không nằm trong "I've",
    /// và model diễn đạt lại mẩu chữ đúng là thứ phép đối chiếu sinh ra để chặn.
    /// </summary>
    [Fact]
    public void Viet_tat_khong_phai_la_dang_day_du()
    {
        var r = OllamaAi.ParseExplain("I've been working here.", Json("x", "y",
            ("I have been", "hiện tại hoàn thành")));

        Assert.Empty(r.Points);
        Assert.Equal(1, r.Dropped);
    }

    /// <summary>
    /// ⚠️ Dấu nháy cong trong bài và dấu nháy thẳng model gõ ra là CÙNG một dấu.
    ///
    /// <para>Bài dán từ chỗ khác hay mang dấu cong; model thì gõ dấu thẳng. Không gom lại
    /// thì mọi ý về chữ viết tắt bị vứt oan, và màn hình nói là model bịa trong khi nó
    /// trích đúng.</para>
    /// </summary>
    [Fact]
    public void Dau_nhay_cong_va_thang_la_mot()
    {
        var r = OllamaAi.ParseExplain("I’ve been working here.", Json("x", "y",
            ("I've been working", "hiện tại hoàn thành tiếp diễn")));

        Assert.Single(r.Points);
        Assert.Equal(0, r.Dropped);
    }

    /// <summary>
    /// Gạch nối là ký tự CỦA CHỮ: "well known" không phải là "well-known".
    /// <para>Model viết lại mẩu chữ theo ý nó đúng là thứ phép đối chiếu sinh ra để chặn.</para>
    /// </summary>
    [Fact]
    public void Bo_gach_noi_di_thi_khong_con_la_mau_do()
    {
        var r = OllamaAi.ParseExplain("She is a well-known writer.", Json("x", "y",
            ("well known", "tính từ ghép")));

        Assert.Empty(r.Points);
        Assert.Equal(1, r.Dropped);
    }

    /// <summary>
    /// Ý không có lời giải thích thì bỏ, nhưng KHÔNG tính là bịa.
    /// <para>Trộn hai thứ vào một con số thì con số đó thôi nói được điều gì: "model vừa
    /// bịa" và "model trả thiếu một trường" đòi hai phản ứng khác nhau.</para>
    /// </summary>
    [Fact]
    public void Y_thieu_loi_giai_thich_thi_bo_nhung_khong_tinh_la_bia()
    {
        var r = OllamaAi.ParseExplain(En, Json("x", "y",
            ("working here", "  "),
            ("three years", "khoảng thời gian")));

        Assert.Single(r.Points);
        Assert.Equal(0, r.Dropped);
    }

    /// <summary>Mẩu rỗng cũng là mẩu không trích được gì — vứt, và tính là bịa.</summary>
    [Fact]
    public void Mau_rong_bi_vut()
    {
        var r = OllamaAi.ParseExplain(En, Json("x", "y", ("   ", "có nói gì đó")));

        Assert.Empty(r.Points);
        Assert.Equal(1, r.Dropped);
    }

    /// <summary>Thiếu hẳn mảng `points` thì không ném lỗi — vẫn còn tên cấu trúc để đọc.</summary>
    [Fact]
    public void Thieu_han_mang_points_van_doc_duoc()
    {
        var name = OllamaAi.Structures[2];
        var r = OllamaAi.ParseExplain(En,
            $"{{\"grammar\":{JsonSerializer.Serialize(name)},\"why\":\"\"}}");

        Assert.Equal(name, r.Grammar);
        Assert.Empty(r.Points);
        Assert.Equal(0, r.Dropped);
    }

    // ---------- Chốt thứ hai: tên cấu trúc phải nằm trong danh sách đóng ----------

    /// <summary>
    /// ⚠️ Tên cấu trúc KHÔNG có trong danh sách đóng thì bỏ, không hiện lên.
    ///
    /// <para>Để model tự đặt tên là chỗ nó sai nhiều nhất. Đo thật trên 10 câu lấy từ
    /// chính bài học: nó gọi "Do you check your emails before sending them?" là "câu hỏi
    /// đuôi (question tag)" — trong câu không có tag nào — và đẻ ra những cái tên không
    /// phải tiếng Việt ("Nguy thức", "Hỏi hành động"). Một cái tên sai in đậm ở đầu popup
    /// là thứ người học nhớ lâu nhất.</para>
    /// </summary>
    [Fact]
    public void Ten_cau_truc_tu_bia_thi_bi_bo()
    {
        var r = OllamaAi.ParseExplain(En, Json("Câu hỏi đuôi (question tag)", "vì sao đó"));

        Assert.Equal("", r.Grammar);
        // Phần còn lại vẫn giữ: bỏ cái tên sai không có nghĩa là vứt cả câu trả lời.
        Assert.Equal("vì sao đó", r.Why);
    }

    /// <summary>Chép đúng một dòng trong danh sách thì giữ, kể cả khác hoa thường.</summary>
    [Fact]
    public void Ten_cau_truc_trong_danh_sach_thi_giu()
    {
        foreach (var name in OllamaAi.Structures)
            Assert.Equal(name, OllamaAi.ParseExplain(En, Json(name, "x")).Grammar);

        Assert.Equal(
            OllamaAi.Structures[0],
            OllamaAi.ParseExplain(En, Json(OllamaAi.Structures[0].ToUpperInvariant(), "x")).Grammar);
    }

    // ---------- Gán vai ngữ pháp lên câu ----------

    /// <summary>Câu trả lời chỉ có phần gán vai, để test đọc đúng phần đó.</summary>
    private static string JsonParts(params (string text, string slot)[] parts)
    {
        var ps = string.Join(",", parts.Select(p =>
            $"{{\"text\":{JsonSerializer.Serialize(p.text)},\"slot\":{JsonSerializer.Serialize(p.slot)}}}"));
        return $"{{\"grammar\":\"\",\"why\":\"x\",\"points\":[],\"parts\":[{ps}]}}";
    }

    /// <summary>
    /// Mẩu nào cũng ra CHỈ SỐ trong câu gốc, và cắt đúng chữ đó ra.
    /// <para>Chỉ số chứ không phải chữ, vì client chỉ việc cắt — xem
    /// <see cref="AiExplainPart"/>.</para>
    /// </summary>
    [Fact]
    public void Gan_vai_tra_ve_chi_so_cat_dung_chu()
    {
        var r = OllamaAi.ParseExplain(En, JsonParts(
            ("I", "S"), ("have been", "have/has been"), ("working", "V-ing")));

        Assert.Equal(0, r.DroppedParts);
        Assert.Equal(3, r.Parts.Count);
        Assert.Equal(En, r.Src);

        foreach (var (p, want) in r.Parts.Zip(new[] { "I", "have been", "working" }))
        {
            Assert.Equal(want, En.Substring(p.At, p.Len));
        }
        Assert.Equal(["S", "have/has been", "V-ing"], r.Parts.Select(p => p.Slot));
    }

    /// <summary>
    /// ⚠️ Nhãn không có trong danh sách đóng thì VỨT mẩu đó, và ĐẾM lại.
    /// <para>Một nhãn sai tô lên một chữ thì không có gì báo: người học đọc "was" là V2 rồi
    /// học theo. Đếm lại để màn hình nói ra được là đã bỏ mấy mẩu.</para>
    /// </summary>
    [Fact]
    public void Nhan_khong_co_trong_danh_sach_thi_vut_va_dem()
    {
        var r = OllamaAi.ParseExplain(En, JsonParts(
            ("I", "S"), ("have been", "V5"), ("working", "Nguy thức")));

        Assert.Equal(2, r.DroppedParts);
        Assert.Equal(["S"], r.Parts.Select(p => p.Slot));
    }

    /// <summary>Mẩu chữ không có trong câu thì vứt — cùng luật với <c>points</c>.</summary>
    [Fact]
    public void Mau_chu_khong_co_trong_cau_thi_vut_va_dem()
    {
        var r = OllamaAi.ParseExplain(En, JsonParts(("I", "S"), ("am working", "V-ing")));

        Assert.Equal(1, r.DroppedParts);
        Assert.Single(r.Parts);
    }

    /// <summary>
    /// ⚠️ Cùng một chữ xuất hiện hai lần thì mẩu sau lấy LẦN SAU, không lấy lại lần đầu.
    /// <para>Đó là cả tác dụng của việc tìm từ chỗ mẩu trước kết thúc: tìm lại từ đầu câu
    /// thì hai mẩu cùng chồng lên một chữ, và không có cách nào tô ra.</para>
    /// </summary>
    [Fact]
    public void Mau_cung_mot_chu_thi_lay_lan_sau()
    {
        const string en = "That is the book that I read.";
        var r = OllamaAi.ParseExplain(en, JsonParts(("That", "S"), ("that", "who/which/that")));

        Assert.Equal(2, r.Parts.Count);
        Assert.Equal(0, r.Parts[0].At);
        Assert.Equal(17, r.Parts[1].At);
        Assert.Equal("that", en.Substring(r.Parts[1].At, r.Parts[1].Len));
    }

    /// <summary>Mẩu nằm TRƯỚC mẩu đã lấy thì vứt — không được tô lùi về sau lưng.</summary>
    [Fact]
    public void Mau_nam_truoc_mau_truoc_do_thi_vut()
    {
        var r = OllamaAi.ParseExplain(En, JsonParts(("working", "V-ing"), ("I", "S")));

        Assert.Equal(1, r.DroppedParts);
        Assert.Equal(["V-ing"], r.Parts.Select(p => p.Slot));
    }

    /// <summary>
    /// ⚠️ Chỉ số phải đếm trên câu GỐC, kể cả khi câu có dấu phẩy và dấu nháy cong.
    ///
    /// <para>Đây là chốt giữ <c>Soft</c> khác <c>Flat</c>: Flat bỏ dấu câu và gom khoảng
    /// trắng nên nó đổi độ dài — dùng Flat để tìm chỗ thì "was" trong câu này ra 25 thay vì
    /// 26, và mẩu tô ra lệch sang chữ bên cạnh.</para>
    /// </summary>
    [Fact]
    public void Chi_so_dem_tren_cau_goc_ke_ca_khi_co_dau_cau()
    {
        const string en = "I\u2019ve lived there, since I was a child.";
        var r = OllamaAi.ParseExplain(en, JsonParts(("I've", "S"), ("was", "was/were")));

        Assert.Equal(0, r.DroppedParts);
        Assert.Equal(0, r.Parts[0].At);
        Assert.Equal(4, r.Parts[0].Len);
        Assert.Equal("I\u2019ve", en.Substring(0, 4));

        Assert.Equal(26, r.Parts[1].At);
        Assert.Equal("was", en.Substring(r.Parts[1].At, r.Parts[1].Len));
    }

    /// <summary>Nhãn gõ liền không khoảng trắng vẫn nhận ra — <c>to+V</c> là <c>to + V</c>.</summary>
    [Fact]
    public void Nhan_go_lien_khong_khoang_trang_van_nhan_ra()
    {
        const string en = "I want to learn more about it.";
        var r = OllamaAi.ParseExplain(en, JsonParts(("to learn", "to+V")));

        Assert.Equal("to + V", Assert.Single(r.Parts).Slot);
    }

    /// <summary>
    /// ⚠️ Không nhãn nào trùng nhãn khác sau khi bỏ khoảng trắng.
    /// <para>Trùng thì phép tha khoảng trắng của <see cref="OllamaAi.CanonSlot"/> im lặng
    /// chọn dòng gặp trước, và một vai bị gán nhãn của vai khác.</para>
    /// </summary>
    [Fact]
    public void Khong_nhan_nao_trung_nhan_khac_khi_bo_khoang_trang()
    {
        var tight = OllamaAi.SlotNames
            .Select(x => new string(x.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant())
            .ToList();

        Assert.Equal(tight.Count, tight.Distinct().Count());
    }

    /// <summary>
    /// ⚠️ Mọi nhãn vai phải CÓ MẶT trong ít nhất một công thức.
    ///
    /// <para>Đó là thứ nối cái tô trên câu với công thức in ngay bên trên nó: một nhãn
    /// không nằm trong công thức nào là một ký hiệu người học không biết dò vào đâu.</para>
    /// </summary>
    [Fact]
    public void Moi_nhan_vai_deu_co_mat_trong_mot_cong_thuc()
    {
        var formulas = OllamaAi.Structures.Select(OllamaAi.FormulaFor).ToList();

        foreach (var slot in OllamaAi.SlotNames)
        {
            Assert.True(
                formulas.Any(f => f.Contains(slot, StringComparison.OrdinalIgnoreCase)),
                $"nhãn \"{slot}\" không có trong công thức nào");
        }
    }

    /// <summary>
    /// Nghĩa của nhãn lấy từ bảng, và nhãn lạ thì KHÔNG đoán nghĩa — giống
    /// <see cref="OllamaAi.FormulaFor"/>.
    /// </summary>
    [Fact]
    public void Nghia_cua_nhan_lay_tu_bang_nhan_la_thi_khong_doan()
    {
        var r = OllamaAi.ParseExplain(En, JsonParts(("I", "s")));

        var p = Assert.Single(r.Parts);
        Assert.Equal("S", p.Slot);
        Assert.Equal(OllamaAi.GlossFor("S"), p.Gloss);
        Assert.NotEmpty(p.Gloss);

        Assert.Equal("", OllamaAi.GlossFor("V5"));
        Assert.Equal("", OllamaAi.GlossFor(""));
    }

    /// <summary>
    /// ⚠️ Chỉ tô được vai mà không gọi được tên cấu trúc thì VẪN trả về, không báo
    /// "model không nói được gì". Câu đã tô là đã nói được điều gì.
    /// </summary>
    [Fact]
    public async Task Chi_co_phan_to_vai_thi_van_tra_ve()
    {
        var svc = new SentenceExplainService(new FakeAi(new AiExplainResult(
            "", "", "", [], 0, En, [new AiExplainPart(0, 1, "S", "chủ ngữ")], 0)));

        var r = await svc.ExplainAsync(En, "", CancellationToken.None);

        Assert.Single(r.Parts);
        Assert.Equal(En, r.Src);
    }

    // ---------- Tầng Application ----------

    /// <summary>
    /// ⚠️ Câu trả lời rỗng phải thành LỖI, không thành một popup trống.
    /// <para>Popup trống thì người học không biết là model chưa chạy hay câu này không có
    /// gì để nói — hai chuyện đòi hai việc khác hẳn nhau.</para>
    /// </summary>
    [Fact]
    public async Task Model_khong_noi_gi_thi_nem_loi()
    {
        var svc = new SentenceExplainService(new FakeAi(new AiExplainResult("", "", "", [], 0, "", [], 0)));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ExplainAsync(En, "", CancellationToken.None));
        Assert.Contains("không nói được gì", ex.Message);
    }

    /// <summary>
    /// Vứt sạch mọi ý thì câu báo lỗi phải nói đúng chuyện đó, không nói chung chung.
    /// <para>"Model bịa hết" và "model im lặng" trông giống nhau trên màn hình mà nguyên
    /// nhân khác hẳn: một cái là đổi model, cái kia là đi xem model đã chạy chưa.</para>
    /// </summary>
    [Fact]
    public async Task Vut_sach_moi_y_thi_noi_dung_ly_do()
    {
        var svc = new SentenceExplainService(new FakeAi(new AiExplainResult("", "", "", [], 3, "", [], 0)));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ExplainAsync(En, "", CancellationToken.None));
        Assert.Contains("3 ý", ex.Message);
        Assert.Contains("không có trong câu", ex.Message);
    }

    /// <summary>Chỉ có tên cấu trúc, không có ý nào — vẫn là một câu trả lời dùng được.</summary>
    [Fact]
    public async Task Chi_co_ten_cau_truc_van_tra_ve_duoc()
    {
        var svc = new SentenceExplainService(
            new FakeAi(new AiExplainResult("Thì hiện tại đơn", "", "", [], 0, "", [], 0)));

        var reply = await svc.ExplainAsync(En, "", CancellationToken.None);

        Assert.Equal("Thì hiện tại đơn", reply.Grammar);
        Assert.Equal("fake-model", reply.Model);
    }

    /// <summary>Nghĩa tiếng Việt đi kèm tới tận model — nó là thứ giúp đoán đúng ngữ cảnh.</summary>
    [Fact]
    public async Task Nghia_tieng_viet_duoc_chuyen_toi_model()
    {
        var fake = new FakeAi(new AiExplainResult("x", "", "y", [], 0, "", [], 0));
        var svc = new SentenceExplainService(fake);

        await svc.ExplainAsync(En, "Tôi đã làm ở đây ba năm.", CancellationToken.None);

        Assert.Equal("Tôi đã làm ở đây ba năm.", fake.Got!.Vi);
    }

    /// <summary>Câu quá dài thì cắt, không gửi nguyên cả trang vào model.</summary>
    [Fact]
    public void Cau_qua_dai_thi_cat()
    {
        Assert.Equal(1000, SentenceExplainService.CleanEn(new string('a', 5000)).Length);
        Assert.Equal("", SentenceExplainService.CleanEn("   "));
        Assert.Equal("", SentenceExplainService.CleanEn(null));
    }

    /// <summary>
    /// Model gõ thiếu phần trong ngoặc thì vẫn nhận ra, không để trống.
    ///
    /// <para>Đo thật trên model tại máy: 4/8 câu để trống trong khi <c>why</c> gọi đúng
    /// tên cấu trúc. Nó biết mà không chép nổi cả dòng.</para>
    /// </summary>
    [Fact]
    public void Ten_cau_truc_thieu_phan_trong_ngoac_van_nhan_ra()
    {
        Assert.Equal("Câu hỏi Yes/No (yes-no question)", OllamaAi.Canon("Câu hỏi Yes/No"));
        Assert.Equal("Câu hỏi Yes/No (yes-no question)", OllamaAi.Canon("yes-no question"));
        Assert.Equal("Câu hỏi Yes/No (yes-no question)", OllamaAi.Canon("YES-NO QUESTION"));
        Assert.Equal("Mệnh đề quan hệ (relative clause)", OllamaAi.Canon("  mệnh đề quan hệ  "));
        Assert.Equal("Danh động từ (gerund)", OllamaAi.Canon("gerund"));
    }

    /// <summary>
    /// ⚠️ Tha phần trong ngoặc KHÔNG được thành nhận bừa. Mọi đường ra vẫn phải là một
    /// dòng có thật trong danh sách.
    /// </summary>
    [Fact]
    public void Tha_phan_trong_ngoac_khong_phai_noi_danh_sach()
    {
        Assert.Equal("", OllamaAi.Canon("Câu hỏi đuôi"));
        Assert.Equal("", OllamaAi.Canon("question tag"));
        Assert.Equal("", OllamaAi.Canon("Nguy thức"));
        Assert.Equal("", OllamaAi.Canon("Hiện tại"));          // nửa của nửa thì không
        Assert.Equal("", OllamaAi.Canon("present"));
        Assert.Equal("", OllamaAi.Canon("(present simple)"));  // còn dấu ngoặc thì không
        Assert.Equal("", OllamaAi.Canon(""));
        Assert.Equal("", OllamaAi.Canon(null));
    }

    /// <summary>
    /// Hai dòng không được trùng nửa tên nào, nếu không thì tha phần trong ngoặc sẽ trả
    /// về dòng đầu tiên gặp — im lặng chọn sai một trong hai.
    /// </summary>
    [Fact]
    public void Khong_dong_nao_trung_nua_ten_voi_dong_khac()
    {
        var halves = new List<string>();
        foreach (var x in OllamaAi.Structures)
        {
            var open = x.IndexOf(" (", StringComparison.Ordinal);
            Assert.True(open > 0, $"dòng thiếu phần trong ngoặc: {x}");
            halves.Add(x[..open].ToLowerInvariant());
            halves.Add(x[(open + 2)..^1].ToLowerInvariant());
        }
        Assert.Equal(halves.Count, halves.Distinct().Count());
    }

    /// <summary>
    /// ⚠️ Mỗi cấu trúc PHẢI có công thức. Thiếu một cái thì popup của đúng cấu trúc đó
    /// trống chỗ công thức mà không có gì báo — và chỉ lộ ra khi gặp đúng câu ấy.
    /// </summary>
    [Fact]
    public void Moi_cau_truc_deu_co_cong_thuc()
    {
        foreach (var name in OllamaAi.Structures)
        {
            var f = OllamaAi.FormulaFor(name);
            Assert.False(string.IsNullOrWhiteSpace(f), $"thiếu công thức: {name}");
        }
    }

    /// <summary>
    /// ⚠️ Không gọi được tên cấu trúc thì KHÔNG có công thức. Đoán một công thức cho một
    /// cấu trúc không biết là đúng thứ cả tính năng này sinh ra để tránh.
    /// </summary>
    [Fact]
    public void Khong_biet_cau_truc_thi_khong_co_cong_thuc()
    {
        Assert.Equal("", OllamaAi.FormulaFor(""));
        Assert.Equal("", OllamaAi.FormulaFor(null));
        Assert.Equal("", OllamaAi.FormulaFor("Câu hỏi đuôi (question tag)"));
        Assert.Equal("", OllamaAi.FormulaFor("Hiện tại"));

        // Tên bị bỏ vì ngoài danh sách thì công thức cũng phải trống theo.
        var r = OllamaAi.ParseExplain(En, Json("Câu hỏi đuôi (question tag)", "vì sao đó"));
        Assert.Equal("", r.Grammar);
        Assert.Equal("", r.Formula);
        Assert.Equal("vì sao đó", r.Why);
    }

    /// <summary>
    /// Công thức đi theo tên ĐÃ chuẩn hoá, nên model gõ thiếu phần trong ngoặc vẫn ra
    /// đúng công thức.
    /// </summary>
    [Fact]
    public void Cong_thuc_di_theo_ten_da_chuan_hoa()
    {
        var full = OllamaAi.ParseExplain(En, Json("Hiện tại hoàn thành tiếp diễn (present perfect continuous)", "x"));
        var half = OllamaAi.ParseExplain(En, Json("present perfect continuous", "x"));

        Assert.Equal(full.Grammar, half.Grammar);
        Assert.Equal(full.Formula, half.Formula);
        Assert.Contains("have/has been", full.Formula);
    }

    /// <summary>
    /// ⚠️ Công thức KHÔNG lấy từ model. Model có nhét một trường "formula" vào thì cũng
    /// bị bỏ qua — bảng hằng mới là nguồn duy nhất.
    /// </summary>
    [Fact]
    public void Cong_thuc_lay_tu_bang_chu_khong_phai_tu_model()
    {
        const string bia = "{\"grammar\":\"Câu bị động (passive voice)\",\"formula\":\"S + V + bừa\","
                         + "\"why\":\"x\",\"points\":[]}";
        var r = OllamaAi.ParseExplain(En, bia);

        Assert.Equal("S + be + V3/V-ed (+ by + O)", r.Formula);
        Assert.DoesNotContain("bừa", r.Formula);
    }
}
