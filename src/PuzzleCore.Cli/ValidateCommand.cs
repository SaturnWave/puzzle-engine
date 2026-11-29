using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Validation;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "validate &lt;record.json&gt;..." (TC13): judges each Covered Lot record as the server will (<see cref="LotReplayValidator"/>),
    /// then says how a valid one ended and, for an end without a win, whether its final position could still be won. Records
    /// of a retry or a quit end in play, so they are replayed like any other. Levels: the golden 6×6 board and the
    /// embedded campaign pack (packs/jam), as the server's packs will be; a record of any other level is UnknownLevel (replay
    /// takes a level file). Exit code 0 = every record valid, 1 = one refused or an engine fault, 2 = bad arguments, a file
    /// that cannot be read or a malformed record.
    /// </summary>
    internal static class ValidateCommand
    {
        private const string GoldenBoardResource = "PuzzleCore.Cli.golden.six-by-six.pc-lot";
        private const string CampaignPackResource = "PuzzleCore.Cli.packs.campaign-jam.pack.json";

        /// <summary>The nodes for each final-position solve; an overrun is reported as unknown.</summary>
        private const int SolveNodes = 20_000_000;

        /// <summary>What one record counts towards the exit code, which is the worst of them.</summary>
        private enum Result
        {
            Valid = 0,
            Refused = 1,
            Unreadable = 2,
        }

        public static int Run(IReadOnlyList<string> recordPaths, TextWriter output)
        {
            var validator = new LotReplayValidator(new HandMadeLotLevels(GoldenSixBySix()), new PackedLotLevels(CampaignPack()));
            Result worst = Result.Valid;
            int valid = 0;
            foreach (string path in recordPaths)
            {
                Judgement judgement = Judge(validator, path);
                output.Write(path + ": " + judgement.Text + "\n");
                worst = judgement.Result > worst ? judgement.Result : worst;
                valid += judgement.Result == Result.Valid ? 1 : 0;
            }

            output.Write("valid " + Number(valid) + "/" + Number(recordPaths.Count) + "\n");
            return (int)worst;
        }

        private static Judgement Judge(LotReplayValidator validator, string path)
        {
            string text;
            try
            {
                text = RecordFile.Read(path);
            }
            catch (IOException problem)
            {
                return CannotRead(problem);
            }
            catch (UnauthorizedAccessException problem)
            {
                return CannotRead(problem);
            }
            catch (ArgumentException problem)
            {
                return CannotRead(problem);
            }

            return validator.Check(text) switch
            {
                LotCheck.Replayed replayed => Replayed(replayed),
                LotCheck.Malformed malformed => new Judgement(Result.Unreadable, "Malformed: " + string.Join("; ", malformed.Problems)),
                LotCheck.UnsupportedVersion => new Judgement(Result.Refused, "UnsupportedVersion"),
                LotCheck.UnknownLevel => new Judgement(Result.Refused, "UnknownLevel"),
                _ => throw new InvalidOperationException("Unknown check result."),
            };
        }

        private static Judgement CannotRead(Exception problem) => new(Result.Unreadable, "cannot read: " + problem.Message);

        private static Judgement Replayed(LotCheck.Replayed replayed) => replayed.Report.Verdict switch
        {
            ReplayVerdict.Valid verdict => Valid(replayed, verdict),
            ReplayVerdict.Invalid invalid => new Judgement(
                Result.Refused, "Invalid at action " + Number(invalid.At.Value) + ": " + invalid.Reason.ToString()),
            _ => throw new InvalidOperationException("Unknown replay verdict."),
        };

        private static Judgement Valid(LotCheck.Replayed replayed, ReplayVerdict.Valid verdict)
        {
            AttemptEnd end = LotFinalPosition.EndOf(replayed.Attempt);
            string text = "Valid, " + EndText(end, verdict.Outcome) + ", moves " + Number(verdict.Moves.Value)
                + (verdict.SpareUsed ? ", spare used" : string.Empty);
            if (verdict.Outcome is Outcome.Failed { Kind: FailKind.NoLegalMove })
            {
                return new Judgement(Result.Refused, text + ", engine fault: a Jam level always has a legal move");
            }

            if (end == AttemptEnd.Won)
            {
                return new Judgement(Result.Valid, text);
            }

            Winnability final = LotFinalPosition.WinnabilityOf(replayed.Level, replayed.Attempt.Current, new NodeBudget(SolveNodes));
            return new Judgement(Result.Valid, text + ", final position " + WinnabilityText(final));
        }

        private static string EndText(AttemptEnd end, Outcome outcome) => end switch
        {
            AttemptEnd.Won => "won",
            AttemptEnd.Failed when outcome is Outcome.Failed failed => "failed (" + failed.Kind.ToString() + ")",
            AttemptEnd.Conceded => "conceded",
            AttemptEnd.InPlay => "still in play (retry or quit)",
            _ => throw new InvalidOperationException("Unknown attempt end."),
        };

        private static string WinnabilityText(Winnability winnability) => winnability switch
        {
            Winnability.Winnable => "winnable",
            Winnability.NotWinnable => "not winnable",
            Winnability.Unknown => "unknown (the solve ran out of its budget)",
            _ => throw new InvalidOperationException("Unknown winnability."),
        };

        /// <summary>The golden 6×6 board, embedded from packs/jam/golden, under the ids its golden records name.</summary>
        private static HandMadeLotLevel GoldenSixBySix()
        {
            if (!(LotText.Read(Embedded(GoldenBoardResource)) is LotTextResult.Read text) || !(LotLoader.Load(text.Definition) is LoadResult.Loaded loaded))
            {
                throw new InvalidOperationException("The embedded golden 6x6 board does not load.");
            }

            return new HandMadeLotLevel(PackId.Parse("golden-jam").Or(default), LevelId.Parse("six-by-six").Or(default), loaded.Level);
        }

        /// <summary>The campaign pack, embedded from packs/jam.</summary>
        private static LotPack CampaignPack()
        {
            if (!(PackJson.Read(Embedded(CampaignPackResource)) is PackReadResult.Read read)
                || !(LotPackLoader.Load(read.File) is LotPackLoadResult.Loaded loaded))
            {
                throw new InvalidOperationException("The embedded campaign pack does not load.");
            }

            return loaded.Pack;
        }

        /// <summary>The text of a file the CLI embeds.</summary>
        private static string Embedded(string resource)
        {
            using Stream stream = typeof(ValidateCommand).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException(resource + " is not embedded in the CLI.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private sealed record Judgement(Result Result, string Text);
    }
}
