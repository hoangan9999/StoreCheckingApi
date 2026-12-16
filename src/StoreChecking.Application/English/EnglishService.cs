using System.Text.Json;
using StoreChecking.Application.Abstractions;
using StoreChecking.Application.Common;
using StoreChecking.Domain.Entities;

namespace StoreChecking.Application.English;

/// <summary>
/// Saved vocabulary and sentences kept from speaking practice.
/// </summary>
public sealed class EnglishService(
    IEnglishWordRepository words,
    ISavedSentenceRepository sentences,
    IEnglishTopicRepository topics,
    IEnglishCategoryRepository categories,
    IEnglishAttemptRepository attempts,
    IEnglishTenseAnswerRepository tenseAnswers,
    IEnglishSrsCardRepository srsCards,
    ICurrentUser user,
    IUnitOfWork uow)
{
    // Rows are mapped here, in memory, on purpose.
    //
    // Reaching for `row.Data.RootElement` inside a LINQ projection looks harmless and is
    // not: EF then wants to read the jsonb column as JsonElement? while the property maps
    // to JsonDocument, and gives up while compiling the query with
    //   "No coercion operator is defined between types 'JsonDocument' and 'JsonElement?'"
    // Nothing caught that, so GET /words answered a bare 500 with an empty body for its
    // whole life. Ordinary object construction, outside any IQueryable, is always safe.
    private static EnglishWordDto ToDto(EnglishWord r) => new(r.Id, r.Word, r.Data.RootElement, r.CreatedAt);

    private static SavedSentenceDto ToDto(SavedSentence r) =>
        new(r.Id, r.Text, r.Note, r.Context, r.CreatedAt);

    // ---------- Saved vocabulary ----------

    public async Task<Paged<EnglishWordDto>> ListWordsAsync(int? limit, int? offset, CancellationToken ct = default)
    {
        var take = Page.Limit(limit);
        var skip = Page.Offset(offset);

        var total = await words.CountAsync(ct);
        var rows = await words.ListAsync(skip, take, ct);

        return new Paged<EnglishWordDto>(total, take, skip, rows.Select(ToDto).ToList());
    }

    public async Task<EnglishWordDto> AddWordAsync(SaveEnglishWordRequest body, CancellationToken ct = default)
    {
        var word = (body.Word ?? "").Trim();
        if (word.Length == 0) throw new ValidationException("Thiếu từ vựng.");

        var row = new EnglishWord
        {
            UserId = user.Id,
            Word = word,
            // Copied out of the request buffer: the incoming JsonElement is only valid
            // while the request body is alive, and EF writes this well after that.
            Data = JsonDocument.Parse(body.Data.GetRawText()),
        };
        words.Add(row);
        await uow.SaveChangesAsync(ct);

        return ToDto(row);
    }

    /// <returns><c>false</c> when no such word belongs to the current user.</returns>
    public async Task<bool> DeleteWordAsync(Guid id, CancellationToken ct = default)
    {
        var row = await words.FindAsync(id, ct);
        if (row is null) return false;

        words.Remove(row);
        await uow.SaveChangesAsync(ct);
        return true;
    }

    // ---------- Sentences kept from speaking practice ----------

    public async Task<Paged<SavedSentenceDto>> ListSentencesAsync(
        int? limit, int? offset, string? query, CancellationToken ct = default)
    {
        var take = Page.Limit(limit);
        var skip = Page.Offset(offset);

        var (total, rows) = await sentences.SearchAsync(query, skip, take, ct);

        return new Paged<SavedSentenceDto>(total, take, skip, rows.Select(ToDto).ToList());
    }

    /// <summary>
    /// Keeps one sentence.
    /// <para>Saving the same text twice is a no-op rather than an error: the client shows a
    /// bookmark toggle, and a double tap must not create duplicates. The caller can tell
    /// the two apart because the HTTP status differs — 201 for a new row, 200 for one that
    /// already existed.</para>
    /// </summary>
    public async Task<(SavedSentenceDto Dto, bool Created)> AddSentenceAsync(
        SaveSentenceRequest body, CancellationToken ct = default)
    {
        var text = (body.Text ?? "").Trim();
        if (text.Length == 0) throw new ValidationException("Thiếu nội dung câu.");

        // Runs through the query filter, so it only ever finds the caller's own rows: two
        // people saving the same sentence each get one of their own.
        var existing = await sentences.FindByTextAsync(text, ct);
        if (existing is not null) return (ToDto(existing), false);

        var row = new SavedSentence
        {
            UserId = user.Id,
            Text = text,
            Note = (body.Note ?? "").Trim(),
            Context = (body.Context ?? "").Trim(),
        };
        sentences.Add(row);
        await uow.SaveChangesAsync(ct);

        return (ToDto(row), true);
    }

    /// <returns><c>false</c> when no such sentence belongs to the current user.</returns>
    public async Task<bool> DeleteSentenceAsync(Guid id, CancellationToken ct = default)
    {
        var row = await sentences.FindAsync(id, ct);
        if (row is null) return false;

        sentences.Remove(row);
        await uow.SaveChangesAsync(ct);
        return true;
    }

    // ---------- Bài học theo chủ đề ----------

    private static LessonLineDto ToDto(EnglishLessonLine r) =>
        new(r.Id, r.Kind, r.Speaker, r.En, r.Vi);

    /// <summary>
    /// Every topic of one kind, in the user's own order, with how many rows each one holds.
    /// </summary>
    /// <param name="kind">
    /// <c>lesson</c> (the default when not given) or <c>translate</c>.
    /// <para>⚠️ Defaulting to <c>lesson</c> rather than "everything" is deliberate: the two
    /// kinds are drawn on screen in completely different ways, so a mixed list renders
    /// wrong rather than merely long — and an older client that asks without the parameter
    /// keeps getting exactly what it got before.</para>
    /// </param>
    public async Task<IReadOnlyList<TopicSummaryDto>> ListTopicsAsync(
        string? kind = null, CancellationToken ct = default)
    {
        var want = TopicKind(kind);
        var rows = await topics.ListAsync(ct);
        var counts = await topics.CountsAsync(ct);

        return rows.Where(t => t.Kind == want).Select(t =>
        {
            var c = counts.TryGetValue(t.Id, out var n) ? n : (Lines: 0, Phrases: 0);
            return new TopicSummaryDto(
                t.Id, t.Title, t.Kind, c.Lines, c.Phrases, t.Studying, t.CategoryId,
                t.CreatedAt, t.UpdatedAt);
        }).ToList();
    }

    /// <returns><c>null</c> when the current user has no topic with that id.</returns>
    public async Task<TopicDto?> GetTopicAsync(Guid id, CancellationToken ct = default)
    {
        var t = await topics.FindAsync(id, ct);
        if (t is null) return null;

        var lines = await topics.LinesAsync(t.Id, ct);
        return new TopicDto(
            t.Id, t.Title, t.Kind, lines.Select(ToDto).ToList(), t.CreatedAt, t.UpdatedAt);
    }

    /// <summary>
    /// Save whole lessons pasted in from somewhere else.
    /// <para>Takes a list and writes them in one transaction, because one paste normally
    /// carries several topics. Half a paste landing would leave the user to work out which
    /// half, from content they would have to re-read to recognise.</para>
    /// <para>New topics go above the existing ones, newest first, which is where somebody
    /// who just pasted something expects to find it.</para>
    /// </summary>
    public async Task<IReadOnlyList<TopicSummaryDto>> ImportTopicsAsync(
        ImportTopicsRequest body, CancellationToken ct = default)
    {
        var wanted = body.Topics ?? [];
        if (wanted.Count == 0) throw new ValidationException("Không có chủ đề nào để lưu.");

        var kind = TopicKind(body.Kind);
        var position = (await topics.MinPositionAsync(ct) ?? 0) - wanted.Count;
        var now = DateTimeOffset.UtcNow;
        var made = new List<TopicSummaryDto>();

        foreach (var w in wanted)
        {
            var topic = new EnglishTopic
            {
                // Sinh id ở đây chứ không để database sinh. Dòng con mang topic_id, mà
                // nếu id chỉ có SAU khi lưu thì lúc dựng chúng nó mang Guid rỗng và khoá
                // ngoại gãy — hỏng ngay đường thành công, không hỏng đường kiểm tra nào.
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Title = Title(w.Title),
                Kind = kind,
                Position = position++,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var lines = BuildLines(topic.Id, w.Lines);

            topics.Add(topic);
            topics.AddLines(lines);

            made.Add(new TopicSummaryDto(
                topic.Id, topic.Title, topic.Kind,
                lines.Count(l => l.Kind == EnglishLessonLine.Line),
                lines.Count(l => l.Kind == EnglishLessonLine.Phrase),
                topic.Studying, topic.CategoryId, topic.CreatedAt, topic.UpdatedAt));
        }

        await uow.SaveChangesAsync(ct);
        return made;
    }

    /// <summary>
    /// Replace a topic whole: its title and every row of it.
    /// <para>One call rather than one per row. Editing a typo, deleting a line, adding one
    /// and reordering are all the same operation on the same small list, and splitting
    /// them into four endpoints would be four ways for a lesson to end up half-saved.</para>
    /// </summary>
    /// <remarks>
    /// ⚠️ Deliberately does NOT touch <see cref="EnglishTopic.Kind"/> either. A topic does
    /// not change which list it lives in because somebody edited its text, and letting an
    /// edit move it would hand the other list a topic it cannot draw.
    /// </remarks>
    /// <remarks>
    /// ⚠️ Deliberately does NOT touch <see cref="EnglishTopic.Studying"/>. Fixing a typo in
    /// a lesson is not a statement about whether it is still being studied, and quietly
    /// clearing the mark on every save would make the mark useless exactly for the lesson
    /// being worked on. A contract test holds this.
    /// </remarks>
    /// <returns><c>null</c> when the current user has no topic with that id.</returns>
    public async Task<TopicDto?> SaveTopicAsync(
        Guid id, SaveTopicRequest body, CancellationToken ct = default)
    {
        var topic = await topics.FindAsync(id, ct);
        if (topic is null) return null;

        var lines = BuildLines(topic.Id, body.Lines);

        topic.Title = Title(body.Title);
        topic.UpdatedAt = DateTimeOffset.UtcNow;

        // Thrown away and written again rather than matched up row by row. The rows carry
        // nothing worth keeping — no history, no references — so pairing them by id would
        // be bookkeeping that buys nothing and can go wrong.
        topics.RemoveLines(await topics.LinesAsync(topic.Id, ct));
        topics.AddLines(lines);

        await uow.SaveChangesAsync(ct);
        return new TopicDto(topic.Id, topic.Title, topic.Kind, lines.Select(ToDto).ToList(),
            topic.CreatedAt, topic.UpdatedAt);
    }

    /// <summary>
    /// Tick or untick "đang học dang dở" on one topic.
    /// <para>Kept apart from <see cref="SaveTopicAsync"/> so that ticking a box costs one
    /// small call and cannot rewrite any lesson content by accident.</para>
    /// <para><c>UpdatedAt</c> is left alone on purpose: the column means "the lesson was
    /// edited", it is what the list shows as the date, and ticking a box edits nothing.</para>
    /// </summary>
    /// <returns><c>null</c> when the current user has no topic with that id.</returns>
    public async Task<TopicSummaryDto?> SetStudyingAsync(
        Guid id, SetStudyingRequest body, CancellationToken ct = default)
    {
        var topic = await topics.FindAsync(id, ct);
        if (topic is null) return null;

        topic.Studying = body.Studying;
        await uow.SaveChangesAsync(ct);

        return await SummaryAsync(topic, ct);
    }

    // ---------- Phân loại chủ đề ----------

    /// <summary>
    /// Every category the user has made. One list shared by both lists of topics — see
    /// <see cref="EnglishCategory"/> for why it is not split per kind.
    /// </summary>
    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken ct = default) =>
        (await categories.ListAsync(ct))
            .Select(c => new CategoryDto(c.Id, c.Name, c.CreatedAt)).ToList();

    /// <summary>
    /// Make a new category.
    /// <para>Refuses a name already in use, ignoring case and surrounding spaces. That is
    /// the <b>only</b> place in this feature where a category is matched by its text, and
    /// it exists precisely so that nothing else ever has to: two rows both called
    /// "Công việc" would leave the user choosing between identical entries in a dropdown
    /// with no way to tell which topics went where.</para>
    /// </summary>
    public async Task<CategoryDto> AddCategoryAsync(
        SaveCategoryRequest body, CancellationToken ct = default)
    {
        var name = CategoryName(body.Name);
        if (await categories.FindByNameAsync(name, null, ct) is { } dup)
            throw new ValidationException($"Đã có loại tên {dup.Name}.");

        var row = new EnglishCategory
        {
            UserId = user.Id,
            Name = name,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        categories.Add(row);
        await uow.SaveChangesAsync(ct);

        return new CategoryDto(row.Id, row.Name, row.CreatedAt);
    }

    /// <summary>
    /// Rename a category. Every topic filed under it follows, because topics hold the id
    /// and not the text — that is the whole point of the table existing.
    /// </summary>
    /// <returns><c>null</c> when the current user has no category with that id.</returns>
    public async Task<CategoryDto?> RenameCategoryAsync(
        Guid id, SaveCategoryRequest body, CancellationToken ct = default)
    {
        var row = await categories.FindAsync(id, ct);
        if (row is null) return null;

        var name = CategoryName(body.Name);
        // `id` is excluded so that re-saving a category under its own name, or changing
        // only its capitalisation, is not reported as a clash with itself.
        if (await categories.FindByNameAsync(name, id, ct) is { } dup)
            throw new ValidationException($"Đã có loại tên {dup.Name}.");

        row.Name = name;
        await uow.SaveChangesAsync(ct);

        return new CategoryDto(row.Id, row.Name, row.CreatedAt);
    }

    /// <summary>
    /// Delete a category.
    /// <para>⚠️ The topics filed under it <b>stay</b>, and fall back to "chưa phân
    /// loại" (<c>on delete set null</c> in db/025). Deleting a label is not deleting the
    /// lessons wearing it, and a cascade here would be a "delete every lesson in this
    /// group" button sitting next to Rename with nothing to warn anybody.</para>
    /// </summary>
    /// <returns><c>false</c> when no such category belongs to the current user.</returns>
    public async Task<bool> DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        var row = await categories.FindAsync(id, ct);
        if (row is null) return false;

        categories.Remove(row);
        await uow.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// File one topic under a category, or take it out of every category with <c>null</c>.
    /// <para>Its own endpoint for the same reason as <see cref="SetStudyingAsync"/>:
    /// picking a category must not need the lesson's whole contents in hand, and saving
    /// an edited lesson must not be able to unfile it.</para>
    /// <para><c>UpdatedAt</c> is left alone — the column means "the lesson was edited",
    /// and filing it under a heading edits nothing.</para>
    /// </summary>
    /// <returns><c>null</c> when the current user has no topic with that id.</returns>
    public async Task<TopicSummaryDto?> SetCategoryAsync(
        Guid id, SetTopicCategoryRequest body, CancellationToken ct = default)
    {
        var topic = await topics.FindAsync(id, ct);
        if (topic is null) return null;

        // Refused rather than stored: the query filter means another user's category id
        // is simply not found here, so letting it through would write a dangling id that
        // reads as "chưa phân loại" on screen while the database says otherwise.
        if (body.CategoryId is { } wanted && await categories.FindAsync(wanted, ct) is null)
            throw new ValidationException("Không có loại đó.");

        topic.CategoryId = body.CategoryId;
        await uow.SaveChangesAsync(ct);

        return await SummaryAsync(topic, ct);
    }

    private static string CategoryName(string? raw)
    {
        var n = (raw ?? "").Trim();
        if (n.Length == 0) throw new ValidationException("Loại phải có tên.");
        return n;
    }

    /// <summary>The list row for one topic, so the client need not reload the whole list.</summary>
    private async Task<TopicSummaryDto> SummaryAsync(EnglishTopic topic, CancellationToken ct)
    {
        var counts = await topics.CountsAsync(ct);
        var c = counts.TryGetValue(topic.Id, out var n) ? n : (Lines: 0, Phrases: 0);
        return new TopicSummaryDto(
            topic.Id, topic.Title, topic.Kind, c.Lines, c.Phrases, topic.Studying,
            topic.CategoryId, topic.CreatedAt, topic.UpdatedAt);
    }

    /// <returns><c>false</c> when no such topic belongs to the current user.</returns>
    public async Task<bool> DeleteTopicAsync(Guid id, CancellationToken ct = default)
    {
        var topic = await topics.FindAsync(id, ct);
        if (topic is null) return false;

        // The lines go with it by `on delete cascade` in db/022.
        topics.Remove(topic);
        await uow.SaveChangesAsync(ct);
        return true;
    }

    private static string Title(string? raw)
    {
        var t = (raw ?? "").Trim();
        if (t.Length == 0) throw new ValidationException("Chủ đề phải có tên.");
        return t;
    }

    private static string Kind(string? raw) =>
        (raw ?? "").Trim().ToLowerInvariant() switch
        {
            EnglishLessonLine.Line => EnglishLessonLine.Line,
            EnglishLessonLine.Phrase => EnglishLessonLine.Phrase,
            EnglishLessonLine.Para => EnglishLessonLine.Para,
            EnglishLessonLine.Level => EnglishLessonLine.Level,
            EnglishLessonLine.Note => EnglishLessonLine.Note,
            EnglishLessonLine.Code => EnglishLessonLine.Code,
            _ => throw new ValidationException(
                "Loại dòng phải là 'line', 'phrase', 'para', 'level', 'note' hoặc 'code'."),
        };

    /// <summary>Which list a topic belongs to; anything unknown is refused, not guessed.</summary>
    private static string TopicKind(string? raw)
    {
        var k = (raw ?? "").Trim().ToLowerInvariant();
        if (k.Length == 0) return EnglishTopic.Lesson;
        return k switch
        {
            EnglishTopic.Lesson => EnglishTopic.Lesson,
            EnglishTopic.Translate => EnglishTopic.Translate,
            _ => throw new ValidationException("Mục phải là 'lesson' hoặc 'translate'."),
        };
    }

    /// <summary>
    /// Turn what the client sent into rows, checking the shape as it goes.
    /// <para>Checked here rather than left to the database: the constraint in db/022 would
    /// catch a phrase carrying a speaker, but as a raw Postgres error with no idea which
    /// of fifty rows caused it.</para>
    /// </summary>
    private List<EnglishLessonLine> BuildLines(Guid topicId, IReadOnlyList<SaveLessonLine>? raw)
    {
        var input = raw ?? [];
        if (input.Count == 0) throw new ValidationException("Chủ đề phải có ít nhất một dòng.");

        var rows = new List<EnglishLessonLine>(input.Count);
        var position = 0;

        foreach (var l in input)
        {
            var kind = Kind(l.Kind);
            var speaker = (l.Speaker ?? "").Trim().ToLowerInvariant();
            var en = (l.En ?? "").Trim();
            // Trimmed at the ends only: a note keeps its own line breaks and indentation,
            // which is what makes a pasted code sample still readable.
            var vi = (l.Vi ?? "").Trim();

            if (en.Length == 0 && kind != EnglishLessonLine.Note)
                throw new ValidationException("Dòng nào cũng phải có phần tiếng Anh.");

            if (kind == EnglishLessonLine.Line)
            {
                if (speaker != EnglishLessonLine.Teacher && speaker != EnglishLessonLine.You)
                    throw new ValidationException("Câu hội thoại phải là của 'teacher' hoặc 'you'.");
            }
            else
            {
                speaker = "";
            }

            // Cả bài dịch đứng trên đúng dòng này: `vi` là đề, `en` là bản dịch. Thiếu
            // `vi` thì bài còn mỗi bản tiếng Anh — không còn gì để dịch, mà nhìn vẫn như
            // một bài hợp lệ.
            if (kind == EnglishLessonLine.Para && vi.Length == 0)
                throw new ValidationException("Đoạn văn phải có phần tiếng Việt để dịch.");

            // ⚠️ A note may be English and Vietnamese, or Vietnamese alone in lessons
            // pasted before the format changed, so the usual "every row needs English"
            // check is swapped for "at least one side has text" rather than dropped. An
            // empty note is an empty box on screen that nobody can tell apart from a
            // parse that quietly lost the text.
            if (kind == EnglishLessonLine.Note && en.Length == 0 && vi.Length == 0)
                throw new ValidationException("Khối giải thích phải có nội dung.");

            rows.Add(new EnglishLessonLine
            {
                UserId = user.Id,
                TopicId = topicId,
                Kind = kind,
                Speaker = speaker,
                En = en,
                Vi = vi,
                Position = position++,
            });
        }

        return rows;
    }

    // ---------- Kết quả sửa sai của phần luyện gõ ----------

    /// <summary>
    /// Upper bound on one save. A drill is a handful of sentences; anything near this is a
    /// client bug, and without a cap one request can write unbounded rows.
    /// </summary>
    private const int MaxAttemptsPerSave = 100;

    private static AttemptDto ToDto(EnglishAttempt r) =>
        new(r.Id, r.TopicId, r.TopicTitle, r.Vi, r.Reference, r.Answer,
            r.Fixed, r.Note, r.Ok, r.Score, r.CreatedAt);

    /// <summary>
    /// Corrections kept from the drill, newest first.
    /// </summary>
    /// <param name="wrongOnly">
    /// Keep only what the AI did not accept. That is the revision list proper — a sentence
    /// already judged right has nothing left to learn from.
    /// </param>
    public async Task<Paged<AttemptDto>> ListAttemptsAsync(
        int? limit, int? offset, string? q, Guid? topicId, bool wrongOnly,
        CancellationToken ct = default)
    {
        var take = Page.Limit(limit);
        var skip = Page.Offset(offset);

        var (total, rows) = await attempts.SearchAsync(q, topicId, wrongOnly, skip, take, ct);

        return new Paged<AttemptDto>(total, take, skip, rows.Select(ToDto).ToList());
    }

    /// <summary>
    /// Save a drill's corrections — the whole lesson's worth in one transaction.
    /// </summary>
    /// <remarks>
    /// <para>Rows missing a prompt, a sample sentence or an answer are dropped rather than
    /// refused: they carry nothing to revise from, and failing the call over one of them
    /// would throw away every good row beside it.</para>
    /// </remarks>
    public async Task<IReadOnlyList<AttemptDto>> SaveAttemptsAsync(
        SaveAttemptsRequest body, CancellationToken ct = default)
    {
        var wanted = (body.Items ?? [])
            .Where(it => it is not null)
            .Select(it => new
            {
                it.TopicId,
                Title = (it.TopicTitle ?? "").Trim(),
                Vi = (it.Vi ?? "").Trim(),
                Reference = (it.Reference ?? "").Trim(),
                Answer = (it.Answer ?? "").Trim(),
                Fixed = (it.Fixed ?? "").Trim(),
                Note = (it.Note ?? "").Trim(),
                it.Ok,
                it.Score,
            })
            .Where(it => it.Vi.Length > 0 && it.Reference.Length > 0 && it.Answer.Length > 0)
            .Take(MaxAttemptsPerSave)
            .ToList();

        if (wanted.Count == 0) throw new ValidationException("Chưa có câu nào để lưu.");

        // One lookup per distinct lesson, not one per sentence: a drill's rows all come
        // from the same lesson, so asking per row would be a round trip each.
        var titles = new Dictionary<Guid, string?>();
        foreach (var id in wanted.Select(w => w.TopicId).OfType<Guid>().Distinct())
            titles[id] = (await topics.FindAsync(id, ct))?.Title;

        var now = DateTimeOffset.UtcNow;
        var rows = new List<EnglishAttempt>(wanted.Count);

        foreach (var w in wanted)
        {
            // ⚠️ A lesson that is gone — or never belonged to this user — stores as null
            // instead of refusing the save. This is NOT the rule SetCategoryAsync uses, and
            // the difference is what the call is for: there the link IS the request, so a
            // bad id has to be reported. Here the correction is the point and the link is
            // context. Deleting a lesson on the PC while the phone still has it open is an
            // ordinary thing to do, and losing the correction over it would be absurd.
            var known = w.TopicId is { } id && titles.TryGetValue(id, out var t) && t is not null;

            rows.Add(new EnglishAttempt
            {
                UserId = user.Id,
                TopicId = known ? w.TopicId : null,

                // The server's own title wins while the lesson is still there; the client's
                // copy is only used once there is nothing left to read it from.
                TopicTitle = known ? titles[w.TopicId!.Value]! : w.Title,

                Vi = w.Vi,
                Reference = w.Reference,
                Answer = w.Answer,
                Fixed = w.Fixed,
                Note = w.Note,
                Ok = w.Ok,

                // Clamped rather than rejected: db/028 checks the range, and a client
                // sending 120 should not get a bare 500 out of the database.
                Score = Math.Clamp(w.Score, 0, 100),

                CreatedAt = now,
            });
        }

        attempts.AddRange(rows);
        await uow.SaveChangesAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    /// <returns><c>false</c> when no such row belongs to the current user.</returns>
    public async Task<bool> DeleteAttemptAsync(Guid id, CancellationToken ct = default)
    {
        var row = await attempts.FindAsync(id, ct);
        if (row is null) return false;

        attempts.Remove(row);
        await uow.SaveChangesAsync(ct);
        return true;
    }

    // ---------- Thống kê của tab Luyện thì ----------

    /// <summary>
    /// Upper bound on one batch. The client drains its outbox in chunks of this size, so
    /// the two match and no answer is ever quietly left out of a call that reported success.
    /// </summary>
    public const int MaxTenseAnswersPerSave = 500;

    private static TenseStatsDto Stats(IReadOnlyList<TenseAnswerTally> rows)
    {
        // Both lists come from the same rows. Right and wrong are separate columns rather
        // than "total and right": the review order sorts on how often a question has been
        // got WRONG, and a subtraction is one more place to get it the wrong way round.
        static IReadOnlyList<TenseTallyDto> By(
            IEnumerable<TenseAnswerTally> src, Func<TenseAnswerTally, string> key) =>
            src.GroupBy(key)
                .Select(g => new TenseTallyDto(
                    g.Key,
                    g.Where(r => r.Ok).Sum(r => r.Count),
                    g.Where(r => !r.Ok).Sum(r => r.Count)))
                .OrderBy(t => t.Id, StringComparer.Ordinal)
                .ToList();

        return new TenseStatsDto(
            By(rows, r => r.ItemId),
            By(rows, r => r.TenseId),
            rows.Sum(r => r.Count));
    }

    /// <summary>
    /// Right and wrong counts per question and per tense, for the current user.
    /// </summary>
    /// <remarks>
    /// Empty is a real answer: nothing has been practised yet. ⚠️ The client must not read
    /// a failed call as this — it keeps its own counts, and treating "could not ask" as
    /// "never practised" throws away the review order for the session.
    /// </remarks>
    /// <summary>
    /// ⚠️ <paramref name="part"/> rỗng thì rơi về <c>tense</c>, KHÔNG phải "tất cả các
    /// phần". Hai phần vẽ nội dung theo hai cách khác hẳn nên trộn lại là hiện ra SAI chứ
    /// không phải hiện ra dài, và mặc định này cũng là thứ giữ cho client cũ nhận đúng thứ
    /// nó vẫn nhận. Cùng chốt với <c>GET /topics</c> mặc định <c>kind = 'lesson'</c>.
    ///
    /// <para>⚠️ Một <c>part</c> lạ bị TỪ CHỐI chứ không lặng lẽ đổi về <c>tense</c>: đổi êm
    /// thì màn hình đọc ra "chưa luyện câu nào" trong khi dữ liệu vẫn nằm đó, và không có
    /// gì nói vì sao.</para>
    /// </summary>
    public async Task<TenseStatsDto> GetTenseStatsAsync(
        string? part = null, CancellationToken ct = default) =>
        Stats(await tenseAnswers.TalliesAsync(RequirePart(part), ct));

    /// <summary>Chuẩn hoá và kiểm một <c>part</c>; rỗng là <c>tense</c>, lạ là 400.</summary>
    private static string RequirePart(string? part)
    {
        var p = (part ?? "").Trim();
        if (p.Length == 0) return EnglishTenseAnswer.Tense;
        if (!EnglishTenseAnswer.Parts.Contains(p))
            throw new ValidationException($"Phần không hợp lệ: {p}");
        return p;
    }

    /// <summary>
    /// Store a batch of answers and give back the totals as they now stand.
    /// </summary>
    /// <remarks>
    /// <para>The totals ride along on purpose: one call both saves what piled up and brings
    /// the other device's practice back, the same bargain <c>PUT /api/notes/order</c>
    /// makes.</para>
    /// <para>⚠️ An id already stored is <b>not</b> an error. The link to this machine drops
    /// often enough that "the row was written and the reply was lost" will happen, and the
    /// client has to retry or lose the answer. Re-sending is how that is meant to work.</para>
    /// </remarks>
    public async Task<SaveTenseAnswersResult> SaveTenseAnswersAsync(
        SaveTenseAnswersRequest body, CancellationToken ct = default)
    {
        var sent = (body.Answers ?? [])
            .Where(a => a is not null)
            .Take(MaxTenseAnswersPerSave)
            .ToList();

        // Một mẻ chỉ thuộc MỘT phần. Trộn nhiều phần trong một lời gọi thì phần thống kê
        // trả về ở cuối không nói được về phần nào, mà chính con số đó là thứ client dùng
        // để gộp — nên nó phải là một câu trả lời dứt khoát.
        var part = RequirePart(body.Part);

        var usable = new List<SaveTenseAnswer>(sent.Count);
        var done = new List<Guid>(sent.Count);
        var dropped = 0;

        foreach (var a in sent)
        {
            var item = (a.ItemId ?? "").Trim();
            var tense = (a.TenseId ?? "").Trim();

            // ⚠️ An empty key is thrown out rather than stored. Every such answer would
            // collide on the primary key, so only the first would ever count — and nothing
            // would say so. Same for a row with no question: it can never be added up.
            if (a.Id == Guid.Empty || item.Length == 0 || tense.Length == 0)
            {
                dropped++;
                if (a.Id != Guid.Empty) done.Add(a.Id);
                continue;
            }

            usable.Add(a with { ItemId = item, TenseId = tense });
        }

        var ids = usable.Select(a => a.Id).Distinct().ToList();
        var here = (await tenseAnswers.ExistingIdsAsync(ids, ct)).ToHashSet();

        var now = DateTimeOffset.UtcNow;
        var fresh = new List<EnglishTenseAnswer>(usable.Count);
        var seen = new HashSet<Guid>();

        foreach (var a in usable)
        {
            done.Add(a.Id);

            // `seen` catches the same id twice inside ONE batch, which the database would
            // only notice as a failed insert of the whole call.
            if (here.Contains(a.Id) || !seen.Add(a.Id)) continue;

            fresh.Add(new EnglishTenseAnswer
            {
                UserId = user.Id,
                Id = a.Id,
                Part = part,
                ItemId = a.ItemId!,
                TenseId = a.TenseId!,
                Ok = a.Ok,

                // Normalised instead of refused, the way db/028 clamps a score: the mode
                // only tells apart the two difficulty levels in a later view, and a client
                // sending something else should not get a bare 500 off the check constraint.
                Mode = a.Mode == EnglishTenseAnswer.Type
                    ? EnglishTenseAnswer.Type
                    : EnglishTenseAnswer.Choose,

                // The learner's own clock, kept as sent. It differs from CreatedAt exactly
                // in the case this whole design is for: answered offline, delivered hours
                // later. Anything reading it over time has to allow for a wrong clock.
                AnsweredAt = a.AnsweredAt ?? now,
                CreatedAt = now,
            });
        }

        if (fresh.Count > 0)
        {
            tenseAnswers.AddRange(fresh);
            await uow.SaveChangesAsync(ct);
        }

        return new SaveTenseAnswersResult(
            done, fresh.Count, usable.Count - fresh.Count, dropped,
            await GetTenseStatsAsync(part, ct));
    }
    /// <summary>Nhiều nhất bấy nhiêu thẻ một lời gọi — cùng lý do với mẻ câu trả lời.</summary>
    public const int MaxSrsCardsPerSave = 500;

    public async Task<IReadOnlyList<SrsCardDto>> GetSrsCardsAsync(CancellationToken ct = default) =>
        (await srsCards.AllAsync(ct)).Select(Dto).ToList();

    /// <summary>
    /// Store a batch of reviewed cards and give back the whole set as it now stands.
    /// </summary>
    /// <remarks>
    /// <para>⚠️ A card already here is <b>not</b> an error, and neither is one whose stored
    /// review is newer. The link to this machine drops often enough that "the row was
    /// written and the reply was lost" will happen, so the client retries; re-sending is
    /// how that is meant to work.</para>
    /// <para>⚠️ The merge rule is <b>the later <c>ReviewedAt</c> wins</b>, which is right
    /// here and would be wrong in db/029. A schedule is a state: two devices that review
    /// the same card offline should end up on the later of the two schedules. Counters
    /// could not be merged that way, which is why that table keeps one row per answer
    /// instead.</para>
    /// </remarks>
    public async Task<SaveSrsCardsResult> SaveSrsCardsAsync(
        SaveSrsCardsRequest body, CancellationToken ct = default)
    {
        var sent = (body.Cards ?? [])
            .Where(c => c is not null)
            .Take(MaxSrsCardsPerSave)
            .ToList();

        var usable = new List<SaveSrsCard>(sent.Count);
        var done = new List<string>(sent.Count);
        var dropped = 0;

        foreach (var c in sent)
        {
            var id = (c.CardId ?? "").Trim();
            var front = (c.Front ?? "").Trim();

            // ⚠️ Một thẻ không có khoá, hoặc không có mặt trước, bị bỏ chứ không lưu. Khoá
            // rỗng thì mọi thẻ như vậy đụng nhau ở khoá chính nên chỉ cái đầu tiên tồn tại,
            // mà không có gì báo; còn một thẻ không có mặt nào thì tới hôm đến hạn không
            // hiện ra được cái gì. Cả hai vẫn vào `done` để client thôi gửi lại mãi.
            if (id.Length == 0 || front.Length == 0)
            {
                dropped++;
                if (id.Length > 0) done.Add(id);
                continue;
            }

            usable.Add(c with { CardId = id, Front = front });
        }

        // ⚠️ Trùng khoá TRONG một mẻ: giữ bản ôn SAU. Thêm cả hai là EF ném ở `SaveChanges`
        // và cả mẻ hỏng — mà client gộp hàng đợi theo thẻ nên chuyện này chỉ xảy ra khi một
        // bản client có lỗi; lúc đó bỏ cả mẻ là mất luôn những thẻ đúng đi cùng.
        var byId = new Dictionary<string, SaveSrsCard>(StringComparer.Ordinal);
        foreach (var c in usable)
            if (!byId.TryGetValue(c.CardId!, out var had) || c.ReviewedAt >= had.ReviewedAt)
                byId[c.CardId!] = c;

        var have = (await srsCards.ByIdsAsync(byId.Keys.ToList(), ct))
            .ToDictionary(x => x.CardId, StringComparer.Ordinal);

        var saved = 0;
        var stale = 0;
        var fresh = new List<EnglishSrsCard>();
        var now = DateTimeOffset.UtcNow;

        foreach (var c in byId.Values)
        {
            if (have.TryGetValue(c.CardId!, out var row))
            {
                // Bản đã lưu mới hơn thì giữ nguyên — nhưng vẫn báo `done`, nếu không client
                // gửi lại mãi một thứ sẽ không bao giờ được nhận.
                if (row.ReviewedAt > c.ReviewedAt)
                {
                    stale++;
                    done.Add(c.CardId!);
                    continue;
                }

                Apply(row, c, now);
                saved++;
                done.Add(c.CardId!);
                continue;
            }

            // ⚠️ Phải tự gán `UserId`: bộ lọc toàn cục chỉ lo phần ĐỌC, dòng thêm mới thì
            // không ai điền hộ — thiếu nó là Guid.Empty và dòng đó không bao giờ đọc lại
            // được, trong khi lời gọi vẫn báo thành công.
            var added = new EnglishSrsCard { UserId = user.Id, CardId = c.CardId! };
            Apply(added, c, now);
            fresh.Add(added);
            saved++;
            done.Add(c.CardId!);
        }

        if (fresh.Count > 0) srsCards.AddRange(fresh);
        await uow.SaveChangesAsync(ct);

        return new SaveSrsCardsResult(done, saved, dropped, stale, await GetSrsCardsAsync(ct));
    }

    /// <summary>
    /// Bỏ hẳn một thẻ.
    /// </summary>
    /// <remarks>
    /// ⚠️ Thẻ không có thì <b>không phải lỗi</b>. Người học bấm "Bỏ thẻ" trên hai máy, hay
    /// bấm lại sau một lần phản hồi mất trên đường về — cả hai đều là chuyện sẽ xảy ra, và
    /// ở cả hai thì kết quả mong muốn đã đạt rồi. Trả 404 chỉ làm màn hình báo một lỗi
    /// không ai sửa được.
    /// </remarks>
    public async Task DeleteSrsCardAsync(string cardId, CancellationToken ct = default)
    {
        var id = (cardId ?? "").Trim();
        if (id.Length == 0) return;

        var row = await srsCards.ByIdAsync(id, ct);
        if (row is null) return;

        srsCards.Remove(row);
        await uow.SaveChangesAsync(ct);
    }

    private static void Apply(EnglishSrsCard row, SaveSrsCard c, DateTimeOffset now)
    {
        row.Front = (c.Front ?? "").Trim();
        row.Back = (c.Back ?? "").Trim();
        row.TopicTitle = (c.TopicTitle ?? "").Trim();
        row.Due = c.Due;
        // ⚠️ Chặn ở hai đầu thay vì từ chối: mấy con số này do client tính, và một bản
        // client có lỗi thì CHECK của database sẽ ném — làm hỏng cả mẻ vì một thẻ. Chặn
        // lại thì lịch của thẻ đó hơi lệch, còn mọi thẻ khác vẫn lưu được.
        row.IntervalDays = Math.Max(0, c.IntervalDays);
        row.Ease = Math.Clamp(c.Ease, EnglishSrsCard.MinEase, EnglishSrsCard.MaxEase);
        row.Reps = Math.Max(0, c.Reps);
        row.Lapses = Math.Max(0, c.Lapses);
        row.ReviewedAt = c.ReviewedAt;
        row.UpdatedAt = now;
    }

    private static SrsCardDto Dto(EnglishSrsCard x) => new(
        x.CardId, x.Front, x.Back, x.TopicTitle, x.Due,
        x.IntervalDays, x.Ease, x.Reps, x.Lapses, x.ReviewedAt);

}
