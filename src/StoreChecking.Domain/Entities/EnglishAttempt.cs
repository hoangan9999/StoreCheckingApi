using StoreChecking.Domain.Abstractions;

namespace StoreChecking.Domain.Entities;

/// <summary>
/// One sentence the learner typed, together with the correction that came back.
/// <para>Written when a drill is graded by AI, kept so there is something to revise from.
/// Without it a grading session ends and leaves nothing behind — no way to see what keeps
/// going wrong.</para>
/// <para>⚠️ A <b>snapshot</b>, not a reference into the lesson. It deliberately does not
/// point at an <see cref="EnglishLessonLine"/>: the drill numbers its sentences by index
/// rather than by line id (an old translation topic splits out of a single <c>para</c>
/// line, so every sentence in it shares one id), and saving an edited lesson replaces
/// every line wholesale, which would leave a stored line id pointing wherever luck put
/// it. A snapshot survives editing, deleting and re-pasting the lesson.</para>
/// </summary>
public class EnglishAttempt : IOwnedByUser
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>
    /// The lesson it came from, or <c>null</c> once that lesson has been deleted
    /// (<c>on delete set null</c> in db/028 — deleting a lesson must not delete the
    /// record of what went wrong in it).
    /// </summary>
    public Guid? TopicId { get; set; }

    /// <summary>
    /// The lesson's title as it read at the time, copied on purpose.
    /// <para>It is what lets a revision row still say where the sentence came from after
    /// the lesson is gone and <see cref="TopicId"/> is null. Renaming the lesson leaves
    /// old rows reading the old name, which is correct: the row records the circumstances
    /// of the attempt, not the lesson's present state.</para>
    /// </summary>
    public string TopicTitle { get; set; } = "";

    /// <summary>The prompt — the Vietnamese sentence.</summary>
    public string Vi { get; set; } = "";

    /// <summary>The lesson's own English for it. One way of saying it, not the only one.</summary>
    public string Reference { get; set; } = "";

    /// <summary>What the learner typed.</summary>
    public string Answer { get; set; } = "";

    /// <summary>
    /// Their own sentence with its mistakes fixed — their wording kept, not replaced by
    /// <see cref="Reference"/>. That distinction is the whole value of the row.
    /// </summary>
    public string Fixed { get; set; } = "";

    /// <summary>What was wrong and why, in Vietnamese. Empty when nothing was.</summary>
    public string Note { get; set; } = "";

    /// <summary>Whether it got the meaning across, however differently worded.</summary>
    public bool Ok { get; set; }

    /// <summary>
    /// 0-100 on content and grammar, as judged by the AI.
    /// <para>⚠️ Not the local "how similar to the sample" percentage, which is deliberately
    /// not stored: measured on real sentences, a correct but differently worded answer
    /// scores 50% while a genuine word-order error scores 60%, so the number misleads in a
    /// revision list — and it can be recomputed from <see cref="Reference"/> and
    /// <see cref="Answer"/> at any time anyway.</para>
    /// </summary>
    public int Score { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
