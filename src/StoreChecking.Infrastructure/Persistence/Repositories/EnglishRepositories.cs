using Microsoft.EntityFrameworkCore;
using StoreChecking.Application.Abstractions;
using StoreChecking.Domain.Entities;

namespace StoreChecking.Infrastructure.Persistence.Repositories;

public sealed class EnglishWordRepository(AppDbContext db) : IEnglishWordRepository
{
    public Task<int> CountAsync(CancellationToken ct = default) => db.EnglishWords.CountAsync(ct);

    // Ordering falls back to Id on purpose. created_at alone is not unique — rows written
    // in one transaction share it exactly, because now() is transaction time — and ties
    // make the order undefined between queries, so page 2 repeats rows from page 1.
    public async Task<IReadOnlyList<EnglishWord>> ListAsync(int skip, int take, CancellationToken ct = default) =>
        await db.EnglishWords
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(ct);

    public Task<EnglishWord?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.EnglishWords.FirstOrDefaultAsync(x => x.Id == id, ct);

    public void Add(EnglishWord row) => db.EnglishWords.Add(row);
    public void Remove(EnglishWord row) => db.EnglishWords.Remove(row);
}

public sealed class SavedSentenceRepository(AppDbContext db) : ISavedSentenceRepository
{
    public async Task<(int Total, IReadOnlyList<SavedSentence> Items)> SearchAsync(
        string? query, int skip, int take, CancellationToken ct = default)
    {
        var rows = db.SavedSentences.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var needle = query.Trim();
            // ILike, not Contains: the search has to ignore case, and it looks in the note
            // as well as the sentence itself.
            rows = rows.Where(x => EF.Functions.ILike(x.Text, $"%{needle}%")
                                || EF.Functions.ILike(x.Note, $"%{needle}%"));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(ct);

        return (total, page);
    }

    public Task<SavedSentence?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.SavedSentences.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<SavedSentence?> FindByTextAsync(string text, CancellationToken ct = default) =>
        db.SavedSentences.FirstOrDefaultAsync(x => x.Text == text, ct);

    public void Add(SavedSentence row) => db.SavedSentences.Add(row);
    public void Remove(SavedSentence row) => db.SavedSentences.Remove(row);
}

public sealed class EnglishCategoryRepository(AppDbContext db) : IEnglishCategoryRepository
{
    // Oldest first: the list is a handful of rows the user made themselves, and a stable
    // order means the dropdown does not reshuffle under the finger every time one is added.
    public async Task<IReadOnlyList<EnglishCategory>> ListAsync(CancellationToken ct = default) =>
        await db.EnglishCategories.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);

    public Task<EnglishCategory?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.EnglishCategories.FirstOrDefaultAsync(x => x.Id == id, ct);

    // Matches the unique index in db/025 — lower(btrim(name)) — so the check here and the
    // one the database enforces cannot disagree about what counts as the same name.
    public Task<EnglishCategory?> FindByNameAsync(
        string name, Guid? except = null, CancellationToken ct = default)
    {
        var key = name.Trim().ToLowerInvariant();
        return db.EnglishCategories.FirstOrDefaultAsync(
            x => x.Name.Trim().ToLower() == key && (except == null || x.Id != except), ct);
    }

    public void Add(EnglishCategory row) => db.EnglishCategories.Add(row);
    public void Remove(EnglishCategory row) => db.EnglishCategories.Remove(row);
}

public sealed class EnglishTopicRepository(AppDbContext db) : IEnglishTopicRepository
{
    // Position first, then newest: a topic nobody has reordered keeps position 0 alongside
    // its siblings, and the date is what separates them.
    public async Task<IReadOnlyList<EnglishTopic>> ListAsync(CancellationToken ct = default) =>
        await db.EnglishTopics
            .OrderBy(x => x.Position)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

    public Task<EnglishTopic?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.EnglishTopics.FirstOrDefaultAsync(x => x.Id == id, ct);

    // FirstOrDefault trên danh sách đã sắp, không phải Min: chưa có chủ đề nào thì câu
    // này trả null gọn gàng, khỏi phụ thuộc vào chuyện Min xử lý tập rỗng ra sao.
    public async Task<int?> MinPositionAsync(CancellationToken ct = default) =>
        await db.EnglishTopics
            .OrderBy(x => x.Position)
            .Select(x => (int?)x.Position)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<EnglishLessonLine>> LinesAsync(
        Guid topicId, CancellationToken ct = default) =>
        await db.EnglishLessonLines
            .Where(x => x.TopicId == topicId)
            .OrderBy(x => x.Position)
            .ToListAsync(ct);

