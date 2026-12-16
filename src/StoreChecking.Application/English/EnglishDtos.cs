using System.Text.Json;

namespace StoreChecking.Application.English;

/// <summary>A saved vocabulary word as returned to the client.</summary>
public record EnglishWordDto(Guid Id, string Word, JsonElement Data, DateTimeOffset CreatedAt);

/// <summary>Save a word together with the AI result generated for it.</summary>
public record SaveEnglishWordRequest(string Word, JsonElement Data);

/// <summary>A sentence kept from speaking practice, as returned to the client.</summary>
public record SavedSentenceDto(
    Guid Id, string Text, string Note, string Context, DateTimeOffset CreatedAt);

/// <summary>
/// Keep one sentence from a speaking session.
/// <para><c>Context</c> is the line before it in the conversation — the question an answer
/// answers. Reviewing a saved answer without it is guesswork.</para>
/// </summary>
public record SaveSentenceRequest(string Text, string? Note, string? Context);

// ---------- Bài học theo chủ đề ----------

/// <summary>One row of a lesson, as sent and returned.</summary>
/// <param name="Kind"><c>line</c> for a conversation line, <c>phrase</c> for the phrase table.</param>
/// <param name="Speaker"><c>teacher</c> or <c>you</c>; empty on a phrase.</param>
public record LessonLineDto(Guid Id, string Kind, string Speaker, string En, string Vi);

/// <summary>One row being written. No id: the whole lesson is replaced in one go.</summary>
public record SaveLessonLine(string Kind, string? Speaker, string En, string? Vi);

