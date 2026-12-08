using System.Text.Json;

namespace StoreChecking.ContractTests;

/// <summary>
/// Thống kê của tab Luyện thì.
///
/// <para>Số lần đúng/sai của từng câu quyết định <b>thứ tự ôn</b> ở lượt sau: câu sai
/// nhiều lên trước. Nằm ở máy chủ để luyện trên điện thoại rồi mở lại trên PC vẫn đúng
/// thứ tự đó.</para>
///
/// <para>Phần lớn test ở đây giữ đúng một điều: <b>không bao giờ đếm hai lần</b>. Client
/// buộc phải gửi lại khi phản hồi mất trên đường về, nên lần gửi lại phải là
/// không-làm-gì — một lần trả lời bị đếm đôi thì không hiện ở đâu cả, nó chỉ làm thứ tự
/// ôn lặng lẽ sai.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishTenseStatsContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static object Answer(
        Guid? id = null, string item = "pc-1", string tense = "pres-cont",
        bool ok = false, string? mode = "choose", DateTimeOffset? at = null) =>
        new
        {
            id = id ?? Guid.NewGuid(),
            itemId = item,
            tenseId = tense,
            ok,
            mode,
            answeredAt = at,
        };

    private static Task<HttpResponseMessage> Save(HttpClient c, params object[] answers) =>
        c.PostJson("/api/english/tense-answers", new { answers });

    /// <summary>Số đếm của một mã, hoặc (0, 0) khi chưa có dòng nào.</summary>
    private static (int Right, int Wrong) Tally(JsonElement list, string id)
    {
        foreach (var t in list.EnumerateArray())
            if (t.GetProperty("id").GetString() == id)
                return (t.GetProperty("right").GetInt32(), t.GetProperty("wrong").GetInt32());

        return (0, 0);
    }

    private static async Task<JsonElement> Read(HttpClient c) =>
        await Json.Ok(await c.GetAsync("/api/english/tense-stats"));

    // ---------- Hình dạng trên đường truyền ----------

    [DbFact]
    public async Task Luu_roi_doc_lai_thay_dung_hinh_dang()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c,
            Answer(item: "pc-1", tense: "pres-cont", ok: true),
            Answer(item: "pc-1", tense: "pres-cont", ok: false)));

        Json.HasExactly(saved, "done", "saved", "already", "dropped", "stats");
        Assert.Equal(2, saved.GetProperty("saved").GetInt32());
        Assert.Equal(0, saved.GetProperty("already").GetInt32());
        Assert.Equal(0, saved.GetProperty("dropped").GetInt32());

        var stats = await Read(c);
        Json.HasExactly(stats, "items", "tenses", "total");
        Assert.Equal(2, stats.GetProperty("total").GetInt32());

        var items = stats.GetProperty("items");
        Json.HasExactly(items[0], "id", "right", "wrong");
        Assert.Equal((1, 1), Tally(items, "pc-1"));
        Assert.Equal((1, 1), Tally(stats.GetProperty("tenses"), "pres-cont"));
    }

    /// <summary>
    /// Một lời gọi vừa ghi vừa trả về số đếm mới — cùng thoả thuận mà
    /// `PUT /api/notes/order` đã chọn. Nhờ vậy drain hàng đợi xong là đã có luôn phần
    /// luyện của máy kia, không phải gọi lần thứ hai.
    /// </summary>
    [DbFact]
    public async Task Luu_xong_tra_ve_luon_so_dem_moi()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c, Answer(item: "ps-2", tense: "past-simple", ok: true)));
        var stats = saved.GetProperty("stats");

        Assert.Equal(1, stats.GetProperty("total").GetInt32());
        Assert.Equal((1, 0), Tally(stats.GetProperty("items"), "ps-2"));
    }

    [DbFact]
    public async Task Chua_luyen_cau_nao_thi_rong_chu_khong_phai_loi()
    {
        var stats = await Read(NewUser());

        Assert.Equal(0, stats.GetProperty("total").GetInt32());
        Assert.Equal(0, stats.GetProperty("items").GetArrayLength());
        Assert.Equal(0, stats.GetProperty("tenses").GetArrayLength());
    }

    // ---------- Chống đếm hai lần ----------

    /// <summary>
    /// ⚠️ Chốt chính của cả tính năng. Phản hồi mất trên đường về sau khi máy chủ đã ghi
    /// là chuyện sẽ xảy ra (xem ghi chú Tailscale trong CLAUDE.md của app), nên client
    /// buộc phải gửi lại. Gửi lại phải là không-làm-gì.
    /// </summary>
    [DbFact]
    public async Task Gui_lai_cung_mot_id_thi_KHONG_dem_hai_lan()
    {
        var c = NewUser();
        var id = Guid.NewGuid();

        await Json.Ok(await Save(c, Answer(id, item: "fs-1", tense: "fut-simple", ok: false)));
        var again = await Json.Ok(await Save(c, Answer(id, item: "fs-1", tense: "fut-simple", ok: false)));

        // Không phải lỗi: đây là đường chạy bình thường khi mạng chập.
        Assert.Equal(0, again.GetProperty("saved").GetInt32());
        Assert.Equal(1, again.GetProperty("already").GetInt32());

        var stats = await Read(c);
        Assert.Equal(1, stats.GetProperty("total").GetInt32());
        Assert.Equal((0, 1), Tally(stats.GetProperty("items"), "fs-1"));
    }

    /// <summary>
    /// Trùng id ngay TRONG một mẻ cũng chỉ ra một dòng. Không chặn ở đây thì database chỉ
    /// báo nó ra bằng cách làm hỏng cả lời gọi, kéo theo mọi câu khác trong mẻ.
    /// </summary>
    [DbFact]
    public async Task Trung_id_trong_cung_mot_me_thi_ghi_mot_dong()
    {
        var c = NewUser();
        var id = Guid.NewGuid();

        var saved = await Json.Ok(await Save(c,
            Answer(id, item: "pp-1", tense: "pres-perf", ok: true),
            Answer(id, item: "pp-1", tense: "pres-perf", ok: true)));

        Assert.Equal(1, saved.GetProperty("saved").GetInt32());
        Assert.Equal(1, saved.GetProperty("already").GetInt32());
        Assert.Equal(1, (await Read(c)).GetProperty("total").GetInt32());
    }

    /// <summary>
    /// Id rỗng bị loại chứ không ghi: mọi dòng như vậy sẽ đụng nhau ở khoá chính nên chỉ
    /// dòng đầu được tính, mà <b>không có gì báo</b>. Và nó KHÔNG nằm trong `done` — client
    /// không thể có mục nào mang id đó để mà bỏ đi.
    /// </summary>
    [DbFact]
    public async Task Id_rong_bi_loai_va_khong_nam_trong_done()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c, Answer(Guid.Empty, item: "ps-1", tense: "past-simple")));

        Assert.Equal(0, saved.GetProperty("saved").GetInt32());
        Assert.Equal(1, saved.GetProperty("dropped").GetInt32());
        Assert.Equal(0, saved.GetProperty("done").GetArrayLength());
        Assert.Equal(0, (await Read(c)).GetProperty("total").GetInt32());
    }

    /// <summary>
    /// Dòng thiếu mã câu thì bị loại, NHƯNG id vẫn trả về trong `done`: nó không bao giờ
    /// ghi được, nên để lại trong hàng đợi là gửi lại mãi mãi.
    /// </summary>
    [DbFact]
    public async Task Thieu_ma_cau_thi_bi_loai_nhung_van_cho_client_bo_di()
    {
        var c = NewUser();
        var bad = Guid.NewGuid();
        var good = Guid.NewGuid();

        var saved = await Json.Ok(await Save(c,
            Answer(bad, item: "   ", tense: "past-simple"),
            Answer(good, item: "ps-3", tense: "past-simple", ok: true)));

        Assert.Equal(1, saved.GetProperty("saved").GetInt32());
        Assert.Equal(1, saved.GetProperty("dropped").GetInt32());

        var done = saved.GetProperty("done").EnumerateArray().Select(x => x.GetGuid()).ToList();
        Assert.Contains(bad, done);
        Assert.Contains(good, done);

        // Một dòng hỏng không được chặn những dòng còn lại trong mẻ.
        Assert.Equal((1, 0), Tally(saved.GetProperty("stats").GetProperty("items"), "ps-3"));
    }

    /// <summary>
    /// Mẻ quá lớn thì chỉ phần trong hạn được ghi, và `done` chỉ kể đúng phần đó — không
    /// thì client bỏ đi những câu chưa bao giờ tới máy chủ.
    /// </summary>
    [DbFact]
    public async Task Me_qua_lon_thi_done_khong_ke_phan_chua_ghi()
    {
        var c = NewUser();
        var cap = StoreChecking.Application.English.EnglishService.MaxTenseAnswersPerSave;

        var over = Enumerable.Range(0, cap + 10)
            .Select(i => Answer(item: $"pc-{i % 5 + 1}", tense: "pres-cont", ok: i % 2 == 0))
            .Cast<object>()
            .ToArray();

        var saved = await Json.Ok(await Save(c, over));

        Assert.Equal(cap, saved.GetProperty("saved").GetInt32());
        Assert.Equal(cap, saved.GetProperty("done").GetArrayLength());
        Assert.Equal(cap, (await Read(c)).GetProperty("total").GetInt32());
    }

    // ---------- Gộp theo thì ----------

    /// <summary>
    /// `tense_id` nằm trên từng dòng là để hai câu khác nhau của cùng một thì cộng lại
    /// được — và để phép cộng đó còn đúng sau khi bộ đề đã đánh số lại, lúc `item_id`
    /// không tra ra thì nào nữa.
    /// </summary>
    [DbFact]
    public async Task Hai_cau_cung_mot_thi_thi_cong_lai()
    {
        var c = NewUser();

        await Json.Ok(await Save(c,
            Answer(item: "pastc-1", tense: "past-cont", ok: true),
            Answer(item: "pastc-2", tense: "past-cont", ok: false),
            Answer(item: "pastc-2", tense: "past-cont", ok: false),
            Answer(item: "ps-1", tense: "past-simple", ok: true)));

        var stats = await Read(c);

        Assert.Equal((1, 2), Tally(stats.GetProperty("tenses"), "past-cont"));
        Assert.Equal((1, 0), Tally(stats.GetProperty("tenses"), "past-simple"));
        Assert.Equal((0, 2), Tally(stats.GetProperty("items"), "pastc-2"));
    }

    // ---------- Những chỗ nhỏ, hỏng âm thầm ----------

    /// <summary>
    /// `mode` lạ thì chuẩn hoá về 'choose', không trả 500 từ check constraint của db/029 —
    /// cùng luật với chuyện kẹp điểm ở db/028.
    /// </summary>
    [DbFact]
    public async Task Mode_la_thi_chuan_hoa_chu_khong_tra_500()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c,
            Answer(item: "gt-1", tense: "going-to", mode: "khong-co-che-do-nay")));

        Assert.Equal(1, saved.GetProperty("saved").GetInt32());
    }

    /// <summary>
    /// Thiếu `answeredAt` vẫn ghi được: nghĩa là câu tới đây ngay, không qua hàng đợi.
    /// </summary>
    [DbFact]
    public async Task Thieu_answeredAt_thi_lay_gio_may_chu()
    {
        var c = NewUser();

        var saved = await Json.Ok(await Save(c, Answer(item: "fc-1", tense: "fut-cont", at: null)));

        Assert.Equal(1, saved.GetProperty("saved").GetInt32());
    }

    [DbFact]
    public async Task Me_rong_thi_khong_ghi_gi_va_khong_nga()
    {
        var c = NewUser();

        var saved = await Json.Ok(await c.PostJson("/api/english/tense-answers", new { answers = Array.Empty<object>() }));

        Assert.Equal(0, saved.GetProperty("saved").GetInt32());
        Assert.Equal(0, saved.GetProperty("stats").GetProperty("total").GetInt32());
    }

    // ---------- Người khác không thấy ----------

    [DbFact]
    public async Task So_dem_cua_nguoi_khac_khong_lan_sang()
    {
        var mine = NewUser();
        var theirs = NewUser();

        await Json.Ok(await Save(mine, Answer(item: "pc-1", tense: "pres-cont", ok: true)));
        await Json.Ok(await Save(theirs, Answer(item: "pc-1", tense: "pres-cont", ok: false)));

        Assert.Equal((1, 0), Tally((await Read(mine)).GetProperty("items"), "pc-1"));
        Assert.Equal((0, 1), Tally((await Read(theirs)).GetProperty("items"), "pc-1"));
    }

    /// <summary>
    /// Cùng một id ở hai người là hai dòng khác nhau.
    /// </summary>
    /// <remarks>
    /// ⚠️ Thứ giữ điều này là khoá chính của DATABASE, không phải `HasKey` của EF — thử
    /// phá bằng cách đổi `HasKey` sang một cột cho ra <b>0 đỏ</b>, vì identity map của EF
    /// chỉ sống trong một DbContext còn hai lời gọi HTTP là hai cái. Nên có
    /// <see cref="Khoa_chinh_trong_database_gom_ca_user_id"/> hỏi thẳng danh mục.
    /// </remarks>
    [DbFact]
    public async Task Cung_mot_id_o_hai_nguoi_khong_dung_nhau()
    {
        var mine = NewUser();
        var theirs = NewUser();
        var id = Guid.NewGuid();

        await Json.Ok(await Save(mine, Answer(id, item: "pp-2", tense: "pres-perf", ok: true)));
        var other = await Json.Ok(await Save(theirs, Answer(id, item: "pp-2", tense: "pres-perf", ok: false)));

        Assert.Equal(1, other.GetProperty("saved").GetInt32());
        Assert.Equal((1, 0), Tally((await Read(mine)).GetProperty("items"), "pp-2"));
        Assert.Equal((0, 1), Tally((await Read(theirs)).GetProperty("items"), "pp-2"));
    }

    /// <summary>
    /// Khoá chính trong database phải là `(user_id, id)`.
    /// </summary>
    /// <remarks>
    /// Hỏi thẳng danh mục của PostgreSQL, một đường khác hẳn đường đang kiểm — cùng lối với
    /// test phủ bảng của phần sao lưu. Cần vì `id` do client sinh: với khoá chỉ có `id`,
    /// một bản client sinh khoá không ngẫu nhiên (một hằng số, một số đếm) sẽ làm người thứ
    /// hai gửi lên đụng dòng của người thứ nhất và nhận một lỗi 500 không giải thích được.
    /// </remarks>
    [DbFact]
    public async Task Khoa_chinh_trong_database_gom_ca_user_id()
    {
        var cols = await TestDatabase.QueryStringsAsync(
            @"select a.attname
              from pg_index i
              join pg_attribute a on a.attrelid = i.indrelid and a.attnum = any(i.indkey)
              where i.indrelid = 'public.english_tense_answers'::regclass
                and i.indisprimary
              order by a.attname");

        Assert.Equal(new[] { "id", "user_id" }, cols);
    }
}
