using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreChecking.Application.Abstractions;
using StoreChecking.Application.English;

namespace StoreChecking.Api.Controllers;

/// <summary>Tiếng Anh — từ vựng đã lưu và câu giữ lại khi luyện nói.</summary>
[ApiController]
[Authorize]
[Route("api/english")]
[Tags("Tiếng Anh")]
[Produces("application/json")]
public sealed class EnglishController(
    EnglishService english,
    ILocalAi localAi,
    DrillGradeService drill,
    SentenceExplainService explain,
    IEnglishVoice voice) : ControllerBase
{
    // ---------- Saved vocabulary ----------

    /// <summary>Từ vựng đã lưu.</summary>
    /// <remarks>Mới nhất trước. limit mặc định 50, tối đa 200.</remarks>
    [HttpGet("words")]
    public async Task<IActionResult> ListWords(int? limit, int? offset, CancellationToken ct) =>
        Ok(await english.ListWordsAsync(limit, offset, ct));

    /// <summary>Lưu một từ kèm kết quả AI.</summary>
    [HttpPost("words")]
    public async Task<IActionResult> AddWord([FromBody] SaveEnglishWordRequest body, CancellationToken ct)
    {
        var created = await english.AddWordAsync(body, ct);
        return Created($"/api/english/words/{created.Id}", created);
    }

    /// <summary>Xoá một từ đã lưu.</summary>
    [HttpDelete("words/{id:guid}")]
    public async Task<IActionResult> DeleteWord(Guid id, CancellationToken ct) =>
        await english.DeleteWordAsync(id, ct) ? NoContent() : NotFound();

    // ---------- Sentences kept from speaking practice ----------

    /// <summary>Câu đã lưu khi luyện nói.</summary>
    /// <remarks>Mới nhất trước. `q` tìm trong cả nội dung câu lẫn ghi chú, không phân biệt hoa thường.</remarks>
    [HttpGet("sentences")]
    public async Task<IActionResult> ListSentences(int? limit, int? offset, string? q, CancellationToken ct) =>
        Ok(await english.ListSentencesAsync(limit, offset, q, ct));

    /// <summary>Lưu một câu.</summary>
    /// <remarks>Lưu trùng câu thì trả lại bản ghi cũ với mã 200, không tạo thêm dòng.</remarks>
    [HttpPost("sentences")]
    public async Task<IActionResult> AddSentence([FromBody] SaveSentenceRequest body, CancellationToken ct)
    {
        var (dto, created) = await english.AddSentenceAsync(body, ct);

        // 200 rather than 201 when the sentence was already there. The client shows a
        // bookmark toggle, so a double tap must read as "already saved", not as a new row.
        return created
            ? Created($"/api/english/sentences/{dto.Id}", dto)
            : Ok(dto);
    }

    /// <summary>Xoá một câu đã lưu.</summary>
    [HttpDelete("sentences/{id:guid}")]
    public async Task<IActionResult> DeleteSentence(Guid id, CancellationToken ct) =>
        await english.DeleteSentenceAsync(id, ct) ? NoContent() : NotFound();

    // ---------- Bài học theo chủ đề ----------

    /// <summary>Danh sách chủ đề, theo thứ tự người dùng tự sắp, kèm số dòng mỗi chủ đề.</summary>
    /// <remarks>Không trả nội dung bài — màn hình danh sách không hiện nội dung, và một chủ đề là hàng chục dòng.</remarks>
    /// <param name="kind">`lesson` (mặc định) hoặc `translate` — hai mục tách rời nhau.</param>
    /// <param name="ct">Token huỷ của request.</param>
    [HttpGet("topics")]
    public async Task<IActionResult> ListTopics(string? kind, CancellationToken ct) =>
        Ok(await english.ListTopicsAsync(kind, ct));

    /// <summary>Mở một chủ đề: tên và toàn bộ dòng trong đó, đúng thứ tự.</summary>
    [HttpGet("topics/{id:guid}")]
    public async Task<IActionResult> GetTopic(Guid id, CancellationToken ct) =>
        await english.GetTopicAsync(id, ct) is { } t ? Ok(t) : NotFound();

    /// <summary>Lưu các chủ đề dán từ nơi khác vào.</summary>
    /// <remarks>
    /// Nhận cả DANH SÁCH chủ đề và ghi trong một transaction: một lần dán thường mang
    /// nhiều chủ đề, mà vào được một nửa thì người dùng phải tự dò xem nửa nào đã vào.
    /// </remarks>
    [HttpPost("topics")]
    public async Task<IActionResult> ImportTopics([FromBody] ImportTopicsRequest body, CancellationToken ct) =>
        Ok(await english.ImportTopicsAsync(body, ct));

    /// <summary>Lưu lại cả một chủ đề: tên và mọi dòng trong đó.</summary>
    /// <remarks>
    /// Thay thế toàn phần. Sửa một chữ, xoá một dòng, thêm một dòng và đổi thứ tự đều là
    /// cùng một thao tác trên cùng một danh sách ngắn — tách thành bốn endpoint là bốn
    /// đường cho một bài lưu dở.
    /// </remarks>
    [HttpPut("topics/{id:guid}")]
    public async Task<IActionResult> SaveTopic(Guid id, [FromBody] SaveTopicRequest body, CancellationToken ct) =>
        await english.SaveTopicAsync(id, body, ct) is { } t ? Ok(t) : NotFound();

    /// <summary>Đánh dấu / bỏ dấu "đang học dang dở" cho một chủ đề.</summary>
    /// <remarks>
    /// Endpoint riêng chứ không phải một trường trong PUT ở trên: tích một ô không nên
    /// đòi phải cầm sẵn toàn bộ nội dung bài, và lưu bài sau khi sửa cũng không được phép
    /// vô tình xoá dấu vì thiếu trường đó.
    /// </remarks>
    [HttpPut("topics/{id:guid}/studying")]
    public async Task<IActionResult> SetStudying(
        Guid id, [FromBody] SetStudyingRequest body, CancellationToken ct) =>
        await english.SetStudyingAsync(id, body, ct) is { } t ? Ok(t) : NotFound();

    /// <summary>Xếp một chủ đề vào một loại, hoặc bỏ ra khỏi mọi loại (<c>null</c>).</summary>
    /// <remarks>
    /// Endpoint riêng, cùng lý do với <c>studying</c>: chọn loại không nên đòi cầm sẵn
    /// toàn bộ nội dung bài, và lưu bài sau khi sửa cũng không được phép bỏ phân loại chỉ
    /// vì thiếu trường đó. Không đụng vào <c>updatedAt</c> — xếp vào một mục thì không
    /// sửa gì trong bài cả.
    /// </remarks>
    [HttpPut("topics/{id:guid}/category")]
    public async Task<IActionResult> SetCategory(
        Guid id, [FromBody] SetTopicCategoryRequest body, CancellationToken ct) =>
        await english.SetCategoryAsync(id, body, ct) is { } t ? Ok(t) : NotFound();

    /// <summary>Xoá một chủ đề. Mọi dòng trong đó đi theo.</summary>
    [HttpDelete("topics/{id:guid}")]
    public async Task<IActionResult> DeleteTopic(Guid id, CancellationToken ct) =>
        await english.DeleteTopicAsync(id, ct) ? NoContent() : NotFound();

    // ---------- Loại chủ đề ----------

    /// <summary>Danh sách loại. Dùng chung cho cả mục Bài học lẫn mục Luyện dịch.</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> ListCategories(CancellationToken ct) =>
        Ok(await english.ListCategoriesAsync(ct));

    /// <summary>Thêm một loại. Trùng tên (bỏ qua hoa thường và khoảng trắng) thì từ chối.</summary>
    [HttpPost("categories")]
    public async Task<IActionResult> AddCategory(
        [FromBody] SaveCategoryRequest body, CancellationToken ct) =>
        Ok(await english.AddCategoryAsync(body, ct));

    /// <summary>Đổi tên một loại. Mọi chủ đề thuộc loại đó theo liền vì chúng giữ id.</summary>
    [HttpPut("categories/{id:guid}")]
    public async Task<IActionResult> RenameCategory(
        Guid id, [FromBody] SaveCategoryRequest body, CancellationToken ct) =>
        await english.RenameCategoryAsync(id, body, ct) is { } c ? Ok(c) : NotFound();

    /// <summary>Xoá một loại. Chủ đề thuộc loại đó Ở LẠI, chỉ rơi về "chưa phân loại".</summary>
    [HttpDelete("categories/{id:guid}")]
    public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken ct) =>
        await english.DeleteCategoryAsync(id, ct) ? NoContent() : NotFound();

    // ---------- Kết quả sửa sai của phần luyện gõ ----------

    /// <summary>Các câu đã chấm, mới nhất trước.</summary>
    /// <remarks>
    /// `q` tìm trong đề tiếng Việt, câu đã gõ và lời nhận xét — người học dò lại thường
    /// nhớ cái nhận xét chứ không nhớ câu tiếng Anh. `wrongOnly=true` bỏ những câu AI đã
    /// nhận là đúng, và đó mới là danh sách ôn tập thật.
    /// </remarks>
    [HttpGet("attempts")]
    public async Task<IActionResult> ListAttempts(
        int? limit, int? offset, string? q, Guid? topicId, bool? wrongOnly, CancellationToken ct) =>
        Ok(await english.ListAttemptsAsync(limit, offset, q, topicId, wrongOnly ?? false, ct));

    /// <summary>Lưu kết quả chấm của cả một lượt luyện gõ.</summary>
    /// <remarks>
    /// Nhận DANH SÁCH và ghi trong một transaction: một lần bấm chấm là cả bài, mà đường
    /// tới laptop thì hay chập (xem ghi chú Tailscale trong CLAUDE.md của app) — gửi từng
    /// câu một là cách để nửa buổi học được lưu.
    /// </remarks>
    [HttpPost("attempts")]
    public async Task<IActionResult> SaveAttempts(
        [FromBody] SaveAttemptsRequest body, CancellationToken ct) =>
        Ok(await english.SaveAttemptsAsync(body, ct));

    /// <summary>Xoá một dòng đã lưu.</summary>
    [HttpDelete("attempts/{id:guid}")]
    public async Task<IActionResult> DeleteAttempt(Guid id, CancellationToken ct) =>
        await english.DeleteAttemptAsync(id, ct) ? NoContent() : NotFound();

    // ---------- Thống kê của tab Luyện thì ----------

    /// <summary>Số lần đúng/sai của từng câu và từng thì.</summary>
    /// <remarks>
    /// Thứ quyết định THỨ TỰ ÔN ở lượt sau — câu sai nhiều lên trước. Nằm ở máy chủ để
    /// luyện trên điện thoại rồi mở lại trên PC vẫn đúng thứ tự đó.
    /// ⚠️ Rỗng nghĩa là chưa luyện câu nào. Gọi hỏng thì KHÁC hẳn, và client phải giữ
    /// nguyên số đếm của nó chứ không được hiểu thành "chưa luyện gì".
    /// </remarks>
    [HttpGet("tense-stats")]
    public async Task<IActionResult> TenseStats([FromQuery] string? part, CancellationToken ct) =>
        Ok(await english.GetTenseStatsAsync(part, ct));

    /// <summary>Ghi một mẻ câu đã trả lời, và trả về số đếm mới.</summary>
    /// <remarks>
    /// Nhận cả mẻ vì đó thường là những gì dồn lại trong lúc laptop ngủ. `id` do client
    /// sinh, nên ⚠️ **gửi lại cùng một id không phải lỗi**: phản hồi mất trên đường về là
    /// chuyện sẽ xảy ra, client buộc phải gửi lại, và chỗ này làm lần gửi lại thành
    /// không-làm-gì thay vì đếm hai lần.
    /// </remarks>
    [HttpPost("tense-answers")]
    public async Task<IActionResult> SaveTenseAnswers(
        [FromBody] SaveTenseAnswersRequest body, CancellationToken ct) =>
        Ok(await english.SaveTenseAnswersAsync(body, ct));

    // ---------- Flashcards theo khoảng cách tăng dần ----------

    /// <summary>Mọi thẻ của người này, kèm lịch ôn.</summary>
    /// <remarks>
    /// ⚠️ Rỗng nghĩa là chưa có thẻ nào. Gọi hỏng thì KHÁC hẳn — client phải giữ nguyên
    /// lịch nó đang có chứ không được hiểu thành "chưa có thẻ", nếu không nó sẽ bày ra một
    /// bộ thẻ mới tinh và người học tưởng mất sạch tiến độ.
    /// </remarks>
    [HttpGet("srs-cards")]
    public async Task<IActionResult> SrsCards(CancellationToken ct) =>
        Ok(await english.GetSrsCardsAsync(ct));

    /// <summary>Ghi một mẻ thẻ đã ôn, và trả về cả bộ thẻ sau khi ghi.</summary>
    /// <remarks>
    /// ⚠️ Gộp theo luật **bản ôn SAU thắng**. Lịch là một trạng thái, không phải số đếm:
    /// hai máy cùng ôn một thẻ lúc mất mạng thì cái đúng là lịch của lần ôn sau. Chỗ này
    /// cố ý khác `tense-answers`, nơi mỗi lần trả lời là một dòng vì hai con số đếm không
    /// gộp được.
    /// ⚠️ Gửi lại một thẻ không phải lỗi, và một thẻ mà máy chủ đang giữ bản mới hơn cũng
    /// không phải lỗi — nó vẫn được báo là xong, nếu không client gửi lại mãi.
    /// </remarks>
    [HttpPost("srs-cards")]
    public async Task<IActionResult> SaveSrsCards(
        [FromBody] SaveSrsCardsRequest body, CancellationToken ct) =>
        Ok(await english.SaveSrsCardsAsync(body, ct));

    /// <summary>Bỏ hẳn một thẻ.</summary>
    /// <remarks>
    /// ⚠️ Thẻ không có thì KHÔNG phải lỗi: bấm "Bỏ thẻ" trên hai máy, hay bấm lại sau một
    /// lần phản hồi mất trên đường về, đều là chuyện sẽ xảy ra — và ở cả hai thì kết quả
    /// mong muốn đã đạt rồi.
    /// ⚠️ Khoá thẻ là chính mặt trước đã chuẩn hoá, nên nó phải đi trong THÂN yêu cầu chứ
    /// không nằm trên địa chỉ: một cụm từ có dấu gạch chéo hay dấu chấm hỏi sẽ không đi
    /// qua nổi phần định tuyến, và nó hỏng im lặng với đúng mấy thẻ đó.
    /// </remarks>
    [HttpPost("srs-cards/delete")]
    public async Task<IActionResult> DeleteSrsCard(
        [FromBody] DeleteSrsCardRequest body, CancellationToken ct)
    {
        await english.DeleteSrsCardAsync(body.CardId ?? "", ct);
        return NoContent();
    }

    // ---------- Chấm bài bằng model chạy TẠI MÁY ----------

    /// <summary>Model tại máy có dùng được không, và là model nào.</summary>
    /// <remarks>
    /// Giao diện gọi trước khi bày nút chấm, để không mời người dùng bấm một thứ đang tắt.
    /// ⚠️ Không bao giờ trả lỗi: "không gọi tới được" chính là một câu trả lời hợp lệ.
    /// </remarks>
    [HttpGet("ai")]
    public async Task<IActionResult> AiStatus(CancellationToken ct)
    {
        var st = await localAi.ProbeAsync(ct);
        return Ok(new
        {
            configured = localAi.Configured,
            reachable = st.Reachable,
            hasModel = st.HasModel,
            model = st.Model,
            installed = st.Installed,
            maxItems = localAi.MaxItems,
            deadlineMs = localAi.DeadlineMs,
            detail = st.Detail,
        });
    }

    /// <summary>Chấm một mẻ câu dịch bằng model tại máy.</summary>
    /// <remarks>
    /// Cùng hình dạng request/response với hàm Gemini trên Vercel, nên client đổi engine mà
    /// không phải đổi cách đọc kết quả. Bên trong thì chấm TỪNG CÂU MỘT — xem ILocalAi.
    /// </remarks>
    [HttpPost("ai/grade")]
    public async Task<IActionResult> AiGrade(
        [FromBody] GradeDrillRequest? body, CancellationToken ct)
    {
        // ⚠️ Kiểm thân request TRƯỚC khi nhìn tới cấu hình. Ngược lại thì một request sai
        // nhận câu trả lời khác nhau tuỳ máy chủ có bật model hay không — cùng một lỗi của
        // client mà lúc thì 400 lúc thì 503, không ai lần ra được.
        var items = drill.Clean(body?.Items);
        if (items.Count == 0) return BadRequest(new { error = "Chưa có câu nào để chấm." });

        if (!localAi.Configured)
            return StatusCode(503, new { error = "Máy chủ chưa bật phần chấm tại máy (thiếu Ai__Url)." });

        try
        {
            return Ok(await drill.GradeAsync(items, ct));
        }
        catch (InvalidOperationException ex)
        {
            // 502: máy chủ này chạy tốt, thứ ở phía sau nó mới hỏng. Thông điệp đi thẳng ra
            // vì nó nói đúng việc cần làm (chưa chạy model, chưa pull model, hết giờ).
            return StatusCode(502, new { error = ex.Message });
        }
    }

    /// <summary>Câu này đang dùng ngữ pháp gì.</summary>
    /// <remarks>
    /// Một câu một lời gọi — không có mẻ nào ở đây, vì người học bấm vào đúng một câu.
    /// Cùng cách trả lỗi với <see cref="AiGrade"/> để client đọc một kiểu.
    /// </remarks>
    [HttpPost("ai/explain")]
    public async Task<IActionResult> AiExplain(
        [FromBody] ExplainSentenceRequest? body, CancellationToken ct)
    {
        // Kiểm thân request TRƯỚC khi nhìn tới cấu hình — cùng lý do với ai/grade.
        var en = SentenceExplainService.CleanEn(body?.En);
        if (en.Length == 0) return BadRequest(new { error = "Chưa có câu tiếng Anh nào để giải thích." });

        if (!localAi.Configured)
            return StatusCode(503, new { error = "Máy chủ chưa bật phần AI tại máy (thiếu Ai__Url)." });

        try
        {
            return Ok(await explain.ExplainAsync(en, SentenceExplainService.CleanVi(body?.Vi), ct));
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(502, new { error = ex.Message });
        }
    }

    // ---------- Giọng đọc tiếng Anh bằng model chạy TẠI MÁY ----------

    /// <summary>Máy đọc tại máy có dùng được không, và có những giọng nào.</summary>
    /// <remarks>
    /// ⚠️ Không bao giờ trả lỗi — cùng luật với <see cref="AiStatus"/>: "không gọi tới được"
    /// là một câu trả lời hợp lệ, và client còn giọng của máy để lùi về.
    ///
    /// Danh sách giọng đi theo câu trả lời này thay vì nằm cứng ở client: giọng là thứ của
    /// model, nên một bản model khác là một danh sách khác. Client bày ra đúng cái đang có.
    /// </remarks>
    [HttpGet("voice")]
    public async Task<IActionResult> VoiceStatus(CancellationToken ct)
    {
        var st = await voice.ProbeAsync(ct);
        return Ok(new
        {
            configured = voice.Configured,
            reachable = st.Reachable,
            model = st.Model,
            voices = st.Voices,
            detail = st.Detail,
        });
    }

    /// <summary>Đọc một câu thành tiếng. Trả về byte của file WAV.</summary>
    /// <remarks>
    /// ⚠️ <b>Trả BYTE audio, không trả base64 trong JSON</b> — cùng lý do đã ghi cho
    /// <c>api/speak.js</c> bên app: base64 phình 33% cho một thứ chỉ để phát ra loa. Lỗi thì
    /// mới trả JSON, client phân biệt bằng <c>Content-Type</c>.
    ///
    /// ⚠️ <b>Không kiểm độ dài câu ở đây.</b> Máy chủ đọc đã có mức chặn của chính nó, và
    /// nó mới là bên biết model chịu được bao nhiêu. Đặt thêm một con số ở đây là hai mức
    /// chặn cho cùng một việc, rồi hai câu báo lỗi khác nhau cho cùng một nguyên nhân.
    /// </remarks>
    [HttpPost("voice/speak")]
    public async Task<IActionResult> VoiceSpeak(
        [FromBody] SpeakSentenceRequest? body, CancellationToken ct)
    {
        // Kiểm thân request TRƯỚC khi nhìn tới cấu hình — cùng lý do với ai/grade.
        var text = (body?.Text ?? "").Trim();
        if (text.Length == 0) return BadRequest(new { error = "Chưa có câu nào để đọc." });

        if (!voice.Configured)
            return StatusCode(503, new { error = "Máy chủ chưa bật giọng đọc tại máy (thiếu Kokoro__Url)." });

        try
        {
            var clip = await voice.SpeakAsync(text, (body?.Voice ?? "").Trim(), body?.Speed ?? 0, ct);
            Response.Headers["X-Tts-Voice"] = clip.Voice;
            Response.Headers["X-Tts-Ms"] = clip.Ms.ToString();
            return File(clip.Wav, "audio/wav");
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(502, new { error = ex.Message });
        }
    }
}

/// <summary>Một câu cần đọc.</summary>
/// <param name="Text">Câu tiếng Anh. Rỗng thì trả 400.</param>
/// <param name="Voice">Tên giọng. Để trống thì máy chủ đọc dùng giọng mặc định của nó.</param>
/// <param name="Speed">Nhanh chậm. 0 hoặc thiếu thì lấy mức đã đặt ở máy chủ.</param>
public sealed record SpeakSentenceRequest(string? Text, string? Voice, double? Speed);
