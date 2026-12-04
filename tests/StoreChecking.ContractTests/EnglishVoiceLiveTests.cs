using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StoreChecking.Infrastructure.Ai;

namespace StoreChecking.ContractTests;

/// <summary>
/// Giọng đọc tại máy, chạy qua MỘT MÁY CHỦ ĐỌC THẬT.
///
/// <para>Khác <see cref="EnglishVoiceContractTests"/>: ở đó <c>Kokoro__Url</c> để trống nên
/// chỉ pin được trạng thái "chưa bật". Ở đây dựng một máy chủ đọc giả nghe trên loopback
/// rồi trỏ cấu hình vào nó, nên <see cref="KokoroVoice"/>, <c>IHttpClientFactory</c> và
/// controller đều chạy thật, qua HTTP thật.</para>
///
/// <para>⚠️ Phải có lớp test này vì hai chốt quan trọng nhất của đường ống đó
/// <b>không thể</b> kiểm bằng trạng thái "chưa bật": byte trả về có đúng là WAV hay không,
/// và câu báo lỗi của máy chủ đọc có đi thẳng ra tới client hay không.</para>
/// </summary>
[Collection(nameof(ApiCollection))]
public sealed class EnglishVoiceLiveTests(ApiFactory api)
{
    /// <summary>Máy chủ đọc giả: Kestrel trên một cổng loopback tự chọn.</summary>
    private sealed class FakeVoice : IAsyncDisposable
    {
        private readonly WebApplication app;
        public string Url { get; private set; } = "";
        /// <summary>Thân request của lời gọi cuối — để kiểm app gửi đúng cái gì.</summary>
        public string LastBody { get; private set; } = "";

        private FakeVoice(WebApplication app) => this.app = app;

        public static async Task<FakeVoice> Start(
            Func<HttpContext, Task> speak, bool healthy = true)
        {
            var builder = WebApplication.CreateSlimBuilder();
            // Cổng 0: hệ điều hành tự chọn cổng rảnh. Đặt cứng một cổng là test hỏng
            // ngẫu nhiên trên máy đang có thứ khác nghe ở đó.
            builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            var app = builder.Build();
            var fake = new FakeVoice(app);

            app.MapGet("/health", () => Results.Json(new
            {
                ok = healthy,
                model = "kokoro-v1.0.onnx",
                voices = new[] { "af_heart", "am_michael" },
            }));
            app.MapPost("/speak", async (HttpContext ctx) =>
            {
                fake.LastBody = await new StreamReader(ctx.Request.Body).ReadToEndAsync();
                await speak(ctx);
            });

            await app.StartAsync();
            var addr = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            fake.Url = addr.EndsWith('/') ? addr : addr + "/";
            return fake;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    /// <summary>WAV thật nhỏ nhất có thể: header RIFF 44 byte + một mẫu.</summary>
    private static byte[] Wav()
    {
        var wav = new byte[46];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(wav, 12);
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        return wav;
    }

    private WebApplicationFactory<Program> Pointing(FakeVoice fake) =>
        api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            // Đăng ký sau nên thắng: `KokoroVoice` lấy `KokoroOptions` qua
            // `GetRequiredService`, mà cái đó trả về bản đăng ký CUỐI.
            s.AddSingleton(new KokoroOptions { Url = fake.Url, CallTimeoutMs = 5000 })));

    private HttpClient UserOf(WebApplicationFactory<Program> app)
    {
        var c = app.CreateClient();
        c.DefaultRequestHeaders.Add(TestAuthHandler.SubHeader, Guid.NewGuid().ToString());
        return c;
    }

    [DbFact]
    public async Task Doc_mot_cau_thi_tra_ve_byte_WAV_kem_ten_giong()
    {
        await using var fake = await FakeVoice.Start(async ctx =>
        {
            ctx.Response.ContentType = "audio/wav";
            ctx.Response.Headers["X-Tts-Voice"] = "am_michael";
            ctx.Response.Headers["X-Tts-Ms"] = "812";
            await ctx.Response.Body.WriteAsync(Wav());
        });
        using var app = Pointing(fake);

        var res = await UserOf(app).PostJson("/api/english/voice/speak",
            new { text = "A value type holds its data directly.", voice = "am_michael" });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("audio/wav", res.Content.Headers.ContentType?.MediaType);
        Assert.Equal(46, (await res.Content.ReadAsByteArrayAsync()).Length);
        // Giọng và thời gian sinh đi kèm để màn hình gọi được tên engine đã đọc.
        Assert.Equal("am_michael", res.Headers.GetValues("X-Tts-Voice").First());
        Assert.Equal("812", res.Headers.GetValues("X-Tts-Ms").First());
        // Và câu đi xuống máy chủ đọc đúng nguyên văn, không bị thêm chỉ dẫn nào.
        Assert.Contains("A value type holds its data directly.", fake.LastBody);
    }

