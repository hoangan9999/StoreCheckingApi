using System.Net;

namespace StoreChecking.ContractTests;

/// <summary>
/// Hợp đồng HTTP của phần chấm bài bằng model tại máy.
///
/// <para>Test chạy KHÔNG có Ai__Url, nên đây đúng là trạng thái "chưa bật" — và đó mới là
/// trạng thái cần pin xuống: app gọi hai endpoint này ở mọi máy, kể cả máy không bao giờ
/// chạy model nào.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class LocalAiContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static object Items(params object[] items) => new { items };

    private static object One(int index = 0, string answer = "This morning I wake up late.") => new
    {
        index,
        vi = "Sáng nay tôi thức dậy muộn.",
        reference = "This morning I woke up late.",
        answer,
    };

    /// <summary>
    /// ⚠️ Hỏi trạng thái KHÔNG bao giờ là lỗi. "Không gọi tới được model" là một câu trả
    /// lời hợp lệ mà giao diện cần để quyết định có bày nút chấm hay không — trả 500 ở đây
    /// thì màn hình chỉ còn cách đoán.
    /// </summary>
    [DbFact]
    public async Task Hoi_trang_thai_luon_tra_200_du_khong_co_model_nao()
    {
        var body = await Json.Ok(await NewUser().GetAsync("/api/english/ai"));

        Assert.False(body.GetProperty("configured").GetBoolean());
        Assert.False(body.GetProperty("reachable").GetBoolean());
        Assert.False(body.GetProperty("hasModel").GetBoolean());
        // Vẫn nói ra model nào ĐANG được trông đợi, để câu báo lỗi gọi được tên nó.
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("model").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
    }

    /// <summary>Giao diện cần hai con số này để tự cắt bớt trước khi gửi.</summary>
    [DbFact]
    public async Task Trang_thai_noi_ra_han_muc_moi_me()
    {
        var body = await Json.Ok(await NewUser().GetAsync("/api/english/ai"));

        Assert.True(body.GetProperty("maxItems").GetInt32() > 0);
        Assert.True(body.GetProperty("deadlineMs").GetInt32() > 0);
    }

    /// <summary>
    /// Chưa bật thì nói là chưa bật (503), không phải 500. Hai câu đó dẫn tới hai việc khác
    /// nhau: một cái là đi cấu hình, cái kia là đi đọc log máy chủ.
    /// </summary>
    [DbFact]
    public async Task Cham_khi_chua_bat_thi_tra_503_kem_ly_do()
    {
        var res = await NewUser().PostJson("/api/english/ai/grade", Items(One()));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Contains("Ai__Url", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>
    /// Mẻ rỗng là lỗi của người gửi (400), kiểm TRƯỚC khi nhìn tới model. Nhờ vậy câu trả
    /// lời không đổi theo việc máy có model hay không.
    /// </summary>
    [DbFact]
    public async Task Gui_me_rong_thi_tra_400()
    {
        var res = await NewUser().PostJson("/api/english/ai/grade", Items());

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Chưa có câu nào", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>Thiếu một trong ba trường thì cũng là mẻ rỗng, không phải một câu để chấm.</summary>
    [DbFact]
    public async Task Cau_thieu_bai_lam_thi_cung_la_me_rong()
    {
        var res = await NewUser().PostJson("/api/english/ai/grade",
            Items(new { index = 0, vi = "đề", reference = "mẫu", answer = "" }));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    // ---------- Giải thích ngữ pháp ----------

    /// <summary>Chưa bật thì nói là chưa bật, giống hệt phần chấm — một kiểu trả lời cho cả hai.</summary>
    [DbFact]
    public async Task Giai_thich_khi_chua_bat_thi_tra_503_kem_ly_do()
    {
        var res = await NewUser().PostJson("/api/english/ai/explain",
            new { en = "I have been working here for three years.", vi = "" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Contains("Ai__Url", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>
    /// Không có câu tiếng Anh là lỗi của người gửi (400), kiểm TRƯỚC khi nhìn tới model.
    /// <para>Cùng lý do với mẻ rỗng bên phần chấm: câu trả lời cho một request sai không
    /// được đổi theo việc máy có bật model hay không.</para>
    /// </summary>
    [DbFact]
    public async Task Giai_thich_khong_co_cau_nao_thi_tra_400()
    {
        var res = await NewUser().PostJson("/api/english/ai/explain", new { en = "   ", vi = "có nghĩa" });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Chưa có câu tiếng Anh", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>Cả ba endpoint đứng sau đăng nhập, như mọi thứ khác trong API này.</summary>
    [DbFact]
    public async Task Chua_dang_nhap_thi_khong_goi_duoc()
    {
        var anon = api.AnonymousClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/english/ai")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostJson("/api/english/ai/grade", Items(One()))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostJson("/api/english/ai/explain", new { en = "hello" })).StatusCode);
    }
}
