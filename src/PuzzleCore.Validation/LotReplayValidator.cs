using System;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Records;

namespace PuzzleCore.Validation
{
    /// <summary>What checking one record found. Closed set.</summary>
    public abstract record LotCheck
    {
        private LotCheck()
        {
        }

        public abstract ReplayVerdict Verdict { get; }

        /// <summary>Refused before any replay: Malformed, UnsupportedVersion or UnknownLevel.</summary>
        public sealed record NotReplayed(ReplayVerdict Refusal) : LotCheck
        {
            public override ReplayVerdict Verdict => Refusal;
        }

        /// <summary>The actions were replayed into the attempt: Valid, or Invalid at the action where it stopped.</summary>
        public sealed record Replayed(LotLevel Level, Attempt<LotState, Exit, ExitRejection> Attempt, ReplayReport Report) : LotCheck
        {
            public override ReplayVerdict Verdict => Report.Verdict;
        }
    }

    /// <summary>
    /// Covered Lot's replay validator (TC13): reads a pc-record, finds its level by pack id and level id, compares the
    /// fingerprint and replays the actions through the attempt the client plays on. It never solves.
    /// </summary>
    public sealed class LotReplayValidator : IReplayValidator
    {
        private readonly ReadOnlyArray<ILotLevelSource> _sources;

        /// <summary>A record's level comes from the first source that has its pack id and level id.</summary>
        public LotReplayValidator(params ILotLevelSource[] sources) => _sources = ReadOnlyArray.CopyOf(sources);

        public ReplayVerdict Validate(string recordJson) => Check(recordJson).Verdict;

        /// <summary>The verdict and, once the level is found, the attempt the actions were replayed into.</summary>
        public LotCheck Check(string recordJson) => RecordJson.Read(recordJson, ExitJson.Instance) switch
        {
            RecordReadResult<Exit>.Read read => Check(read.Record),
            RecordReadResult<Exit>.UnsupportedVersion => new LotCheck.NotReplayed(new ReplayVerdict.UnsupportedVersion()),
            RecordReadResult<Exit>.Invalid invalid => new LotCheck.NotReplayed(new ReplayVerdict.Malformed(invalid.Problems)),
            _ => throw new InvalidOperationException("Unknown record read result."),
        };

        private LotCheck Check(ActionRecord<Exit> record)
        {
            if (record.RulesVersion != LotText.RulesVersion)
            {
                return new LotCheck.NotReplayed(new ReplayVerdict.UnsupportedVersion());
            }

            if (!LevelOf(record.Level).TryGet(out LotLevel? level))
            {
                return new LotCheck.NotReplayed(new ReplayVerdict.UnknownLevel());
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
