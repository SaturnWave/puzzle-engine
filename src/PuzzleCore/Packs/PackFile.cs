using System;
using System.Collections.Generic;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>One level of a pack: its slot's id, its slot, the fingerprint of its text and the canonical level text, as is.</summary>
    public sealed record PackLevel(LevelId Level, LevelIndex Slot, LevelFingerprint Fingerprint, string Text);

    /// <summary>
    /// A level pack, {packId}.pack.json (Q29, TC14): one container after Rule of Rows §16, for both games. The header names
    /// the game, the pack, its revision and the versions its levels are judged under (rules) and were made by
    /// (generator). Each level embeds its canonical text. A slot the generator rejected is left out (the pack's build
    /// report lists it), so a player's level number is a level's place in <see cref="Levels"/>, from 1. <see cref="Retired"/>
    /// keeps replaced revisions of levels, so old records stay verifiable.
    /// Refused: an unknown game, an empty pack id, a version below 1, levels out of strictly ascending slot order (retired
    /// ones out of ascending order), an id that is not its slot's (<see cref="LevelId.For"/>), an empty or ill-formed text,
    /// a fingerprint that is not its text's, and a revision listed twice. So <see cref="PackJson.Write"/> can write every
    /// pack this constructor accepts. Build it with named arguments: the levels and the retired ones are lists of one type.
    /// </summary>
    public sealed record PackFile
    {
        public PackFile(
            GameKind game,
            PackId pack,
            PackVersion packVersion,
            int rulesVersion,
            GeneratorVersion generatorVersion,
            ReadOnlyArray<PackLevel> levels,
            ReadOnlyArray<PackLevel> retired)
        {
            if (game is not (GameKind.Sort or GameKind.Jam))
            {
                throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game.");
            }

            if (pack == default)
            {
                throw new ArgumentException("A pack has a pack id.", nameof(pack));
            }

            if (packVersion == default)
            {
                throw new ArgumentException("A pack has a pack version.", nameof(packVersion));
            }

            if (rulesVersion < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(rulesVersion), rulesVersion, "A rules version is at least 1.");
            }

            if (generatorVersion == default)
            {
                throw new ArgumentException("A pack has a generator version.", nameof(generatorVersion));
            }

            foreach (PackLevelProblem problem in LevelProblems(pack, levels, retired))
            {
                throw new ArgumentException(problem.Message, problem.List);
            }

            Game = game;
            Pack = pack;
            PackVersion = packVersion;
            RulesVersion = rulesVersion;
            GeneratorVersion = generatorVersion;
            Levels = levels;
            Retired = retired;
        }

        public GameKind Game { get; }

        public PackId Pack { get; }

        public PackVersion PackVersion { get; }

        public int RulesVersion { get; }

        public GeneratorVersion GeneratorVersion { get; }

        public ReadOnlyArray<PackLevel> Levels { get; }

        public ReadOnlyArray<PackLevel> Retired { get; }

        /// <summary>Every level that breaks the rules above, levels first; the constructor refuses at the first one.</summary>
        internal static IEnumerable<PackLevelProblem> LevelProblems(PackId pack, ReadOnlyArray<PackLevel> levels, ReadOnlyArray<PackLevel> retired)
        {
            // Only looked up, never enumerated.
            var revisions = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < levels.Count; index++)
            {
                if (index > 0 && levels[index].Slot.Value <= levels[index - 1].Slot.Value)
                {
                    yield return new PackLevelProblem(nameof(levels), index, "slot", "slots must be in strictly ascending order");
                }

                foreach (PackLevelProblem problem in ProblemsOf(pack, levels[index], nameof(levels), index, revisions))
                {
                    yield return problem;
                }
            }

            for (int index = 0; index < retired.Count; index++)
            {
                if (index > 0 && retired[index].Slot.Value < retired[index - 1].Slot.Value)
                {
                    yield return new PackLevelProblem(nameof(retired), index, "slot", "slots must be in ascending order");
                }

                foreach (PackLevelProblem problem in ProblemsOf(pack, retired[index], nameof(retired), index, revisions))
                {
                    yield return problem;
                }
            }
        }

        private static IEnumerable<PackLevelProblem> ProblemsOf(PackId pack, PackLevel level, string list, int index, HashSet<string> revisions)
        {
            if (LevelId.For(pack, level.Slot) != Option.Some(level.Level))
            {
                yield return new PackLevelProblem(list, index, "levelId", "a level's id is its pack id and its slot: {packId}-{slot:0000}");
            }

            if (level.Text.Length == 0 || !JsonText.IsWellFormedUtf16(level.Text))
            {
                yield return new PackLevelProblem(list, index, "text", "a level embeds its canonical text");
                yield break;
            }

            if (level.Fingerprint != LevelFingerprint.OfText(level.Text))
            {
                yield return new PackLevelProblem(list, index, "fingerprint", "a level's fingerprint is the SHA-256 of its text");
            }

            if (!revisions.Add(level.Level.Value + " " + level.Fingerprint.Hex))
            {
                yield return new PackLevelProblem(list, index, "fingerprint", "a revision of a level is listed once");
            }
        }
    }

    /// <summary>A level that breaks a pack's rules: its list (levels or retired), its index there, the field and why.</summary>
    internal sealed record PackLevelProblem(string List, int Index, string Field, string Message);

    /// <summary>Read(file), UnsupportedVersion, or Invalid(problems with their JSON paths).</summary>
    public abstract record PackReadResult
    {
        private PackReadResult()
        {
        }

        public sealed record Read(PackFile File) : PackReadResult;

        /// <summary>The format version is not one this reader knows.</summary>
        public sealed record UnsupportedVersion : PackReadResult;

        public sealed record Invalid(ReadOnlyArray<FileProblem> Problems) : PackReadResult;
    }
}
