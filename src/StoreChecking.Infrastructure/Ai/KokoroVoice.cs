using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StoreChecking.Application.Abstractions;

namespace StoreChecking.Infrastructure.Ai;

/// <summary>
/// Đọc tiếng Anh bằng model Kokoro chạy tại máy, qua <c>tools/kokoro-server.py</c>.
///
/// <para>Lớp này chỉ là đường ống: nó không sinh tiếng, không giữ model. Model nằm ở
/// tiến trình Python ngoài container, vì nó phải <b>nạp một lần rồi giữ</b> (nạp mất ~1
/// giây) và vì ONNX Runtime không có chỗ nào chạy được bên trong ảnh API này.</para>
/// </summary>
public sealed class KokoroVoice(
    IHttpClientFactory http,
    ILogger<KokoroVoice> log,
    KokoroOptions options) : IEnglishVoice
{
    public bool Configured => options.Enabled;

    private Uri At(string path) =>
        new(new Uri(options.Url.EndsWith('/') ? options.Url : options.Url + "/"), path);

    public async Task<EnglishVoiceStatus> ProbeAsync(CancellationToken ct = default)
    {
        if (!Configured)
            return new EnglishVoiceStatus(false, "", [], "Chưa đặt Kokoro__Url nên giọng đọc tại máy đang tắt.");

        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);

            using var res = await client.GetAsync(At("health"), ct);
            if (!res.IsSuccessStatusCode)
            {
                return new EnglishVoiceStatus(false, "", [],
                    $"Máy chủ đọc trả về {(int)res.StatusCode}.");
            }

            var body = await res.Content.ReadFromJsonAsync<HealthDto>(ct);
            var voices = body?.Voices ?? [];
            // ⚠️ `ok: false` nghĩa là máy chủ đã lên nhưng model CHƯA nạp xong. Gộp nó vào
            // "gọi tới được" thì client bày nút đọc ra rồi lời gọi đầu hỏng — mà nó chỉ cần
            // chờ thêm một giây.
            return new EnglishVoiceStatus(
                body?.Ok == true, body?.Model ?? "", voices,
                body?.Ok == true ? "" : "Máy chủ đọc đã lên nhưng model chưa nạp xong.");
        }
        catch (Exception ex)
        {
            // Không gọi tới được là một câu trả lời hợp lệ, không phải lỗi để ném lên.
            return new EnglishVoiceStatus(false, "", [], Short(ex));
        }
    }

    public async Task<EnglishVoiceClip> SpeakAsync(
        string text, string voice, double speed, CancellationToken ct = default)
    {
        if (!Configured)
            throw new InvalidOperationException("Chưa đặt Kokoro__Url nên giọng đọc tại máy đang tắt.");

        using var client = http.CreateClient();
        client.Timeout = TimeSpan.FromMilliseconds(options.CallTimeoutMs);

        var payload = new { text, voice, speed = speed > 0 ? speed : options.Speed };

        // ⚠️ **`StringContent`, KHÔNG phải `PostAsJsonAsync`.** `JsonContent` không biết
        // trước độ dài nên HttpClient gửi `Transfer-Encoding: chunked`, mà
        // `http.server` của Python chỉ đọc đúng `Content-Length` — thân request tới tay
        // máy đọc là **RỖNG**, và nó trả về "khong co cau nao de doc". Hỏng kiểu đó nhìn
        // như lỗi của app chứ không như lỗi truyền tin. Đã dính thật, và chỉ lộ ra khi
        // chạy qua máy đọc THẬT: một máy chủ giả bằng Kestrel đọc chunked bình thường nên
        // nó không bao giờ thấy.
        var body = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        HttpResponseMessage res;
        try
        {
            res = await client.PostAsync(At("speak"), body, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                $"Máy đọc tại máy quá {options.CallTimeoutMs / 1000}s chưa trả lời.");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Không gọi được tới máy đọc tại máy: " + Short(ex));
        }

        using (res)
        {
            if (!res.IsSuccessStatusCode)
            {
                // Lý do của máy chủ Python nói đúng việc cần làm (tên giọng sai, câu quá
                // dài), nên đi thẳng ra thay vì bị gói lại thành một mã số.
                var why = await Why(res, ct);
                throw new InvalidOperationException(why);
            }

            var wav = await res.Content.ReadAsByteArrayAsync(ct);
            // ⚠️ Kiểm đúng là WAV, không chỉ kiểm "có byte". Một thân rỗng hay một trang
            // lỗi HTML mà cứ chuyển tiếp thì client phát ra im lặng — nhìn như câu bị bỏ
            // qua, và không có gì báo.
            if (wav.Length < 44 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF")
            {
                log.LogWarning("Máy đọc trả về {Len} byte không phải WAV", wav.Length);
                throw new InvalidOperationException("Máy đọc trả về thứ không phải WAV.");
            }

            var ms = int.TryParse(Head(res, "X-Tts-Ms"), out var v) ? v : 0;
            var used = Head(res, "X-Tts-Voice");
            return new EnglishVoiceClip(wav, used.Length > 0 ? used : voice, ms);
        }
    }

    private static string Head(HttpResponseMessage res, string name) =>
        res.Headers.TryGetValues(name, out var vals) ? vals.FirstOrDefault() ?? "" : "";

    private static async Task<string> Why(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e))
                return e.GetString() ?? $"Máy đọc trả về {(int)res.StatusCode}.";
        }
        catch
        {
            // Thân không phải JSON thì giữ mã số — vẫn hơn là một câu bịa.
        }
        return $"Máy đọc trả về {(int)res.StatusCode}.";
    }

    private static string Short(Exception ex) =>
        ex.Message.Length > 160 ? ex.Message[..160] : ex.Message;

    private sealed record HealthDto(bool Ok, string Model, List<string> Voices);
}
