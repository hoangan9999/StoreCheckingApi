using System.Net;

namespace StoreChecking.ContractTests;

/// <summary>
/// Hợp đồng HTTP của giọng đọc tiếng Anh bằng model chạy tại máy.
///
/// <para>Test chạy KHÔNG có <c>Kokoro__Url</c>, nên đây đúng là trạng thái "chưa bật" — và
/// đó mới là trạng thái cần pin xuống: app gọi hai endpoint này ở mọi máy, kể cả máy không
/// bao giờ chạy máy đọc nào. Lúc đó app phải lùi về Gemini TTS hoặc giọng của máy.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishVoiceContractTests(ApiFactory api)
{
    private HttpClient NewUser() => api.ClientFor(Guid.NewGuid());

    private static object Say(string text = "Good morning. How was your weekend?") =>
        new { text, voice = "af_heart", speed = 0.95 };

    /// <summary>
    /// ⚠️ Hỏi trạng thái KHÔNG bao giờ là lỗi — cùng luật với <c>GET /api/english/ai</c>.
    /// "Không gọi tới được máy đọc" là một câu trả lời hợp lệ mà giao diện cần để quyết
    /// định bày ô chọn giọng nào; trả 500 ở đây thì màn hình chỉ còn cách đoán.
    /// </summary>
    [DbFact]
    public async Task Hoi_trang_thai_luon_tra_200_du_chua_bat()
    {
        var body = await Json.Ok(await NewUser().GetAsync("/api/english/voice"));

        Assert.False(body.GetProperty("configured").GetBoolean());
        Assert.False(body.GetProperty("reachable").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
    }

    /// <summary>
    /// ⚠️ Danh sách giọng là một MẢNG, kể cả khi rỗng — không phải null.
    ///
    /// <para>Client lặp qua nó để vẽ ô chọn giọng. Một lần trả null là chỗ đó ném lỗi ngay
    /// khi mở bài, mà lỗi đó chỉ xảy ra trên máy chưa bật máy đọc — đúng cái máy mà người
    /// viết code không ngồi trước.</para>
    /// </summary>
    [DbFact]
    public async Task Chua_bat_thi_danh_sach_giong_la_mang_rong_chu_khong_phai_null()
    {
        var body = await Json.Ok(await NewUser().GetAsync("/api/english/voice"));

        var voices = body.GetProperty("voices");
        Assert.Equal(System.Text.Json.JsonValueKind.Array, voices.ValueKind);
        Assert.Empty(voices.EnumerateArray());
    }

    /// <summary>
    /// Chưa bật thì nói là chưa bật (503), không phải 500 — cùng luật với phần chấm. Hai
    /// câu đó dẫn tới hai việc khác nhau: một cái là đi cấu hình, cái kia là đi đọc log.
    /// </summary>
    [DbFact]
    public async Task Doc_khi_chua_bat_thi_tra_503_kem_ly_do()
    {
        var res = await NewUser().PostJson("/api/english/voice/speak", Say());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Contains("Kokoro__Url", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>
    /// Không có câu nào là lỗi của người gửi (400), kiểm TRƯỚC khi nhìn tới cấu hình.
    ///
    /// <para>Cùng lý do với mẻ rỗng bên phần chấm: câu trả lời cho một request sai không
    /// được đổi theo việc máy chủ có bật máy đọc hay không, nếu không thì cùng một lỗi của
    /// client lúc ra 400 lúc ra 503 và không ai lần ra được.</para>
    /// </summary>
    [DbFact]
    public async Task Khong_co_cau_nao_thi_tra_400_du_chua_bat()
    {
        var res = await NewUser().PostJson("/api/english/voice/speak", new { text = "   ", voice = "af_heart" });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Chưa có câu nào", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>
    /// ⚠️ Không có mức chặn ĐỘ DÀI ở đây — máy chủ đọc mới là bên biết model chịu được bao
    /// nhiêu. Một câu rất dài phải đi tới được nó để nhận đúng câu báo lỗi của nó, chứ
    /// không bị API chặn lại bằng một con số thứ hai rồi hai bên trôi khác nhau.
    /// </summary>
    [DbFact]
    public async Task Cau_rat_dai_khong_bi_API_chan_som()
    {
        var res = await NewUser().PostJson("/api/english/voice/speak", Say(new string('a', 5000)));

        // Chưa bật nên dừng ở 503; thứ cần pin là nó KHÔNG phải 400 vì độ dài.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
    }

    /// <summary>Cả hai endpoint đứng sau đăng nhập, như mọi thứ khác trong API này.</summary>
    [DbFact]
    public async Task Chua_dang_nhap_thi_khong_goi_duoc()
    {
        var anon = api.AnonymousClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/english/voice")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostJson("/api/english/voice/speak", Say())).StatusCode);
    }
}
