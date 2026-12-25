using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
    /// "validate [--pack &lt;pack.json&gt;]... &lt;record.json&gt;..." (TC13): judges each Covered Lot record as the server will
    /// (<see cref="LotReplayValidator"/>), then says how a valid one ended and, for an end without a win, whether its final
    /// position could still be won. Records of a retry or a quit end in play, so they are replayed like any other. Levels:
    /// the golden 6×6 board, the packs given with --pack (such as one gen wrote) and the embedded campaign pack
    /// (packs/jam), as the server's packs will be. Each pack's boards are found by their fingerprints, with those that an
    /// update replaced, so another version of the embedded pack may be given too. A record of any other level is
    /// UnknownLevel (replay takes a level file). Exit code 0 = every record valid, 1 = one refused or an engine fault, 2 = bad
    /// arguments, a pack that cannot be used, a file that cannot be read or a malformed record.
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

        public static int Run(IReadOnlyList<string> arguments, TextWriter output)
        {
            var given = new List<LotPack>();
            int first = 0;
            while (first < arguments.Count && arguments[first] == "--pack")
            {
                if (first + 1 == arguments.Count)
                {
                    return Usage(output);
                }

                if (!ReadPack(arguments[first + 1], given, output).TryGet(out LotPack? pack))
                {
                    return (int)Result.Unreadable;
                }

                given.Add(pack);
                first += 2;
            }

            return first == arguments.Count ? Usage(output) : JudgeAll(given, arguments.Skip(first).ToList(), output);
        }

        private static int JudgeAll(IReadOnlyList<LotPack> given, IReadOnlyList<string> recordPaths, TextWriter output)
        {
            var validator = new LotReplayValidator(
                new HandMadeLotLevels(GoldenSixBySix()), new PackedLotLevels(given.ToArray()), new PackedLotLevels(CampaignPack()));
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

        private static int Usage(TextWriter output)
        {
            output.Write("usage: validate [--pack <pack.json>]... <record.json>...\n");
            return (int)Result.Unreadable;
        }

        /// <summary>The pack in a --pack file, or None after saying why validate cannot use it.</summary>
        private static Option<LotPack> ReadPack(string path, IReadOnlyList<LotPack> given, TextWriter output)
        {
            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (IOException problem)
            {
                return Unusable(path, "cannot read: " + problem.Message, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Unusable(path, "cannot read: " + problem.Message, output);
            }
            catch (ArgumentException problem)
            {
                return Unusable(path, "cannot read: " + problem.Message, output);
            }

            return PackJson.Read(text) switch
            {
                PackReadResult.Read read => Loaded(path, read.File, given, output),
                PackReadResult.UnsupportedVersion => Unusable(path, "unsupported pack format version", output),
                PackReadResult.Invalid invalid => Unusable(path, "not a pack: " + invalid.Problems[0].ToString(), output),
                _ => throw new InvalidOperationException("Unknown pack read result."),
            };
        }

        private static Option<LotPack> Loaded(string path, PackFile file, IReadOnlyList<LotPack> given, TextWriter output) =>
            LotPackLoader.Load(file) switch
            {
                LotPackLoadResult.Loaded loaded when given.All(other => other.Pack != loaded.Pack.Pack) => Option.Some(loaded.Pack),
                LotPackLoadResult.Loaded loaded => Unusable(path, "a second pack with the id " + loaded.Pack.Pack.Value, output),
                LotPackLoadResult.Rejected rejected => Unusable(
                    path,
                    "a pack this engine cannot play: " + rejected.Problem.ToString()
                        + (rejected.Level.TryGet(out LevelId level) ? " at " + level.Value : string.Empty),
                    output),
                _ => throw new InvalidOperationException("Unknown pack load result."),
            };

        private static Option<LotPack> Unusable(string path, string why, TextWriter output)
        {
            output.Write(path + ": " + why + "\n");
            return Option.None<LotPack>();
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
