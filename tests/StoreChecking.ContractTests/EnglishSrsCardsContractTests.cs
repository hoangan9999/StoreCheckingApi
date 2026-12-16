using System.Text.Json;

namespace StoreChecking.ContractTests;

/// <summary>
/// Lịch ôn flashcards (db/032).
///
/// <para>⚠️ Chỗ đáng giữ nhất ở đây KHÔNG phải "lưu được rồi đọc lại được" — mà là
/// <b>luật gộp</b>. Bảng này giữ một <i>trạng thái</i> cho mỗi thẻ, nên hai máy cùng ôn
/// lúc mất mạng thì bản ôn SAU thắng. Đó là chỗ cố ý khác db/029, nơi mỗi lần trả lời là
/// một dòng vì hai con số đếm không gộp được. Lấy nhầm bản là lịch lùi lại hàng tuần mà
/// <b>không có gì báo</b>.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishSrsCardsContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static readonly DateTimeOffset T0 =
        new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static object Card(
        string id = "hold its data directly",
        string front = "hold its data directly",
        string back = "chứa trực tiếp dữ liệu",
        string title = "C# Fundamentals",
        int days = 1,
        int ease = 2500,
        int reps = 1,
        int lapses = 0,
        DateTimeOffset? due = null,
        DateTimeOffset? reviewed = null) => new
        {
            cardId = id,
            front,
            back,
            topicTitle = title,
            due = due ?? T0.AddDays(days),
            intervalDays = days,
            ease,
            reps,
            lapses,
            reviewedAt = reviewed ?? T0,
        };

    private static Task<HttpResponseMessage> Save(HttpClient c, params object[] cards) =>
        c.PostJson("/api/english/srs-cards", new { cards });

    private static async Task<JsonElement> Read(HttpClient c) =>
        await Json.Ok(await c.GetAsync("/api/english/srs-cards"));

    private static JsonElement One(JsonElement list, string id)
    {
        foreach (var x in list.EnumerateArray())
            if (x.GetProperty("cardId").GetString() == id)
                return x;

        throw new Xunit.Sdk.XunitException($"không thấy thẻ {id}");
    }

    [Fact(DisplayName = "chưa có thẻ nào thì trả về danh sách rỗng")]
    public async Task Empty()
    {
        var list = await Read(NewUser());
        Assert.Empty(list.EnumerateArray());
    }

    [Fact(DisplayName = "lưu một thẻ rồi đọc lại được đủ mọi trường")]
    public async Task RoundTrip()
    {
        var c = NewUser();
        var res = await Json.Ok(await Save(c, Card()));

        Assert.Equal(1, res.GetProperty("saved").GetInt32());
        Assert.Equal(0, res.GetProperty("dropped").GetInt32());

        var got = One(await Read(c), "hold its data directly");
        Assert.Equal("chứa trực tiếp dữ liệu", got.GetProperty("back").GetString());
        Assert.Equal("C# Fundamentals", got.GetProperty("topicTitle").GetString());
        Assert.Equal(1, got.GetProperty("intervalDays").GetInt32());
        Assert.Equal(2500, got.GetProperty("ease").GetInt32());
        Assert.Equal(1, got.GetProperty("reps").GetInt32());
    }

    [Fact(DisplayName = "⚠️ gộp theo BẢN ÔN SAU: bản mới hơn ghi đè bản cũ")]
    public async Task LaterWins()
    {
        var c = NewUser();
        await Save(c, Card(days: 1, reps: 1, reviewed: T0));
        await Save(c, Card(days: 6, reps: 2, reviewed: T0.AddHours(3)));

        var got = One(await Read(c), "hold its data directly");
        Assert.Equal(6, got.GetProperty("intervalDays").GetInt32());
        Assert.Equal(2, got.GetProperty("reps").GetInt32());
    }

    [Fact(DisplayName = "⚠️ bản ôn CŨ HƠN không ghi đè, nhưng VẪN báo là xong")]
    public async Task OlderIgnoredButAcked()
    {
        // Máy B ôn lúc mất mạng rồi gửi lên sau máy A. Ghi đè là lịch lùi lại hàng tuần mà
        // không có gì báo. Nhưng nếu không báo `done` thì client gửi lại mãi một thứ sẽ
        // không bao giờ được nhận.
        var c = NewUser();
        await Save(c, Card(days: 6, reps: 2, reviewed: T0.AddHours(3)));
        var res = await Json.Ok(await Save(c, Card(days: 1, reps: 1, reviewed: T0)));

        Assert.Equal(1, res.GetProperty("stale").GetInt32());
        Assert.Equal(0, res.GetProperty("saved").GetInt32());
        Assert.Contains(
            "hold its data directly",
            res.GetProperty("done").EnumerateArray().Select(x => x.GetString()));

        var got = One(await Read(c), "hold its data directly");
        Assert.Equal(6, got.GetProperty("intervalDays").GetInt32());
    }

    [Fact(DisplayName = "⚠️ trùng khoá TRONG một mẻ: giữ bản ôn sau, không ném")]
    public async Task DuplicateInBatch()
    {
        // Thêm cả hai là EF ném ở SaveChanges và cả mẻ hỏng — mất luôn những thẻ đúng đi
        // cùng trong mẻ đó.
        var c = NewUser();
        var res = await Json.Ok(await Save(
            c,
            Card(days: 1, reviewed: T0),
            Card(days: 6, reviewed: T0.AddHours(2)),
            Card(id: "khac", front: "khac", days: 3)));

        Assert.Equal(2, res.GetProperty("saved").GetInt32());
        Assert.Equal(6, One(await Read(c), "hold its data directly")
            .GetProperty("intervalDays").GetInt32());
    }

    [Fact(DisplayName = "⚠️ trùng khoá trong mẻ: lấy bản ÔN SAU, kể cả khi nó đứng TRƯỚC")]
    public async Task DuplicateInBatchOutOfOrder()
    {
        // Ca này mới pin được luật. Nếu bản ôn sau tình cờ đứng cuối mẻ thì "lấy cái cuối"
        // và "lấy bản ôn sau" ra cùng một kết quả, và phép thử phá cho 0 đỏ — đã đo đúng
        // vậy. Hàng đợi của client gộp theo thẻ nên thứ tự trong mẻ không hứa điều gì.
        var c = NewUser();
        await Save(
            c,
            Card(days: 6, reviewed: T0.AddHours(2)),
            Card(days: 1, reviewed: T0));

        Assert.Equal(6, One(await Read(c), "hold its data directly")
            .GetProperty("intervalDays").GetInt32());
    }

    [Fact(DisplayName = "⚠️ thẻ không khoá hoặc không mặt trước thì BỎ, mẻ vẫn lưu phần còn lại")]
    public async Task DropsBroken()
    {
        var c = NewUser();
        var res = await Json.Ok(await Save(
            c,
            Card(id: "", front: "co mat truoc"),
            Card(id: "co-khoa", front: "   "),
            Card(id: "tot", front: "tot")));

        Assert.Equal(1, res.GetProperty("saved").GetInt32());
        Assert.Equal(2, res.GetProperty("dropped").GetInt32());

        var list = await Read(c);
        Assert.Single(list.EnumerateArray());

        // Thẻ hỏng nhưng CÓ khoá vẫn phải vào `done`, nếu không client gửi lại mãi.
        Assert.Contains("co-khoa", res.GetProperty("done").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact(DisplayName = "⚠️ ease ngoài khoảng bị CHẶN LẠI, không làm hỏng cả mẻ")]
    public async Task ClampsEase()
    {
        // Mấy con số này do client tính. Một bản client có lỗi thì CHECK của database sẽ
        // ném và cả mẻ hỏng vì một thẻ; chặn lại thì lịch thẻ đó hơi lệch, phần còn lại vẫn
        // lưu được.
        var c = NewUser();
        await Save(c, Card(id: "thap", front: "thap", ease: 100),
            Card(id: "cao", front: "cao", ease: 99_999),
            Card(id: "am", front: "am", days: -5));

        var list = await Read(c);
        Assert.Equal(1300, One(list, "thap").GetProperty("ease").GetInt32());
        Assert.Equal(3000, One(list, "cao").GetProperty("ease").GetInt32());
        Assert.Equal(0, One(list, "am").GetProperty("intervalDays").GetInt32());
    }

    [Fact(DisplayName = "⚠️ thẻ của người này KHÔNG lọt sang người khác")]
    public async Task PerUser()
    {
        var a = NewUser();
        var b = NewUser();
        await Save(a, Card());

        Assert.Empty((await Read(b)).EnumerateArray());
        Assert.Single((await Read(a)).EnumerateArray());
    }

    [Fact(DisplayName = "hai người cùng học một cụm từ thì mỗi người một lịch riêng")]
    public async Task SameCardTwoUsers()
    {
        // Khoá chính gồm `user_id`: khoá chỉ có `card_id` thì người thứ hai đụng dòng của
        // người thứ nhất và nhận một lỗi không giải thích được.
        var a = NewUser();
        var b = NewUser();
        await Save(a, Card(days: 1));
        await Save(b, Card(days: 21));

        Assert.Equal(1, One(await Read(a), "hold its data directly")
            .GetProperty("intervalDays").GetInt32());
        Assert.Equal(21, One(await Read(b), "hold its data directly")
            .GetProperty("intervalDays").GetInt32());
    }

    [Fact(DisplayName = "mẻ rỗng không ném, và không đổi gì")]
    public async Task EmptyBatch()
    {
        var c = NewUser();
        await Save(c, Card());
        var res = await Json.Ok(await c.PostJson("/api/english/srs-cards", new { cards = Array.Empty<object>() }));

        Assert.Equal(0, res.GetProperty("saved").GetInt32());
        Assert.Single(res.GetProperty("cards").EnumerateArray());
    }

    [Fact(DisplayName = "bỏ một thẻ thì nó đi hẳn")]
    public async Task Delete()
    {
        var c = NewUser();
        await Save(c, Card(), Card(id: "giu-lai", front: "giu lai"));
        await c.PostJson("/api/english/srs-cards/delete", new { cardId = "hold its data directly" });

        var ids = (await Read(c)).EnumerateArray()
            .Select(x => x.GetProperty("cardId").GetString()).ToList();
        Assert.Equal(["giu-lai"], ids);
    }

    [Fact(DisplayName = "⚠️ bỏ một thẻ không có KHÔNG phải lỗi")]
    public async Task DeleteMissing()
    {
        // Bấm "Bỏ thẻ" trên hai máy, hay bấm lại sau một lần phản hồi mất trên đường về,
        // đều là chuyện sẽ xảy ra — và ở cả hai thì kết quả mong muốn đã đạt rồi. Trả 404
        // chỉ làm màn hình báo một lỗi không ai sửa được.
        var c = NewUser();
        var res = await c.PostJson("/api/english/srs-cards/delete", new { cardId = "chua-tung-co" });
        Assert.Equal(System.Net.HttpStatusCode.NoContent, res.StatusCode);

        var res2 = await c.PostJson("/api/english/srs-cards/delete", new { cardId = "" });
        Assert.Equal(System.Net.HttpStatusCode.NoContent, res2.StatusCode);
    }

    [Fact(DisplayName = "⚠️ bỏ thẻ KHÔNG đụng tới thẻ cùng tên của người khác")]
    public async Task DeleteIsPerUser()
    {
        var a = NewUser();
        var b = NewUser();
        await Save(a, Card());
        await Save(b, Card());

        await a.PostJson("/api/english/srs-cards/delete", new { cardId = "hold its data directly" });

        Assert.Empty((await Read(a)).EnumerateArray());
        Assert.Single((await Read(b)).EnumerateArray());
    }

    [Fact(DisplayName = "danh sách trả về sắp theo NGÀY ĐẾN HẠN")]
    public async Task OrderedByDue()
    {
        var c = NewUser();
        await Save(
            c,
            Card(id: "sau", front: "sau", due: T0.AddDays(10)),
            Card(id: "truoc", front: "truoc", due: T0.AddDays(1)));

        var ids = (await Read(c)).EnumerateArray()
            .Select(x => x.GetProperty("cardId").GetString()).ToList();

        Assert.Equal(["truoc", "sau"], ids);
    }
}
