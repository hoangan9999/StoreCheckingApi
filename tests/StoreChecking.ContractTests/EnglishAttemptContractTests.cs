using System.Net;

namespace StoreChecking.ContractTests;

/// <summary>
/// Kết quả sửa sai của phần luyện gõ.
///
/// <para>Người học gõ câu tiếng Anh của mình, bấm chấm bằng AI, và nhận lại <b>câu của
/// chính mình đã sửa</b> kèm lý do sai. Giữ lại cái đó mới có gì để ôn — không giữ thì
/// chấm xong là xong.</para>
///
/// <para>Mỗi dòng là một <b>bản chụp</b> tự đứng một mình, không trỏ vào dòng bài học
/// nào. Phần lớn test ở đây giữ đúng điều đó: sửa bài, xoá bài, dán lại bài đều không
/// được làm mất lịch sử lỗi.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishAttemptContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static object Attempt(
        Guid? topicId = null, string? topicTitle = null,
        string vi = "Tôi hay thức khuya.", string reference = "I often stay up late.",
        string answer = "I stay up late", string? fixedUp = "I stay up late.",
        string? note = "Thiếu trạng từ often.", bool ok = false, int score = 70) =>
        new { topicId, topicTitle, vi, reference, answer, @fixed = fixedUp, note, ok, score };

    private static Task<HttpResponseMessage> Save(HttpClient c, params object[] items) =>
        c.PostJson("/api/english/attempts", new { items });

    /// <summary>Một bài học thật để treo bản ghi vào.</summary>
    private static async Task<Guid> NewTopic(HttpClient c, string title = "How's work going?")
    {
        var body = await Json.Ok(await c.PostJson("/api/english/topics", new
        {
            topics = new[]
            {
                new
                {
                    title,
                    lines = new[] { new { kind = "line", speaker = "you", en = "I stay up late.", vi = "Tôi thức khuya." } },
                },
            },
        }));

        return body[0].GetProperty("id").GetGuid();
    }

    // ---------- Hình dạng trên đường truyền ----------

    [DbFact]
    public async Task Luu_roi_doc_lai_thay_dung_hinh_dang()
    {
        var c = NewUser();
        var topic = await NewTopic(c);

        var saved = await Json.Ok(await Save(c, Attempt(topic, "How's work going?")));
        Assert.Equal(1, saved.GetArrayLength());

        var listed = await Json.Read(await c.GetAsync("/api/english/attempts"));
        Json.HasExactly(listed, "total", "limit", "offset", "items");
        Assert.Equal(1, listed.GetProperty("total").GetInt32());

        var row = listed.GetProperty("items")[0];
        Json.HasExactly(row, "id", "topicId", "topicTitle", "vi", "reference", "answer",
            "fixed", "note", "ok", "score", "createdAt");

        Assert.Equal(topic, row.GetProperty("topicId").GetGuid());
        Assert.Equal("Tôi hay thức khuya.", row.GetProperty("vi").GetString());
        Assert.Equal("I often stay up late.", row.GetProperty("reference").GetString());
        Assert.Equal("I stay up late", row.GetProperty("answer").GetString());

        // Câu đã sửa phải giữ cách diễn đạt của người học, không bị thay bằng câu mẫu.
        // Đó là toàn bộ giá trị của dòng này.
        Assert.Equal("I stay up late.", row.GetProperty("fixed").GetString());
        Assert.Equal("Thiếu trạng từ often.", row.GetProperty("note").GetString());
        Assert.False(row.GetProperty("ok").GetBoolean());
        Assert.Equal(70, row.GetProperty("score").GetInt32());
    }

    /// <summary>
    /// Một lần bấm chấm là cả bài, nên một lời gọi phải ghi được cả mẻ. Gửi từng câu một
    /// qua đường tới laptop hay chập là cách để nửa buổi học được lưu.
    /// </summary>
    [DbFact]
    public async Task Luu_ca_me_trong_mot_loi_goi()
    {
        var c = NewUser();

        await Json.Ok(await Save(c,
            Attempt(vi: "Câu một", answer: "one"),
            Attempt(vi: "Câu hai", answer: "two"),
            Attempt(vi: "Câu ba", answer: "three")));

        var listed = await Json.Read(await c.GetAsync("/api/english/attempts"));
        Assert.Equal(3, listed.GetProperty("total").GetInt32());
    }

    // ---------- Xoá bài học không được xoá lịch sử lỗi ----------

    /// <summary>
    /// ⚠️ Chốt chính của cả tính năng: <c>on delete set null</c>, không phải cascade.
    ///
    /// <para>Người ta xoá bài vì học xong hoặc dán lại bản mới, chứ không phải để quên mình
    /// từng sai gì. Cascade ở đây là một nút "xoá sạch phần ôn tập" nằm ẩn trong nút Xoá
    /// bài, không có gì báo trước.</para>
    /// </summary>
    [DbFact]
    public async Task Xoa_bai_hoc_thi_ban_ghi_loi_O_LAI_chi_mat_duong_ve_bai()
    {
        var c = NewUser();
        var topic = await NewTopic(c, "Bài sẽ bị xoá");
        await Json.Ok(await Save(c, Attempt(topic)));

        Assert.Equal(HttpStatusCode.NoContent,
            (await c.DeleteAsync($"/api/english/topics/{topic}")).StatusCode);

        var listed = await Json.Read(await c.GetAsync("/api/english/attempts"));
        Assert.Equal(1, listed.GetProperty("total").GetInt32());

        var row = listed.GetProperty("items")[0];
        Assert.Equal(System.Text.Json.JsonValueKind.Null, row.GetProperty("topicId").ValueKind);

        // Tên bài còn lại nhờ được chép sang lúc lưu. Thiếu nó thì dòng ôn tập không nói
        // được câu này ở bài nào, mà lúc đó cũng không còn gì để join tới.
        Assert.Equal("Bài sẽ bị xoá", row.GetProperty("topicTitle").GetString());
    }

    /// <summary>
    /// Sửa bài là mọi dòng bị thay sạch (PUT ghi lại toàn phần). Bản chụp phải không hề
    /// hay biết — đây là lý do dòng này không trỏ vào `english_lesson_lines`.
    /// </summary>
    [DbFact]
    public async Task Sua_bai_hoc_khong_lam_mat_ban_ghi_loi()
    {
        var c = NewUser();
        var topic = await NewTopic(c);
        await Json.Ok(await Save(c, Attempt(topic)));

        await Json.Ok(await c.PutJson($"/api/english/topics/{topic}", new
        {
            title = "Đã sửa",
            lines = new[] { new { kind = "line", speaker = "teacher", en = "Something else.", vi = "Câu khác." } },
        }));

        var row = (await Json.Read(await c.GetAsync("/api/english/attempts")))
            .GetProperty("items")[0];

        Assert.Equal(topic, row.GetProperty("topicId").GetGuid());
        Assert.Equal("I stay up late", row.GetProperty("answer").GetString());
    }

    // ---------- Tên bài: của máy chủ, không phải chữ client gửi ----------

    [DbFact]
    public async Task Bai_con_do_thi_lay_ten_cua_may_chu()
    {
        var c = NewUser();
        var topic = await NewTopic(c, "Tên thật");

        await Json.Ok(await Save(c, Attempt(topic, "Tên client bịa ra")));

        var row = (await Json.Read(await c.GetAsync("/api/english/attempts")))
            .GetProperty("items")[0];
        Assert.Equal("Tên thật", row.GetProperty("topicTitle").GetString());
    }

    /// <summary>
    /// ⚠️ Bài không còn (hoặc chưa từng của người này) thì <b>vẫn lưu</b>, chỉ để
    /// <c>topicId</c> rỗng.
    ///
    /// <para>Khác hẳn <c>PUT /topics/{id}/category</c>, nơi id sai bị từ chối — ở đó cái
    /// liên kết CHÍNH LÀ yêu cầu. Ở đây bản sửa sai mới là thứ cần giữ, liên kết chỉ là
    /// hoàn cảnh. Xoá bài trên PC trong khi điện thoại còn mở là chuyện thường, mà mất
    /// luôn bài đã chấm vì chuyện đó thì vô lý.</para>
    /// </summary>
    [DbFact]
    public async Task Bai_khong_ton_tai_thi_van_luu_voi_topicId_rong()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c, Attempt(Guid.NewGuid(), "Bài nào đó")));
        Assert.Equal(1, saved.GetArrayLength());

        var row = (await Json.Read(await c.GetAsync("/api/english/attempts")))
            .GetProperty("items")[0];

        Assert.Equal(System.Text.Json.JsonValueKind.Null, row.GetProperty("topicId").ValueKind);
        // Không còn gì để đọc tên từ đó nữa, nên chữ client gửi là nguồn duy nhất còn lại.
        Assert.Equal("Bài nào đó", row.GetProperty("topicTitle").GetString());
    }

    /// <summary>Bài của người khác cũng chỉ là một id không tra ra được — không được lưu liên kết.</summary>
    [DbFact]
    public async Task Bai_cua_nguoi_khac_thi_khong_giu_lien_ket()
    {
        var mine = NewUser();
        var theirs = NewUser();
        var theirTopic = await NewTopic(theirs, "Bài của người khác");

        await Json.Ok(await Save(mine, Attempt(theirTopic, "Tôi gửi lên")));

        var row = (await Json.Read(await mine.GetAsync("/api/english/attempts")))
            .GetProperty("items")[0];
        Assert.Equal(System.Text.Json.JsonValueKind.Null, row.GetProperty("topicId").ValueKind);
    }

    // ---------- Đầu vào thiếu ----------

    /// <summary>
    /// Một câu thiếu đề hay thiếu bài làm thì bỏ riêng câu đó, không làm hỏng cả mẻ —
    /// ngã vì một dòng là mất luôn những dòng tốt bên cạnh.
    /// </summary>
    [DbFact]
    public async Task Cau_thieu_du_lieu_bi_bo_rieng_no_khong_lam_hong_ca_me()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c,
            Attempt(vi: "Câu đủ", answer: "fine"),
            Attempt(vi: "   ", answer: "thiếu đề"),
            Attempt(vi: "Thiếu bài làm", answer: "  "),
            Attempt(vi: "Thiếu câu mẫu", reference: "", answer: "x")));

        Assert.Equal(1, saved.GetArrayLength());
        Assert.Equal("Câu đủ", saved[0].GetProperty("vi").GetString());
    }

    [DbFact]
    public async Task Khong_con_cau_nao_hop_le_thi_tu_choi()
    {
        var c = NewUser();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Save(c, Attempt(vi: " ", answer: " "))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await Save(c)).StatusCode);
    }

    /// <summary>
    /// Điểm ngoài khoảng bị kẹp, không ném 500. db/028 có check constraint, nên một client
    /// gửi 120 mà không kẹp là database từ chối và người học thấy một lỗi máy chủ trần.
    /// </summary>
    [DbFact]
    public async Task Diem_ngoai_khoang_bi_kep_chu_khong_lam_do_ca_loi_goi()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c,
            Attempt(vi: "Trên", answer: "a", score: 120),
            Attempt(vi: "Dưới", answer: "b", score: -5)));

        var scores = saved.EnumerateArray()
            .Select(x => x.GetProperty("score").GetInt32())
            .OrderBy(x => x)
            .ToList();
        Assert.Equal(new[] { 0, 100 }, scores);
    }

    // ---------- Lọc ----------

    /// <summary>
    /// `wrongOnly` là danh sách ôn tập thật: câu AI đã nhận là đúng thì không còn gì để
    /// học từ nó.
    /// </summary>
    [DbFact]
    public async Task wrongOnly_bo_nhung_cau_AI_da_nhan_la_dung()
    {
        var c = NewUser();
        await Json.Ok(await Save(c,
            Attempt(vi: "Sai", answer: "wrong", ok: false),
            Attempt(vi: "Đúng", answer: "right", ok: true, score: 100)));

        Assert.Equal(2, (await Json.Read(await c.GetAsync("/api/english/attempts")))
            .GetProperty("total").GetInt32());

        var only = await Json.Read(await c.GetAsync("/api/english/attempts?wrongOnly=true"));
        Assert.Equal(1, only.GetProperty("total").GetInt32());
        Assert.Equal("Sai", only.GetProperty("items")[0].GetProperty("vi").GetString());
    }

    /// <summary>
    /// Tìm phải với tới cả LỜI NHẬN XÉT. Người học dò lại thường nhớ "chia thì sai" chứ
    /// không nhớ mình đã gõ câu tiếng Anh nào.
    /// </summary>
    [DbFact]
    public async Task Tim_duoc_trong_ca_de_bai_lam_va_nhan_xet()
    {
        var c = NewUser();
        await Json.Ok(await Save(c,
            Attempt(vi: "Hôm qua tôi đi làm", answer: "I go to work yesterday", note: "Sai chia thì quá khứ."),
            Attempt(vi: "Trời đang mưa", answer: "It rains", note: "Nên dùng thì tiếp diễn.")));

        Assert.Equal(1, (await Json.Read(await c.GetAsync("/api/english/attempts?q=qu%C3%A1%20kh%E1%BB%A9")))
            .GetProperty("total").GetInt32());
        Assert.Equal(1, (await Json.Read(await c.GetAsync("/api/english/attempts?q=yesterday")))
            .GetProperty("total").GetInt32());
        Assert.Equal(1, (await Json.Read(await c.GetAsync("/api/english/attempts?q=H%C3%B4m%20qua")))
            .GetProperty("total").GetInt32());

        // Ô tìm trống không được lọc gì cả.
        Assert.Equal(2, (await Json.Read(await c.GetAsync("/api/english/attempts?q=%20%20")))
            .GetProperty("total").GetInt32());
    }

    [DbFact]
    public async Task Loc_duoc_theo_mot_bai_hoc()
    {
        var c = NewUser();
        var a = await NewTopic(c, "Bài A");
        var b = await NewTopic(c, "Bài B");

        await Json.Ok(await Save(c, Attempt(a, vi: "Của A", answer: "a")));
        await Json.Ok(await Save(c, Attempt(b, vi: "Của B1", answer: "b1"), Attempt(b, vi: "Của B2", answer: "b2")));

        var onlyB = await Json.Read(await c.GetAsync($"/api/english/attempts?topicId={b}"));
        Assert.Equal(2, onlyB.GetProperty("total").GetInt32());
    }

    // ---------- Xoá một dòng ----------

    [DbFact]
    public async Task Xoa_mot_dong_da_luu()
    {
        var c = NewUser();
        var saved = await Json.Ok(await Save(c, Attempt()));
        var id = saved[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent,
            (await c.DeleteAsync($"/api/english/attempts/{id}")).StatusCode);

        Assert.Equal(0, (await Json.Read(await c.GetAsync("/api/english/attempts")))
            .GetProperty("total").GetInt32());

        // Xoá lần hai là 404, không phải 204 — nếu không thì một id bịa ra cũng "xoá được".
        Assert.Equal(HttpStatusCode.NotFound,
            (await c.DeleteAsync($"/api/english/attempts/{id}")).StatusCode);
    }

    [DbFact]
    public async Task Khong_xoa_duoc_dong_cua_nguoi_khac()
    {
        var mine = NewUser();
        var theirs = NewUser();

        var saved = await Json.Ok(await Save(theirs, Attempt()));
        var id = saved[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await mine.DeleteAsync($"/api/english/attempts/{id}")).StatusCode);
        Assert.Equal(1, (await Json.Read(await theirs.GetAsync("/api/english/attempts")))
            .GetProperty("total").GetInt32());
    }

    [DbFact]
    public async Task Khong_thay_dong_cua_nguoi_khac()
    {
        var mine = NewUser();
        var theirs = NewUser();

        await Json.Ok(await Save(theirs, Attempt(vi: "Của người khác", answer: "x")));

        Assert.Equal(0, (await Json.Read(await mine.GetAsync("/api/english/attempts")))
            .GetProperty("total").GetInt32());
    }
}
