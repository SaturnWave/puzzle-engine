using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Json;
using PuzzleCore.Play;
using PuzzleCore.Records;

namespace PuzzleCore.Validation
{
    /// <summary>What checking one record found. Closed set: refused before any replay, or replayed.</summary>
    public abstract record LotCheck
    {
        private LotCheck()
        {
        }

        public abstract ReplayVerdict Verdict { get; }

        /// <summary>The text is not a record this validator reads; the problems name their JSON paths.</summary>
        public sealed record Malformed(ReadOnlyArray<FileProblem> Problems) : LotCheck
        {
            public override ReplayVerdict Verdict => new ReplayVerdict.Malformed(Problems);
        }

        /// <summary>A pc-record format version or a rules version the engine does not implement.</summary>
        public sealed record UnsupportedVersion : LotCheck
        {
            public override ReplayVerdict Verdict => new ReplayVerdict.UnsupportedVersion();
        }

        /// <summary>No level for the record's pack id and level id, or its fingerprint is another.</summary>
        public sealed record UnknownLevel : LotCheck
        {
            public override ReplayVerdict Verdict => new ReplayVerdict.UnknownLevel();
        }

        /// <summary>The actions were replayed into the attempt: Valid, or Invalid at the action where it stopped.</summary>
        public sealed record Replayed(LotLevel Level, Attempt<LotState, Exit, ExitRejection> Attempt, ReplayReport Report) : LotCheck
        {
            public override ReplayVerdict Verdict => Report.Verdict;
        }
    }

    /// <summary>
    /// Covered Lot's replay validator (TC13): reads a pc-record, finds its level by pack id and level id, compares the
    /// fingerprint and replays the actions through the attempt the client plays on. Replaying never solves; only a source
    /// may, when it builds a level.
    /// </summary>
    public sealed class LotReplayValidator : IReplayValidator
    {
        /// <summary>
        /// The most characters a record may have, far above any played attempt (about 5,000 actions). A longer text is
        /// Malformed without being parsed, so a hostile record cannot make the validator allocate without bound.
        /// </summary>
        public const int MaxRecordLength = 256 * 1024;

        /// <summary>The most problems a Malformed verdict keeps.</summary>
        public const int MaxProblems = 20;

        private readonly ReadOnlyArray<ILotLevelSource> _sources;

        /// <summary>A record's level comes from the first source that has its pack id and level id.</summary>
        public LotReplayValidator(params ILotLevelSource[] sources) => _sources = ReadOnlyArray.CopyOf(sources);

        public ReplayVerdict Validate(string recordJson) => Check(recordJson).Verdict;

        /// <summary>The verdict and, once the level is found, the attempt the actions were replayed into.</summary>
        public LotCheck Check(string recordJson)
        {
            if (recordJson.Length > MaxRecordLength)
            {
                return new LotCheck.Malformed(ReadOnlyArray.Of(new FileProblem("$", "longer than a record may be")));
            }

            return RecordJson.Read(recordJson, ExitJson.Instance) switch
            {
                RecordReadResult<Exit>.Read read => Check(read.Record),
                RecordReadResult<Exit>.UnsupportedVersion => new LotCheck.UnsupportedVersion(),
                RecordReadResult<Exit>.Invalid invalid => new LotCheck.Malformed(ReadOnlyArray.CopyOf(invalid.Problems.Take(MaxProblems))),
                _ => throw new InvalidOperationException("Unknown record read result."),
            };
        }

        private LotCheck Check(ActionRecord<Exit> record)
        {
            if (record.RulesVersion != LotText.RulesVersion)
            {
                return new LotCheck.UnsupportedVersion();
            }

            if (!LevelOf(record.Level).TryGet(out LotLevel? level))
            {
                return new LotCheck.UnknownLevel();
            }

            var rules = new JamRules(level);
            var attempt = new Attempt<LotState, Exit, ExitRejection>(rules, rules.Start, record.Mode);
            ReplayReport report = Replay.Run(attempt, record.Actions);
            return new LotCheck.Replayed(level, attempt, report);
        }

        /// <summary>The level of the record's ids, from the first source that has them, if its fingerprint matches.</summary>
        private Option<LotLevel> LevelOf(LevelRef reference)
        {
            foreach (ILotLevelSource source in _sources)
            {
                if (source.Find(reference.Pack, reference.Level).TryGet(out LotLevel? level))
                {
                    return LotText.Fingerprint(level) == reference.Fingerprint.Hex ? Option.Some(level) : Option.None<LotLevel>();
                }
            }

            return Option.None<LotLevel>();
        }
    }
}
