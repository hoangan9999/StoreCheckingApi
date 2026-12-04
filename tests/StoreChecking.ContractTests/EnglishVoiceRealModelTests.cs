using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StoreChecking.Infrastructure.Ai;

namespace StoreChecking.ContractTests;

/// <summary>
/// Đường ống thật, với MODEL THẬT: controller → <see cref="KokoroVoice"/> → máy đọc đang
/// chạy trên máy này. Chỗ duy nhất còn là giả ở đây là phần đăng nhập.
///
/// <para>⚠️ <b>TỰ BỎ QUA khi không có máy đọc nào đang chạy</b> — trên CI và trên máy chưa
/// dựng Kokoro thì nó không được phép đỏ. Vì vậy đây là phép kiểm <i>bổ sung</i> cho
/// <see cref="EnglishVoiceLiveTests"/> (máy đọc giả, chạy ở mọi nơi), không phải thay nó.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishVoiceRealModelTests(ApiFactory api)
{
    private const string Url = VoiceFactAttribute.Url;

    private HttpClient UserPointedAtRealModel(out WebApplicationFactory<Program> app)
    {
        app = api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton(new KokoroOptions { Url = Url, CallTimeoutMs = 20_000 })));
        var user = app.CreateClient();
        user.DefaultRequestHeaders.Add(TestAuthHandler.SubHeader, Guid.NewGuid().ToString());
        return user;
    }

    [VoiceFact]
    public async Task Doc_mot_cau_bang_model_that_thi_ra_WAV_that()
    {
        var user = UserPointedAtRealModel(out var app);
        using (app)
        {
        var res = await user.PostJson("/api/english/voice/speak",
            new { text = "A value type holds its data directly.", voice = "am_michael" });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("audio/wav", res.Content.Headers.ContentType?.MediaType);

        var wav = await res.Content.ReadAsByteArrayAsync();
        // WAV thật: header RIFF/WAVE, 24 kHz, 1 kênh, 16 bit — đúng định dạng Gemini trả
        // về, nên client không phải đổi gì.
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 22));
        Assert.Equal(24_000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        // Một câu 6 chữ ra khoảng 2 giây tiếng = ~96 KB. Chặn dưới lỏng, chỉ để một thân
        // ngắn ngủn (header suông) không lọt qua.
        Assert.True(wav.Length > 20_000, $"chỉ có {wav.Length} byte");

        Assert.Equal("am_michael", res.Headers.GetValues("X-Tts-Voice").First());
        Assert.True(int.Parse(res.Headers.GetValues("X-Tts-Ms").First()) > 0);
        }
    }

    /// <summary>
    /// ⚠️ Tên giọng ngoài danh sách thì **từ chối**, không lặng lẽ đổi sang giọng mặc định.
    /// Gọi sai tên là một cái lỗi, mà im lặng sửa hộ thì lần sau vẫn gọi sai.
    /// </summary>
    [VoiceFact]
    public async Task Ten_giong_la_thi_model_that_tu_choi()
    {
        var user = UserPointedAtRealModel(out var app);
        using (app)
        {
        // `jf_alpha` CÓ trong model nhưng là giọng tiếng NHẬT — máy chủ đọc đã lọc nó ra,
        // nên đây đúng là ca "tên có thật mà vẫn phải từ chối".
        var res = await user.PostJson("/api/english/voice/speak",
            new { text = "Hello.", voice = "jf_alpha" });

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.Contains("jf_alpha", (await Json.Read(res)).GetProperty("error").GetString());
        }
    }
}
