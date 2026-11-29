#nullable enable
using System;
using System.Globalization;

namespace SharedClient
{
    /// <summary>
    /// Which game session this is on the device: 1 for the first, and one more for each new session (Q44), so a change of
    /// number marks the start of a session. Never below 1, but for default(GameSessionNumber), which is no session number:
    /// start from <see cref="First"/>.
    /// </summary>
    public readonly struct GameSessionNumber : IEquatable<GameSessionNumber>
    {
        public GameSessionNumber(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Game sessions are numbered from 1.");
            }

            Value = value;
        }

        /// <summary>The first game session on the device.</summary>
        public static GameSessionNumber First => new GameSessionNumber(1);

        public int Value { get; }

        /// <summary>The session after this one. Unity compiles this file without overflow checks, so the check is written here.</summary>
        public GameSessionNumber Next => new GameSessionNumber(checked(Value + 1));

        public bool Equals(GameSessionNumber other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is GameSessionNumber other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(GameSessionNumber left, GameSessionNumber right) => left.Equals(right);

        public static bool operator !=(GameSessionNumber left, GameSessionNumber right) => !left.Equals(right);
    }
}
