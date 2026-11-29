using System;
using System.Collections.Generic;

namespace PuzzleCore.Jam
{
    /// <summary>The three tag families of r=1 (CoveredLot.md, "Covers, tags and the ledger"). Add new members at the end only.</summary>
    public enum TagFamily
    {
        Not,
        Ahead,
        Touch,
    }

    /// <summary>
    /// The tag families a covered level may carry (P10): new families come in over the campaign (CoveredLot.md, "Level II
    /// phase plan"). Never empty, since a covered level needs at least one tag.
    /// </summary>
    public sealed record TagFamilies
    {
        private readonly int _mask;

        private TagFamilies(int mask) => _mask = mask;

        /// <summary>Every family r=1 has: what the coverer offered before P10, and what a cover plan allows unless it says otherwise.</summary>
        public static TagFamilies All { get; } = new TagFamilies(BitOf(TagFamily.Not) | BitOf(TagFamily.Ahead) | BitOf(TagFamily.Touch));

        /// <summary>The families given, each once or more; None for no family.</summary>
        public static Option<TagFamilies> Of(IEnumerable<TagFamily> families)
        {
            int mask = 0;
            foreach (TagFamily family in families)
            {
                mask |= BitOf(family);
            }

            return mask == 0 ? Option.None<TagFamilies>() : Option.Some(new TagFamilies(mask));
        }

        public bool Contains(TagFamily family) => (_mask & BitOf(family)) != 0;

        public bool Allows(LotClue clue) => Contains(FamilyOf(clue));

        /// <summary>The family a tag belongs to.</summary>
        public static TagFamily FamilyOf(LotClue clue) => clue switch
        {
            LotClue.Not => TagFamily.Not,
            LotClue.Ahead => TagFamily.Ahead,
            LotClue.Touch => TagFamily.Touch,
            _ => throw new ArgumentOutOfRangeException(nameof(clue), "LotClue is a closed set."),
        };

        private static int BitOf(TagFamily family) => family switch
        {
            TagFamily.Not => 1,
            TagFamily.Ahead => 2,
            TagFamily.Touch => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown tag family."),
        };
    }
}