    /// <summary>
    /// ⚠️ **Thân không phải WAV thì phải BÁO, tuyệt đối không chuyển tiếp.**
    ///
    /// <para>Một trang lỗi HTML hay một thân rỗng mà cứ chuyển tiếp thì client phát ra
    /// im lặng — nhìn y như câu bị bỏ qua, và <b>không có gì báo</b>. Đây là chốt mà trạng
    /// thái "chưa bật" không bao giờ kiểm tới được.</para>
    /// </summary>
    [DbFact]
    public async Task Than_khong_phai_WAV_thi_tra_502_chu_khong_chuyen_tiep()
    {
        await using var fake = await FakeVoice.Start(async ctx =>
        {
            // 200 kèm HTML: đúng thứ một proxy chen vào giữa sẽ trả về.
            ctx.Response.ContentType = "text/html";
            await ctx.Response.WriteAsync("<html><body>oops</body></html>");
        });
        using var app = Pointing(fake);

        var res = await UserOf(app).PostJson("/api/english/voice/speak",
            new { text = "Hello.", voice = "af_heart" });

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.Contains("WAV", (await Json.Read(res)).GetProperty("error").GetString());
    }

    /// <summary>
    /// Lý do của máy chủ đọc đi THẲNG ra tới client, không bị gói lại thành một mã số.
    /// Câu đó nói đúng việc cần làm ("không có giọng …"), còn "lỗi 502" thì không.
    /// </summary>
    [DbFact]
    public async Task Ly_do_cua_may_chu_doc_di_thang_ra_client()
    {
        await using var fake = await FakeVoice.Start(async ctx =>
        {
            ctx.Response.StatusCode = 400;
            await ctx.Response.WriteAsJsonAsync(new { error = "khong co giong \"xx\"" });
        });
        using var app = Pointing(fake);

        var res = await UserOf(app).PostJson("/api/english/voice/speak",
            new { text = "Hello.", voice = "xx" });

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.Contains("khong co giong", (await Json.Read(res)).GetProperty("error").GetString());
    }

    [DbFact]
    public async Task Hoi_trang_thai_thi_noi_ra_model_va_danh_sach_giong()
    {
        await using var fake = await FakeVoice.Start(_ => Task.CompletedTask);
        using var app = Pointing(fake);

        var body = await Json.Ok(await UserOf(app).GetAsync("/api/english/voice"));

        Assert.True(body.GetProperty("configured").GetBoolean());
        Assert.True(body.GetProperty("reachable").GetBoolean());
        Assert.Equal("kokoro-v1.0.onnx", body.GetProperty("model").GetString());
        Assert.Equal(2, body.GetProperty("voices").GetArrayLength());
    }

    /// <summary>
    /// ⚠️ **`ok: false` nghĩa là máy chủ đã lên nhưng model CHƯA nạp xong — chưa đọc được.**
    ///
    /// <para>Gộp nó vào "gọi tới được" thì client bày nút đọc ra rồi lời gọi đầu hỏng, mà
    /// nó chỉ cần chờ thêm một giây. Nạp model đo thật mất ~0,94 giây, nên cửa sổ này có
    /// thật mỗi lần máy chủ đọc vừa khởi động.</para>
    /// </summary>
    [DbFact]
    public async Task Model_chua_nap_xong_thi_chua_tinh_la_goi_toi_duoc()
    {
        await using var fake = await FakeVoice.Start(_ => Task.CompletedTask, healthy: false);
        using var app = Pointing(fake);

        var body = await Json.Ok(await UserOf(app).GetAsync("/api/english/voice"));

        Assert.True(body.GetProperty("configured").GetBoolean());
        Assert.False(body.GetProperty("reachable").GetBoolean());
        Assert.Contains("chưa nạp xong", body.GetProperty("detail").GetString());
    }
}
