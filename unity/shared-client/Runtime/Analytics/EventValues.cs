#nullable enable
using System;
using System.Globalization;
using PuzzleCore;

namespace SharedClient.Analytics
{
    /// <summary>Whether a level is played with its clues (Sort's seals, Covered Lot's covers) or plain: the schema's set. Closed set.</summary>
    public enum LevelSet
    {
        Clue,
        Plain,
    }

    /// <summary>
    /// How an attempt ended: the schema's ended_by, which also gives its result. Won is a win; NoLegalMove and SlotsFull
    /// are fails, ended at the fail that no rescue followed; Retry (a restart during play), Concede and Quit (leaving the
    /// level or the app) abandon the attempt. Closed set.
    /// </summary>
    public enum EndedBy
    {
        Won,
        NoLegalMove,
        SlotsFull,
        Retry,
        Concede,
        Quit,
    }

    /// <summary>The fail survey's answers to "Whose fault was it?" (Q98): the schema's self_blame answer. Closed set.</summary>
    public enum SelfBlameAnswer
    {
        MyMistake,
        Unfair,
        DidntKnow,
    }

    /// <summary>
    /// Where gold came from or went: the schema's gold_change source. Win, Daily, Purchase and TestGrant add gold; Spare,
    /// Rewind and Skin, a skin got in the shop, spend it, so the change's sign follows from its source. Closed set.
    /// </summary>
    public enum GoldSource
    {
        Win,
        Daily,
        Spare,
        Rewind,
        Purchase,
        TestGrant,
        Skin,
    }

    /// <summary>What a rewarded ad granted: the spare or a rewind, to the attempt it was watched in, or a life, which belongs to no attempt. Closed set.</summary>
    public enum AdGrant
    {
        Spare,
        Rewind,
        Life,
    }

    /// <summary>Whether the level's Insight was used in the attempt: at most once per level (§5), so the count is 0 or 1. Closed set.</summary>
    public enum InsightUse
    {
        NotUsed,
        Used,
    }

    /// <summary>
    /// The type of an exception, by its name, for example "NullReferenceException": 1 to 64 of A-Z, a-z, 0-9, '.', '_', '+' and
    /// '`'. An exception's message, which may hold anything, is no such name as soon as it has a space.
    /// </summary>
    public readonly struct ErrorType : IEquatable<ErrorType>
    {
        private const string Marks = "._+`";

        private readonly string? _text;

        private ErrorType(string text) => _text = text;

        public string Text => _text ?? string.Empty;

        /// <summary>Whether this is default(ErrorType), which names no type.</summary>
        public bool IsDefault => _text is null;

        public static Option<ErrorType> Parse(string text) =>
            Labels.IsWellFormed(text, Marks) ? Option.Some(new ErrorType(text)) : Option.None<ErrorType>();

        public bool Equals(ErrorType other) => string.Equals(_text, other._text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ErrorType other && Equals(other);

        public override int GetHashCode() => Labels.HashOf(Text);

        public override string ToString() => Text;

        public static bool operator ==(ErrorType left, ErrorType right) => left.Equals(right);

        public static bool operator !=(ErrorType left, ErrorType right) => !left.Equals(right);
    }

    /// <summary>Which attempt at a level this is: 1 for the first, counted per level (the schema's attempt_index). Never below 1.</summary>
    public readonly struct AttemptIndex : IEquatable<AttemptIndex>
    {
        public AttemptIndex(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Attempts are numbered from 1.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(AttemptIndex other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is AttemptIndex other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(AttemptIndex left, AttemptIndex right) => left.Equals(right);

        public static bool operator !=(AttemptIndex left, AttemptIndex right) => !left.Equals(right);
    }

    /// <summary>The par stars an attempt earned: 0 to 3, and 0 unless it was won.</summary>
    public readonly struct ParStars : IEquatable<ParStars>
    {
        public const int Most = 3;

        public ParStars(int value)
        {
            if (value < 0 || value > Most)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Par stars are 0 to 3.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(ParStars other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is ParStars other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(ParStars left, ParStars right) => left.Equals(right);

        public static bool operator !=(ParStars left, ParStars right) => !left.Equals(right);
    }

    /// <summary>A number of pencil marks placed. Never negative.</summary>
    public readonly struct MarkCount : IEquatable<MarkCount>
    {
        public MarkCount(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A mark count is never negative.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(MarkCount other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is MarkCount other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(MarkCount left, MarkCount right) => left.Equals(right);

        public static bool operator !=(MarkCount left, MarkCount right) => !left.Equals(right);
    }
}