    // One grouped query for every topic at once. Asking per topic would be one round trip
    // per row of the list screen, which is the shape that quietly gets slower every month.
    public async Task<IReadOnlyDictionary<Guid, (int Lines, int Phrases)>> CountsAsync(
        CancellationToken ct = default)
    {
        var rows = await db.EnglishLessonLines
            .GroupBy(x => new { x.TopicId, x.Kind })
            .Select(g => new { g.Key.TopicId, g.Key.Kind, Count = g.Count() })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.TopicId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Lines: g.Where(r => r.Kind == EnglishLessonLine.Line).Sum(r => r.Count),
                    Phrases: g.Where(r => r.Kind == EnglishLessonLine.Phrase).Sum(r => r.Count)));
    }

    public void Add(EnglishTopic row) => db.EnglishTopics.Add(row);
    public void Remove(EnglishTopic row) => db.EnglishTopics.Remove(row);
    public void AddLines(IEnumerable<EnglishLessonLine> rows) => db.EnglishLessonLines.AddRange(rows);
    public void RemoveLines(IEnumerable<EnglishLessonLine> rows) => db.EnglishLessonLines.RemoveRange(rows);
}

public sealed class EnglishAttemptRepository(AppDbContext db) : IEnglishAttemptRepository
{
    public async Task<(int Total, IReadOnlyList<EnglishAttempt> Items)> SearchAsync(
        string? query, Guid? topicId, bool wrongOnly, int skip, int take,
        CancellationToken ct = default)
    {
        var rows = db.EnglishAttempts.AsQueryable();

        if (topicId is { } t) rows = rows.Where(x => x.TopicId == t);
        if (wrongOnly) rows = rows.Where(x => !x.Ok);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var needle = query.Trim();
            // ILike, not Contains: the search must ignore case. It covers the prompt, what
            // was typed and the note — a learner looking for "thì quá khứ" is searching the
            // explanation, not the English.
            rows = rows.Where(x => EF.Functions.ILike(x.Vi, $"%{needle}%")
                                || EF.Functions.ILike(x.Answer, $"%{needle}%")
                                || EF.Functions.ILike(x.Note, $"%{needle}%"));
        }

        var total = await rows.CountAsync(ct);

        // Id breaks the tie, as everywhere else here: now() is transaction time, so every
        // row of one grading run carries the same created_at to the microsecond, and ties
        // leave the order undefined between queries — page 2 then repeats page 1.
        var page = await rows
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(skip).Take(take)
            .ToListAsync(ct);

        return (total, page);
    }

    public Task<EnglishAttempt?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.EnglishAttempts.FirstOrDefaultAsync(x => x.Id == id, ct);

    public void Add(EnglishAttempt row) => db.EnglishAttempts.Add(row);
    public void AddRange(IEnumerable<EnglishAttempt> rows) => db.EnglishAttempts.AddRange(rows);
    public void Remove(EnglishAttempt row) => db.EnglishAttempts.Remove(row);
}

public sealed class EnglishTenseAnswerRepository(AppDbContext db) : IEnglishTenseAnswerRepository
{
    // ⚠️ Lọc theo `part` TRƯỚC khi gộp. Gộp hết rồi mới lọc thì một mã câu trùng nhau
    // giữa hai phần (ví dụ 'w-ready' có ở Part 2, và một mã khung nào đó ở Part 6) sẽ cộng
    // chung vào một dòng — con số vẫn ra, chỉ là sai, và không có gì báo.
    public async Task<IReadOnlyList<TenseAnswerTally>> TalliesAsync(
        string part, CancellationToken ct = default) =>
        await db.EnglishTenseAnswers
            .Where(x => x.Part == part)
            .GroupBy(x => new { x.ItemId, x.TenseId, x.Ok })
            .Select(g => new TenseAnswerTally(g.Key.ItemId, g.Key.TenseId, g.Key.Ok, g.Count()))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> ExistingIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return [];

        // Only the keys come back, not the rows: this runs on every save and the answer
        // needed is just which ones are already here.
        return await db.EnglishTenseAnswers
            .Where(x => ids.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync(ct);
    }

    public void AddRange(IEnumerable<EnglishTenseAnswer> rows) =>
        db.EnglishTenseAnswers.AddRange(rows);
}

public sealed class EnglishSrsCardRepository(AppDbContext db) : IEnglishSrsCardRepository
{
    public async Task<IReadOnlyList<EnglishSrsCard>> AllAsync(CancellationToken ct = default) =>
        await db.EnglishSrsCards.OrderBy(x => x.Due).ToListAsync(ct);

    public async Task<IReadOnlyList<EnglishSrsCard>> ByIdsAsync(
        IReadOnlyCollection<string> cardIds, CancellationToken ct = default)
    {
        if (cardIds.Count == 0) return [];

        return await db.EnglishSrsCards
            .Where(x => cardIds.Contains(x.CardId))
            .ToListAsync(ct);
    }

    public async Task<EnglishSrsCard?> ByIdAsync(string cardId, CancellationToken ct = default) =>
        await db.EnglishSrsCards.FirstOrDefaultAsync(x => x.CardId == cardId, ct);

    public void AddRange(IEnumerable<EnglishSrsCard> rows) => db.EnglishSrsCards.AddRange(rows);

    public void Remove(EnglishSrsCard row) => db.EnglishSrsCards.Remove(row);
}
