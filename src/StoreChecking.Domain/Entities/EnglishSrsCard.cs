using StoreChecking.Domain.Abstractions;

namespace StoreChecking.Domain.Entities;

/// <summary>
/// One spaced-repetition card and its schedule.
/// <para>⚠️ This is the first table in the English area that keeps a <i>schedule</i>
/// rather than a <i>log</i>. db/029 stores one row per answer because two counters cannot
/// be merged; here the thing to know is "when does this card come back", which is one
/// current state per card. Two devices that review the same card offline merge correctly
/// by taking the later <see cref="ReviewedAt"/> — a schedule is a state, not a tally.</para>
/// <para>See db/032.</para>
/// </summary>
public class EnglishSrsCard : IOwnedByUser
{
    public Guid UserId { get; set; }

    /// <summary>
    /// The card's identity: its normalised front text, computed by the client.
    /// <para>⚠️ Not the lesson line's id. <c>PUT /topics/{id}</c> replaces every line, so a
    /// stored line id is only luck — re-pasting a lesson would reset every card to day
    /// one. Keying on content survives editing, re-pasting and renaming.</para>
    /// </summary>
    public string CardId { get; set; } = "";

    /// <summary>
    /// Snapshot of the card's two sides, denormalised on purpose for the same reason
    /// db/028 copies the lesson title: a card whose source line has been deleted still has
    /// something to show when it falls due.
    /// </summary>
    public string Front { get; set; } = "";

    public string Back { get; set; } = "";

    /// <summary>Which lesson it came from, for display only. Empty once that lesson is gone.</summary>
    public string TopicTitle { get; set; } = "";

    public DateTimeOffset Due { get; set; }

    public int IntervalDays { get; set; }

    /// <summary>
    /// SM-2 ease factor × 1000, stored as an integer.
    /// <para>⚠️ Floating point would let two devices accumulate rounding differently, so
    /// the same sequence of answers would produce two slightly different schedules — never
    /// wrong enough to notice, just wrong enough to be unexplainable.</para>
    /// </summary>
    public int Ease { get; set; } = DefaultEase;

    public int Reps { get; set; }

    public int Lapses { get; set; }

    /// <summary>
    /// When the learner pressed a button, by their own clock. This is what decides a merge
    /// when two devices send the same card: the later review wins.
    /// </summary>
    public DateTimeOffset ReviewedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public const int DefaultEase = 2500;

    public const int MinEase = 1300;

    public const int MaxEase = 3000;
}
