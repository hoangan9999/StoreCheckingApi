using StoreChecking.Domain.Entities;

namespace StoreChecking.Application.Abstractions;

/// <summary>
/// Saved vocabulary.
/// <para>Listing returns whole entities rather than a projection. That is deliberate: the
/// <c>jsonb</c> column maps to <see cref="System.Text.Json.JsonDocument"/>, and touching
/// its <c>RootElement</c> inside a LINQ projection makes EF fail while building the query
/// — "No coercion operator is defined between types 'JsonDocument' and 'JsonElement?'".
/// That bug answered a bare 500 for the entire life of GET /words. Materialising the rows
/// first and mapping in memory removes the whole class of mistake.</para>
/// </summary>
public interface IEnglishWordRepository
{
    Task<int> CountAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EnglishWord>> ListAsync(int skip, int take, CancellationToken ct = default);
    Task<EnglishWord?> FindAsync(Guid id, CancellationToken ct = default);
    void Add(EnglishWord row);
    void Remove(EnglishWord row);
}

/// <summary>Sentences kept from speaking practice.</summary>
public interface ISavedSentenceRepository
{
    /// <summary>
    /// One round trip for the count and one for the page, both under the same search.
    /// Returned together because the client needs the total to render paging.
    /// </summary>
    Task<(int Total, IReadOnlyList<SavedSentence> Items)> SearchAsync(
        string? query, int skip, int take, CancellationToken ct = default);

    Task<SavedSentence?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Exact-text lookup used to make saving the same sentence twice a no-op.</summary>
    Task<SavedSentence?> FindByTextAsync(string text, CancellationToken ct = default);

    void Add(SavedSentence row);
    void Remove(SavedSentence row);
}

/// <summary>
/// The labels topics are filed under.
/// <para>Looking one up is always by id. The one lookup by text, <see cref="FindByNameAsync"/>,
/// exists solely to stop a second "Công việc" being created and is called nowhere else —
/// see db/025 for why that limit matters.</para>
/// </summary>
public interface IEnglishCategoryRepository
{
    Task<IReadOnlyList<EnglishCategory>> ListAsync(CancellationToken ct = default);
    Task<EnglishCategory?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// A category of the current user whose name matches, ignoring case and surrounding
    /// spaces. Only for refusing a duplicate at creation time.
    /// </summary>
    /// <param name="except">A category to skip — the one being renamed.</param>
    Task<EnglishCategory?> FindByNameAsync(string name, Guid? except = null, CancellationToken ct = default);

    void Add(EnglishCategory row);
    void Remove(EnglishCategory row);
}

/// <summary>
/// Lessons kept by topic.
/// <para>A topic and its lines always move together — read together, replaced together,
/// deleted together — so one repository owns both rather than two that must be kept in
/// step by whoever remembers to.</para>
/// </summary>
public interface IEnglishTopicRepository
{
    /// <summary>Topics in the user's own order, without their lines.</summary>
    Task<IReadOnlyList<EnglishTopic>> ListAsync(CancellationToken ct = default);

    Task<EnglishTopic?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// The smallest position in use, so a new topic can sit above it.
    /// <para><c>null</c> when there are no topics yet.</para>
    /// </summary>
    Task<int?> MinPositionAsync(CancellationToken ct = default);

    /// <summary>Lines of one topic, in order.</summary>
    Task<IReadOnlyList<EnglishLessonLine>> LinesAsync(Guid topicId, CancellationToken ct = default);

    /// <summary>
    /// How many lines each topic has, split by kind — what the list screen shows without
    /// having to load every line of every lesson.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, (int Lines, int Phrases)>> CountsAsync(CancellationToken ct = default);

    void Add(EnglishTopic row);
    void Remove(EnglishTopic row);
    void AddLines(IEnumerable<EnglishLessonLine> rows);
    void RemoveLines(IEnumerable<EnglishLessonLine> rows);
}

/// <summary>
/// Corrections kept from the typing drill.
/// <para>Append-only. Nothing looks a row up in order to replace it: re-saving the same
/// sentence after a second try is a new row on purpose, because seeing the earlier wrong
/// version beside the fixed one is the point.</para>
/// </summary>
public interface IEnglishAttemptRepository
{
    /// <summary>
    /// One page of corrections, newest first, with the total under the same filter so the
    /// client can render paging without a second guess at it.
    /// </summary>
    /// <param name="query">Looks in the prompt, the typed answer and the note.</param>
    /// <param name="topicId">Only one lesson's corrections, when given.</param>
    /// <param name="wrongOnly">Drop the ones the AI accepted — what is left is the revision list.</param>
    Task<(int Total, IReadOnlyList<EnglishAttempt> Items)> SearchAsync(
        string? query, Guid? topicId, bool wrongOnly, int skip, int take,
        CancellationToken ct = default);

    Task<EnglishAttempt?> FindAsync(Guid id, CancellationToken ct = default);

    void Add(EnglishAttempt row);
    void AddRange(IEnumerable<EnglishAttempt> rows);
    void Remove(EnglishAttempt row);
}

/// <summary>
/// Every answer given in the tense drill.
/// <para>Append-only, and read only in aggregate: nothing needs an individual row back.
/// The key is chosen by the client, which is what makes re-sending a batch harmless — see
/// <see cref="EnglishTenseAnswer"/>.</para>
/// </summary>
public interface IEnglishTenseAnswerRepository
{
    /// <summary>
    /// Right and wrong counts grouped by question and tense, in ONE round trip.
    /// <para>Grouped in the database rather than by reading the rows: this grows by a row
    /// per answer forever, so a version that materialises them is fine for a week and then
    /// quietly is not. The result is bounded by the size of the bank, not by how much the
    /// learner has practised.</para>
    /// <para>Returned ungrouped on purpose — per-question and per-tense totals both come
    /// out of these same rows, so asking twice would be a second query for nothing.</para>
    /// </summary>
    Task<IReadOnlyList<TenseAnswerTally>> TalliesAsync(string part, CancellationToken ct = default);

    /// <summary>
    /// Which of <paramref name="ids"/> this user has already stored.
    /// <para>The anti-double-count check. The client retries a batch whose reply went
    /// missing, so a save has to be able to tell apart "new answer" from "same answer
    /// again".</para>
    /// </summary>
    Task<IReadOnlyList<Guid>> ExistingIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    void AddRange(IEnumerable<EnglishTenseAnswer> rows);
}

/// <summary>One question, one verdict, and how many times it came out that way.</summary>
public record TenseAnswerTally(string ItemId, string TenseId, bool Ok, int Count);

/// <summary>
/// The spaced-repetition schedule: one row per card per learner.
/// <para>⚠️ Read and written whole, not appended to — unlike
/// <see cref="IEnglishTenseAnswerRepository"/>. A schedule is a state, so the merge rule
/// is "the later review wins", and that only works if the current row can be fetched and
/// replaced. See db/032.</para>
/// </summary>
public interface IEnglishSrsCardRepository
{
    /// <summary>Every card this learner has, newest due date last.</summary>
    Task<IReadOnlyList<EnglishSrsCard>> AllAsync(CancellationToken ct = default);

    /// <summary>The rows among <paramref name="cardIds"/> that already exist.</summary>
    Task<IReadOnlyList<EnglishSrsCard>> ByIdsAsync(
        IReadOnlyCollection<string> cardIds, CancellationToken ct = default);

    /// <summary>One card by its id, or null.</summary>
    Task<EnglishSrsCard?> ByIdAsync(string cardId, CancellationToken ct = default);

    void AddRange(IEnumerable<EnglishSrsCard> rows);

    void Remove(EnglishSrsCard row);
}
