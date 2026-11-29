using System;
using System.Collections.Generic;
using System.IO;
using PuzzleCore.Jam;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// The "--plan &lt;file&gt;" option of gen, sim, rungs and bench (P10): the content plan, a pc-lot-plan file
    /// (<see cref="LotPlanJson"/>), to build from. Without it they build from the golden plan, today's settings, which the
    /// CLI embeds from packs/jam/golden, so a command without the option builds the levels it built before P10.
    /// </summary>
    internal static class PlanOption
    {
        public const string Name = "--plan";

        private const string GoldenResource = "PuzzleCore.Cli.golden.golden.plan.json";

        /// <summary>
        /// The arguments without the option, and the file it names, if any. False when the option comes twice or names no
        /// file, which is a usage error.
        /// </summary>
        public static bool TrySplit(IReadOnlyList<string> arguments, out string[] rest, out Option<string> file)
        {
            var kept = new List<string>();
            file = Option.None<string>();
            for (int index = 0; index < arguments.Count; index++)
            {
                if (arguments[index] != Name)
                {
                    kept.Add(arguments[index]);
                    continue;
                }

                bool namesAFile = index + 1 < arguments.Count && arguments[index + 1] != Name;
                if (file.HasValue || !namesAFile)
                {
                    rest = Array.Empty<string>();
                    return false;
                }

                file = Option.Some(arguments[index + 1]);
                index++;
            }

            rest = kept.ToArray();
            return true;
        }

        /// <summary>The plan the file holds, or the golden plan without one; None after printing why the file gives no plan.</summary>
        public static Option<LotContentPlan> Load(Option<string> file, TextWriter output)
        {
            if (!file.TryGet(out string? path))
            {
                return Option.Some(GoldenPlan());
            }

            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (IOException problem)
            {
                return Refused(path, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Refused(path, problem, output);
            }
            catch (ArgumentException problem)
            {
                return Refused(path, problem, output);
            }
            catch (NotSupportedException problem)
            {
                return Refused(path, problem, output);
            }

            switch (LotPlanJson.Read(text))
            {
                case LotPlanReadResult.Read read:
                    return Option.Some(read.Plan);
                case LotPlanReadResult.UnsupportedVersion:
                    output.Write("the plan " + path + " has a format version this engine does not read\n");
                    return Option.None<LotContentPlan>();
                case LotPlanReadResult.Invalid invalid:
                    output.Write("the plan " + path + " is not valid:\n");
                    foreach (Json.FileProblem problem in invalid.Problems)
                    {
                        output.Write("  " + problem.ToString() + "\n");
                    }

                    return Option.None<LotContentPlan>();
                default:
                    throw new InvalidOperationException("LotPlanReadResult is a closed set.");
            }
        }

        /// <summary>Whether the plan ends before slot count - 1, after saying so: such a count is a usage error.</summary>
        public static bool EndsBefore(LotContentPlan plan, int count, TextWriter output)
        {
            if (!plan.Length.TryGet(out int length) || count <= length)
            {
                return false;
            }

            output.Write("the plan has " + length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " slots\n");
            return true;
        }

        /// <summary>The golden plan the CLI embeds; a build that embeds a plan it cannot read is broken, so that throws.</summary>
        private static LotContentPlan GoldenPlan()
        {
            using Stream stream = typeof(PlanOption).Assembly.GetManifestResourceStream(GoldenResource)
                ?? throw new InvalidOperationException(GoldenResource + " is not embedded in the CLI.");
            using var reader = new StreamReader(stream);
            return LotPlanJson.Read(reader.ReadToEnd()) is LotPlanReadResult.Read read
                ? read.Plan
                : throw new InvalidOperationException("The embedded golden plan does not read.");
        }

        /// <summary>One line for the user, without a stack trace; always None.</summary>
        private static Option<LotContentPlan> Refused(string path, Exception problem, TextWriter output)
        {
            output.Write("cannot read the plan " + path + ": " + problem.Message + "\n");
            return Option.None<LotContentPlan>();
        }
    }
}
