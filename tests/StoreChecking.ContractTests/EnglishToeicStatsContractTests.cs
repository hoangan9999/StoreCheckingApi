using System.Net;
using System.Text.Json;

namespace StoreChecking.ContractTests;

/// <summary>
/// Thống kê đúng/sai của sáu tab TOEIC, đi chung bảng với tab Luyện thì qua cột
/// <c>part</c> (db/030).
///
/// <para>⚠️ Phần quan trọng nhất ở đây KHÔNG phải "lưu được rồi đọc lại được" — mà là
/// <b>hai phần không được lẫn vào nhau</b> và <b>client cũ phải chạy nguyên</b>. Cả hai
/// hỏng theo kiểu im lặng: con số vẫn ra, chỉ là sai.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishToeicStatsContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static object Answer(
        Guid? id = null, string item = "s-lift.1", string group = "verb", bool ok = false) =>
        new { id = id ?? Guid.NewGuid(), itemId = item, tenseId = group, ok, mode = "choose" };

    private static Task<HttpResponseMessage> Save(HttpClient c, string? part, params object[] answers) =>
        c.PostJson("/api/english/tense-answers", new { answers, part });

    private static async Task<JsonElement> Read(HttpClient c, string? part)
    {
        var q = part is null ? "" : $"?part={part}";
        return await Json.Ok(await c.GetAsync("/api/english/tense-stats" + q));
    }

    private static (int Right, int Wrong) Tally(JsonElement list, string id)
    {
        foreach (var t in list.EnumerateArray())
            if (t.GetProperty("id").GetString() == id)
                return (t.GetProperty("right").GetInt32(), t.GetProperty("wrong").GetInt32());

        return (0, 0);
    }

    // ---------- Chốt lớn nhất: hai phần không lẫn vào nhau ----------

    [DbFact]
    public async Task Hai_phan_khong_lan_vao_nhau_du_trung_ma_cau()
    {
        var c = NewUser();

        // ⚠️ CÙNG một `itemId` ở hai phần. Mã câu do client sinh và hai bộ đề khác nhau
        // hoàn toàn có thể trùng mã; gộp chung thì con số vẫn ra, chỉ là sai, và thứ tự ôn
        // lặng lẽ đưa nhầm câu lên trước.
        await Json.Ok(await Save(c, "p5", Answer(item: "w-n01.f1", ok: true)));
        await Json.Ok(await Save(c, "p6", Answer(item: "w-n01.f1", ok: false)));
        await Json.Ok(await Save(c, null, Answer(item: "w-n01.f1", ok: false)));

        Assert.Equal((1, 0), Tally((await Read(c, "p5")).GetProperty("items"), "w-n01.f1"));
        Assert.Equal((0, 1), Tally((await Read(c, "p6")).GetProperty("items"), "w-n01.f1"));
        Assert.Equal((0, 1), Tally((await Read(c, null)).GetProperty("items"), "w-n01.f1"));

        Assert.Equal(1, (await Read(c, "p5")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await Read(c, "p7")).GetProperty("total").GetInt32());
    }

    // ---------- Client cũ ----------

    [DbFact]
    public async Task Khong_gui_part_thi_roi_ve_tense_y_nhu_truoc()
    {
        var c = NewUser();

        // Đúng hình dạng bản app đang deploy gửi lên: không có trường `part` nào cả.
        await Json.Ok(await c.PostJson("/api/english/tense-answers",
            new { answers = new[] { Answer(item: "pc-1", group: "pres-cont", ok: true) } }));

        // Và đọc lại bằng đúng lời gọi cũ, không kèm query.
        var old = await Read(c, null);
        Assert.Equal(1, old.GetProperty("total").GetInt32());
        Assert.Equal((1, 0), Tally(old.GetProperty("items"), "pc-1"));

        // Gửi `part` rỗng cũng phải ra cùng chỗ, không thành một phần thứ tám.
        Assert.Equal(1, (await Read(c, "")).GetProperty("total").GetInt32());
        await Json.Ok(await Save(c, "", Answer(item: "pc-1", group: "pres-cont", ok: false)));
        Assert.Equal((1, 1), Tally((await Read(c, null)).GetProperty("items"), "pc-1"));
    }

    // ---------- Phần lạ thì từ chối ----------

    [DbFact]
    public async Task Part_la_thi_tu_choi_chu_khong_lang_le_ve_tense()
    {
        var c = NewUser();

        // ⚠️ Đổi êm về `tense` thì dòng vừa gửi nằm lẫn vào tab Luyện thì, còn màn hình
        // của phần kia đọc ra "chưa luyện câu nào" — không có gì nói vì sao.
        var post = await Save(c, "p9", Answer());
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);

        var get = await c.GetAsync("/api/english/tense-stats?part=p9");
        Assert.Equal(HttpStatusCode.BadRequest, get.StatusCode);

        // Và không có gì được ghi lại.
        Assert.Equal(0, (await Read(c, null)).GetProperty("total").GetInt32());
    }

    // ---------- Sáu phần đều lưu được ----------

    [DbFact]
    public async Task Ca_sau_phan_TOEIC_deu_luu_va_doc_lai_duoc()
    {
        var c = NewUser();
        string[] parts = ["p1", "p2", "p34", "p5", "p6", "p7", "dict"];

        foreach (var p in parts)
            await Json.Ok(await Save(c, p, Answer(item: $"{p}-cau", group: $"{p}-nhom", ok: true)));

        foreach (var p in parts)
        {
            var st = await Read(c, p);
            Assert.Equal(1, st.GetProperty("total").GetInt32());
            Assert.Equal((1, 0), Tally(st.GetProperty("items"), $"{p}-cau"));
            Assert.Equal((1, 0), Tally(st.GetProperty("tenses"), $"{p}-nhom"));
        }
    }

    // ---------- Chống đếm hai lần vẫn chạy ----------

    [DbFact]
    public async Task Gui_lai_cung_id_trong_mot_phan_khong_dem_hai_lan()
    {
        var c = NewUser();
        var id = Guid.NewGuid();

        await Json.Ok(await Save(c, "p5", Answer(id, item: "w-n01.f1", ok: false)));
        var again = await Json.Ok(await Save(c, "p5", Answer(id, item: "w-n01.f1", ok: false)));

        Assert.Equal(0, again.GetProperty("saved").GetInt32());
        Assert.Equal(1, again.GetProperty("already").GetInt32());
        Assert.Equal(1, (await Read(c, "p5")).GetProperty("total").GetInt32());
    }

    [DbFact]
    public async Task Phan_tra_ve_sau_khi_luu_la_cua_dung_phan_vua_gui()
    {
        var c = NewUser();

        await Json.Ok(await Save(c, "tense", Answer(item: "pc-1", group: "pres-cont")));
        var saved = await Json.Ok(await Save(c, "p2", Answer(item: "w-ready.s-belt", group: "wh")));

        // ⚠️ Chính con số này là thứ client lấy về để gộp vào bảng tại máy. Trả nhầm phần
        // thì bảng của phần này nhận số của phần kia, và thứ tự ôn sai ngay.
        var stats = saved.GetProperty("stats");
        Assert.Equal(1, stats.GetProperty("total").GetInt32());
        Assert.Equal((0, 1), Tally(stats.GetProperty("items"), "w-ready.s-belt"));
        Assert.Equal((0, 0), Tally(stats.GetProperty("items"), "pc-1"));
    }

    // ---------- Luật nằm ở DATABASE, không chỉ ở C# ----------

    [DbFact]
    public async Task Danh_sach_phan_nam_trong_CHECK_cua_database()
    {
        // ⚠️ Hỏi thẳng danh mục PostgreSQL bằng một đường khác hẳn đường đang kiểm. Một
        // phép kiểm chỉ nằm trong C# thì một đường ghi khác — khôi phục sao lưu, sửa tay —
        // vẫn nhét được `part` lạ vào, và nó sẽ không bao giờ hiện ở đâu cả.
        var defs = await TestDatabase.QueryStringsAsync(
            """
            select pg_get_constraintdef(oid)
              from pg_constraint
             where conrelid = 'public.english_tense_answers'::regclass
               and conname  = 'english_tense_answers_part'
            """);

        var def = Assert.Single(defs);
        foreach (var p in new[] { "tense", "p1", "p2", "p34", "p5", "p6", "p7", "dict" })
            Assert.Contains($"'{p}'", def);
    }
}
