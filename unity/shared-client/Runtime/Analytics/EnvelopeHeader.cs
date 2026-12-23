#nullable enable
using System;
using PuzzleCore;
using PuzzleCore.Records;

namespace SharedClient.Analytics
{
    /// <summary>
    /// What every envelope says about where its events and records come from (Q91): the game, the build that recorded
    /// them, the tester, and the consent they were collected under: the notice's version and when the tester agreed to
    /// send their play data. Immutable.
    /// </summary>
    public sealed class EnvelopeHeader : IEquatable<EnvelopeHeader>
    {
        public EnvelopeHeader(GameKind game, BuildName build, TesterId tester, NoticeVersion notice, UtcInstant consentGivenAt)
        {
            _ = EventWords.Of(game);
            if (build.IsDefault || tester.IsDefault || notice.IsDefault)
            {
                throw new ArgumentException("A header names its build, its tester and its notice; a default value names none.");
            }

            Game = game;
            Build = build;
            Tester = tester;
            Notice = notice;
            ConsentGivenAt = consentGivenAt;
        }

        public GameKind Game { get; }

        public BuildName Build { get; }

        public TesterId Tester { get; }

        public NoticeVersion Notice { get; }

        /// <summary>When the tester tapped "Send my play data", by the phone's clock.</summary>
        public UtcInstant ConsentGivenAt { get; }

        public bool Equals(EnvelopeHeader? other) =>
            other is not null
            && other.Game == Game
            && other.Build == Build
            && other.Tester == Tester
            && other.Notice == Notice
            && other.ConsentGivenAt == ConsentGivenAt;

        public override bool Equals(object? obj) => Equals(obj as EnvelopeHeader);

        public override int GetHashCode() => unchecked((Tester.GetHashCode() * 397) ^ ConsentGivenAt.GetHashCode());
    }

    /// <summary>The build that recorded the data, as the game names it, for example "0.12.0-da93f55": 1 to 64 of A-Z, a-z, 0-9, '.', '_', '+' and '-'.</summary>
    public readonly struct BuildName : IEquatable<BuildName>
    {
        private const string Marks = "._+-";

        private readonly string? _text;

        private BuildName(string text) => _text = text;

        public string Text => _text ?? string.Empty;

        /// <summary>Whether this is default(BuildName), which names no build.</summary>
        public bool IsDefault => _text is null;

        public static Option<BuildName> Parse(string text) =>
            Labels.IsWellFormed(text, Marks) ? Option.Some(new BuildName(text)) : Option.None<BuildName>();

        public bool Equals(BuildName other) => string.Equals(_text, other._text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BuildName other && Equals(other);

        public override int GetHashCode() => Labels.HashOf(Text);

        public override string ToString() => Text;

        public static bool operator ==(BuildName left, BuildName right) => left.Equals(right);

        public static bool operator !=(BuildName left, BuildName right) => !left.Equals(right);
    }

    /// <summary>
    /// The tester's pseudonymous id in the data, such as the code their invitation carries: 1 to 64 of A-Z, a-z, 0-9, '_'
    /// and '-', so it can stand in a destination's key.
    /// </summary>
    public readonly struct TesterId : IEquatable<TesterId>
    {
        private const string Marks = "_-";

        private readonly string? _text;

        private TesterId(string text) => _text = text;

        public string Text => _text ?? string.Empty;

        /// <summary>Whether this is default(TesterId), which names no tester.</summary>
        public bool IsDefault => _text is null;

        public static Option<TesterId> Parse(string text) =>
            Labels.IsWellFormed(text, Marks) ? Option.Some(new TesterId(text)) : Option.None<TesterId>();

        public bool Equals(TesterId other) => string.Equals(_text, other._text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is TesterId other && Equals(other);

        public override int GetHashCode() => Labels.HashOf(Text);

        public override string ToString() => Text;

        public static bool operator ==(TesterId left, TesterId right) => left.Equals(right);

        public static bool operator !=(TesterId left, TesterId right) => !left.Equals(right);
    }

    /// <summary>The version of the notice the tester agreed to, for example "greybox-1": 1 to 64 of A-Z, a-z, 0-9, '.', '_' and '-'.</summary>
    public readonly struct NoticeVersion : IEquatable<NoticeVersion>
    {
        private const string Marks = "._-";

        private readonly string? _text;

        private NoticeVersion(string text) => _text = text;

        public string Text => _text ?? string.Empty;

        /// <summary>Whether this is default(NoticeVersion), which names no notice.</summary>
        public bool IsDefault => _text is null;

        public static Option<NoticeVersion> Parse(string text) =>
            Labels.IsWellFormed(text, Marks) ? Option.Some(new NoticeVersion(text)) : Option.None<NoticeVersion>();

        public bool Equals(NoticeVersion other) => string.Equals(_text, other._text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is NoticeVersion other && Equals(other);

        public override int GetHashCode() => Labels.HashOf(Text);

        public override string ToString() => Text;

        public static bool operator ==(NoticeVersion left, NoticeVersion right) => left.Equals(right);

        public static bool operator !=(NoticeVersion left, NoticeVersion right) => !left.Equals(right);
    }

    /// <summary>The rule the header's names share: 1 to 64 ASCII letters and digits, and the marks each name allows.</summary>
    internal static class Labels
    {
        public const int MaxLength = 64;

        public static bool IsWellFormed(string text, string marks)
        {
            if (text.Length == 0 || text.Length > MaxLength)
            {
                return false;
            }

            foreach (char character in text)
            {
                bool isAllowed = (character >= 'a' && character <= 'z')
                    || (character >= 'A' && character <= 'Z')
                    || (character >= '0' && character <= '9')
                    || IsOneOf(character, marks);
                if (!isAllowed)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsOneOf(char character, string marks)
        {
            foreach (char mark in marks)
            {
                if (mark == character)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>An ordinal hash, the same on every runtime (string.GetHashCode is randomised per process).</summary>
        public static int HashOf(string text)
        {
            int hash = 17;
            foreach (char character in text)
            {
                hash = unchecked((hash * 31) + character);
            }

            return hash;
        }
    }
}
