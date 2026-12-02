using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// sim on the greybox test's forms (P13, Q95): a form's levels as sim plays them, keyed by the form's pack and each
    /// level's slot in the form, as the odds key them (<see cref="LotOdds.LevelsOf(GreyboxBuild, GreyboxForm)"/>). So sim's
    /// runs on a form are the runs the odds count, and its reports carry the level ids the testers' records do.
    /// </summary>
    public static class GreyboxSim
    {
        /// <summary>The form's first <paramref name="count"/> levels, from none to all of them, as a build sim plays.</summary>
        public static SimBuild FormBuild(GreyboxBuild build, GreyboxForm form, int count)
        {
            if (count < 0 || count > build.FormLength)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "sim plays from none to all of a form's levels.");
            }

            LevelForOdds[] levels = LotOdds.LevelsOf(build, form).Take(count).ToArray();
            return new SimBuild(
                build.FormPack(form),
                ReadOnlyArray.CopyOf(levels.Select(level => level.Slot)),
                ReadOnlyArray.CopyOf(levels.Select(level => level.Id)),
                ReadOnlyArray.CopyOf(levels.Select(level => (BuildResult)new BuildResult.Built(level.Built))));
        }
    }
}
