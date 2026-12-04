using Xunit;

namespace StoreChecking.ContractTests;

/// <summary>
/// Một Fact tự bỏ qua, kèm lý do, khi không có máy đọc nào đang chạy trên máy này.
///
/// <para>Cùng lý do với <see cref="DbFactAttribute"/>: không có phép bỏ qua này thì cả bộ
/// test đỏ trên CI và trên mọi máy chưa dựng Kokoro, mà một lần đỏ như vậy nghĩa là hai
/// chuyện hoàn toàn khác nhau.</para>
///
/// <para>⚠️ Hỏi MỘT LẦN cho cả lần chạy (<c>Lazy</c>): mỗi test một lần hỏi là mỗi test
/// một lần chờ hết hạn trên máy không có máy đọc.</para>
/// </summary>
public sealed class VoiceFactAttribute : FactAttribute
{
    /// <summary>Địa chỉ máy đọc, cùng mặc định với <c>tools/kokoro-server.py</c>.</summary>
    public const string Url = "http://127.0.0.1:5055/";

    private static readonly Lazy<bool> Alive = new(() =>
    {
        try
        {
            using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            return c.GetAsync(Url + "health").GetAwaiter().GetResult().IsSuccessStatusCode;
        }
        catch { return false; }
    });

    public VoiceFactAttribute()
    {
        if (!TestDatabase.IsAvailable) Skip = TestDatabase.SkipReason;
        else if (!Alive.Value)
            Skip = $"Không có máy đọc nào ở {Url} — chạy tools/kokoro-server.py rồi thử lại.";
    }
}
