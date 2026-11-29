using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "gen &lt;packId&gt; &lt;count&gt; [outDir]": the pack writer (<see cref="LotPackWriter"/>) over slots 0..count-1, one
    /// line per slot: size, vehicles, bays, PeakPar, slack, the random-play fail rate (DeadEnd), GreedyWinPerMille (the
    /// Greedy bot's wins over its 200 sim runs, Q80) and, on covered levels, covers, tags and the deduction grade. With
    /// outDir it writes &lt;levelId&gt;.pc-lot for each level, then the pack, the presentation file, the grading report and
    /// the build report (<see cref="LotPackFiles"/>). Exit code 1 if any slot was rejected.
    /// </summary>
    internal static class GenCommand
    {
        public static int Run(string packText, string countText, string? outDirectory, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack) || !int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            {
                output.Write("usage: gen <packId> <count> [outDir]\n");
                return 2;
            }

            if (!LotGrading.HasRoomForIds(pack, count))
            {
                output.Write("the pack id is too long: level ids {packId}-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            GradedLotPack built = LotPackWriter.Build(pack, count, (slot, result) => output.Write(Line(pack, slot, result)));
            if (outDirectory is not null)
            {
                LotPackFiles.Write(built, outDirectory);
            }

            output.Write(string.Concat(
                "built ", Number(built.Levels.Count), "/", Number(count), ", ",
                clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture), " ms\n"));
            return built.Rejected.IsEmpty ? 0 : 1;
        }

        private static string Line(PackId pack, PackSlot slot, LotGradeResult result) => result switch
        {
            LotGradeResult.Graded graded => LevelLine(graded.Lot, pack),
            LotGradeResult.Rejected rejected => Number(slot.Slot.Value).PadLeft(4) + "  REJECTED  " + rejected.Reason.ToString() + "\n",
            _ => throw new InvalidOperationException("LotGradeResult is a closed set."),
        };

        private static string LevelLine(GradedLot lot, PackId pack)
        {
            LotLevel level = lot.Built.Level;
            string line = string.Concat(
                Number(lot.Slot.Value).PadLeft(4), "  ", level.Size.ToString(), "  n=", Number(level.VehicleCount),
                "  bays=", level.Bays.ToString(), "  peakPar=", lot.Built.PeakPar.ToString(), "  slack=", Number(lot.Built.Slack),
                "  randomFail=", Number(lot.Grade.Plan.DeadEnd.Value / 10), "%",
                "  greedyWin=", Number(LotSim.GreedyWinPerMille(pack, lot.Slot, lot.Built).Value / 10), "%");
            if (lot.Grade.Deduction.TryGet(out DeductionGrade.Graded? grade))
            {
                line += string.Concat(
                    "  COVERED covers=", Number(new LotClues(level).HiddenCells.Count), " tags=", Number(level.Clues.Count),
                    " rung=", ContractNames.Of(grade.Rung), " steps=", grade.Steps.ToString());
            }

            return line + "\n";
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