/// <summary>A topic in the list — without its lines, which the list never shows.</summary>
/// <param name="CategoryId">
/// Which category it is filed under, or <c>null</c> for "chưa phân loại".
/// <para>The id, not the name: the client already holds the category list, and sending
/// the text would be a second copy of it that goes stale the moment one is renamed.</para>
/// </param>
public record TopicSummaryDto(
    Guid Id, string Title, string Kind, int LineCount, int PhraseCount, bool Studying,
    Guid? CategoryId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>A topic opened: its title and every row of it, in order.</summary>
public record TopicDto(
    Guid Id, string Title, string Kind, IReadOnlyList<LessonLineDto> Lines,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>One topic being created or replaced.</summary>
public record SaveTopicRequest(string Title, IReadOnlyList<SaveLessonLine>? Lines);

/// <summary>
/// Import whole lessons at once.
/// <para>A list because one paste normally carries several topics — the source is a whole
/// conversation, not a single lesson. One call so a paste either lands complete or does
/// not land at all.</para>
/// </summary>
/// <param name="Kind">
/// Which list these belong to — <c>lesson</c> (default) or <c>translate</c>. One per
/// request, not one per topic: a single paste, or a single round of AI generation, is
/// always all of one kind.
/// </param>
public record ImportTopicsRequest(IReadOnlyList<SaveTopicRequest>? Topics, string? Kind = null);

/// <summary>
/// Tick or untick "đang học dang dở" on one topic.
/// <para>Its own tiny endpoint rather than a field on <see cref="SaveTopicRequest"/>:
/// ticking a box must not need the lesson's whole contents in hand, and saving an edited
/// lesson must not be able to clear the mark by leaving the field out.</para>
/// </summary>
public record SetStudyingRequest(bool Studying);

/// <summary>One label topics can be filed under.</summary>
public record CategoryDto(Guid Id, string Name, DateTimeOffset CreatedAt);

/// <summary>A category being created, or renamed.</summary>
public record SaveCategoryRequest(string? Name);

/// <summary>
/// File one topic under a category, or take it out of every category.
/// <para><c>null</c> means "chưa phân loại" and is a normal value, not a missing one —
/// which is why this is its own endpoint rather than a field on
/// <see cref="SaveTopicRequest"/>: there, leaving it out and clearing it would look
/// identical, and every save of an edited lesson would quietly unfile it.</para>
/// </summary>
public record SetTopicCategoryRequest(Guid? CategoryId);

// ---------- Kết quả sửa sai của phần luyện gõ ----------

/// <summary>One graded sentence as the revision list shows it.</summary>
/// <param name="TopicId"><c>null</c> once the lesson it came from has been deleted.</param>
/// <param name="TopicTitle">
/// The lesson's title as it read when the attempt was made — kept on the row itself so a
/// deleted lesson still leaves its name behind.
/// </param>
public record AttemptDto(
    Guid Id, Guid? TopicId, string TopicTitle, string Vi, string Reference, string Answer,
    string Fixed, string Note, bool Ok, int Score, DateTimeOffset CreatedAt);

/// <summary>
/// One graded sentence being saved.
/// <para>No line id: see <see cref="StoreChecking.Domain.Entities.EnglishAttempt"/> for
/// why a row is a snapshot rather than a pointer into the lesson.</para>
/// </summary>
public record SaveAttempt(
    Guid? TopicId, string? TopicTitle, string Vi, string Reference, string Answer,
    string? Fixed, string? Note, bool Ok, int Score);

/// <summary>
/// Save a whole drill's worth of corrections at once.
/// <para>A list because one press of "chấm bằng AI" grades the entire lesson, and writing
/// them one call at a time over a laptop link that drops (see the Tailscale notes in the
/// app's CLAUDE.md) is how half a session ends up saved.</para>
/// </summary>
public record SaveAttemptsRequest(IReadOnlyList<SaveAttempt>? Items);

// ---------- Thống kê của tab Luyện thì ----------

/// <summary>Right and wrong counts for one question, or for one tense.</summary>
/// <param name="Id">The question's id in the bank, or the tense's id.</param>
public record TenseTallyDto(string Id, int Right, int Wrong);

/// <summary>
/// Everything the drill needs to put its questions back in review order.
/// <para>Both lists come out of one grouped query. Per-tense totals are not derivable from
/// the per-question ones on the client once the bank has been renumbered, which is exactly
/// why <c>tense_id</c> sits on the row.</para>
/// </summary>
public record TenseStatsDto(
    IReadOnlyList<TenseTallyDto> Items, IReadOnlyList<TenseTallyDto> Tenses, int Total);

/// <summary>
/// One answer being stored.
/// </summary>
/// <param name="Id">
/// Chosen by the client. Sending the same id twice stores one row, which is what makes a
/// retry after a lost reply safe.
/// </param>
/// <param name="AnsweredAt">
/// The learner's own clock. Absent means "now" — the answer reached here straight away.
/// </param>
public record SaveTenseAnswer(
    Guid Id, string? ItemId, string? TenseId, bool Ok, string? Mode, DateTimeOffset? AnsweredAt);


/// <summary>A batch of answers — usually what piled up while the laptop was asleep.</summary>
public record SaveTenseAnswersRequest(IReadOnlyList<SaveTenseAnswer>? Answers, string? Part = null);

/// <summary>
/// What became of a batch, and the totals as they now stand.
/// </summary>
/// <param name="Done">
/// The ids the client may now forget. Includes the ones already stored and the ones thrown
/// out as unusable — a row that can never be stored must leave the outbox too, or it is
/// retried for ever.
/// </param>
/// <param name="Saved">Newly stored rows.</param>
/// <param name="Already">Rows that were already here — a retry, not an error.</param>
/// <param name="Dropped">
/// Rows thrown out for having no question id, no tense id or no key. Counted rather than
/// passed over in silence: a client bug shows up here instead of as totals that drift.
/// </param>
public record SaveTenseAnswersResult(
    IReadOnlyList<Guid> Done, int Saved, int Already, int Dropped, TenseStatsDto Stats);

/// <summary>One card as the client sees it.</summary>
public record SrsCardDto(
    string CardId,
    string Front,
    string Back,
    string TopicTitle,
    DateTimeOffset Due,
    int IntervalDays,
    int Ease,
    int Reps,
    int Lapses,
    DateTimeOffset ReviewedAt);

/// <summary>
/// One card the client has scheduled, on its way up.
/// <para>⚠️ The client computes the next schedule, not the server. The whole algorithm has
/// to run offline anyway — the laptop sleeps, and a review session that stops working when
/// it does is a review session nobody finishes. Two copies of SM-2 would be two places to
/// drift, so there is one, and it is the client's.</para>
/// </summary>
public record SaveSrsCard(
    string? CardId,
    string? Front,
    string? Back,
    string? TopicTitle,
    DateTimeOffset Due,
    int IntervalDays,
    int Ease,
    int Reps,
    int Lapses,
    DateTimeOffset ReviewedAt);

public record SaveSrsCardsRequest(IReadOnlyList<SaveSrsCard>? Cards);

/// <summary>
/// What a save did, plus every card as it now stands.
/// <para>The full set rides along for the same reason the tense totals do: one call both
/// stores what piled up and brings the other device's reviews back.</para>
/// </summary>
public record SaveSrsCardsResult(
    IReadOnlyList<string> Done,
    int Saved,
    int Dropped,
    int Stale,
    IReadOnlyList<SrsCardDto> Cards);

public record DeleteSrsCardRequest(string? CardId);
