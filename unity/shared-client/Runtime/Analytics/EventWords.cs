#nullable enable
using System;
using System.Globalization;
using PuzzleCore;
using PuzzleCore.Play;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleMeta;

namespace SharedClient.Analytics
{
    /// <summary>
    /// The analytics schema's words for its event names and closed values (shared-design.md §5): lower case with
    /// underscores, from this table only, never an enum's ToString or number. A public contract: the analysis, the access
    /// export's key and both games read them, so a word never changes and new ones are only added.
    /// </summary>
    public static class EventWords
    {
        public static string Of(EventName name) => name switch
        {
            EventName.SessionStart => "session_start",
            EventName.SessionEnd => "session_end",
            EventName.LevelStart => "level_start",
            EventName.LevelEnd => "level_end",
            EventName.FailDetail => "fail_detail",
            EventName.Stall => "stall",
            EventName.OfferShown => "offer_shown",
            EventName.OfferResult => "offer_result",
            EventName.SelfBlame => "self_blame",
            EventName.PencilMarks => "pencil_marks",
            EventName.InsightUsed => "insight_used",
            EventName.GoldChange => "gold_change",
            EventName.AdRewarded => "ad_rewarded",
            EventName.IapPurchase => "iap_purchase",
            EventName.InterstitialShown => "interstitial_shown",
            EventName.RemoveAdsPurchased => "remove_ads_purchased",
            EventName.GameError => "game_error",
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown analytics event."),
        };

        public static string Of(GameKind game) => game switch
        {
            GameKind.Sort => "sort",
            GameKind.Jam => "jam",
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
        };

        /// <summary>The game a word names, read back from an envelope; None for any other word.</summary>
        public static Option<GameKind> GameNamed(string word) => word switch
        {
            "sort" => Option.Some(GameKind.Sort),
            "jam" => Option.Some(GameKind.Jam),
            _ => Option.None<GameKind>(),
        };

        public static string Of(PlayMode mode) => mode switch
        {
            PlayMode.Campaign => "campaign",
            PlayMode.DailyProof => "daily_proof",
            PlayMode.Competitive => "competitive",
            PlayMode.Casebook => "casebook",
            PlayMode.WeeklyTwist => "weekly_twist",
            PlayMode.Siege => "siege",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown play mode."),
        };

        public static string Of(LevelKind kind) => kind switch
        {
            LevelKind.Plan => "plan",
            LevelKind.Think => "think",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level kind."),
        };

        public static string Of(LevelSet set) => set switch
        {
            LevelSet.Clue => "clue",
            LevelSet.Plain => "plain",
            _ => throw new ArgumentOutOfRangeException(nameof(set), set, "Unknown level set."),
        };

        public static string Of(EndedBy endedBy) => endedBy switch
        {
            EndedBy.Won => "won",
            EndedBy.NoLegalMove => "no_legal_move",
            EndedBy.SlotsFull => "slots_full",
            EndedBy.Retry => "retry",
            EndedBy.Concede => "concede",
            EndedBy.Quit => "quit",
            _ => throw new ArgumentOutOfRangeException(nameof(endedBy), endedBy, "Unknown end of an attempt."),
        };

        /// <summary>The schema's result of an attempt that ended this way: win, fail or abandoned.</summary>
        public static string ResultOf(EndedBy endedBy) => endedBy switch
        {
            EndedBy.Won => "win",
            EndedBy.NoLegalMove => "fail",
            EndedBy.SlotsFull => "fail",
            EndedBy.Retry => "abandoned",
            EndedBy.Concede => "abandoned",
            EndedBy.Quit => "abandoned",
            _ => throw new ArgumentOutOfRangeException(nameof(endedBy), endedBy, "Unknown end of an attempt."),
        };

        public static string Of(NearMiss nearMiss) => nearMiss switch
        {
            NearMiss.Yes => "yes",
            NearMiss.No => "no",
            NearMiss.SpareUnavailable => "spare_unavailable",
            NearMiss.Unknown => "unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(nearMiss), nearMiss, "Unknown near miss: the NearMiss family is closed."),
        };

        public static string Of(RewindReach reach) => reach switch
        {
            RewindReach.Winnable => "winnable",
            RewindReach.NotWinnable => "not_winnable",
            RewindReach.Unknown => "unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(reach), reach, "Unknown rewind reach."),
        };

        public static string Of(FailKind kind) => kind switch
        {
            FailKind.NoLegalMove => "no_legal_move",
            FailKind.SlotsFull => "slots_full",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown fail kind."),
        };

        public static string Of(FailCause cause) => cause switch
        {
            FailCause.Capacity => "capacity",
            FailCause.Deduction => "deduction",
            FailCause.Unknown => "unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "Unknown fail cause: the FailCause family is closed."),
        };

        /// <summary>The schema's offer_type: the spare for gold is Sort's spare_vial or Covered Lot's spare_slot.</summary>
        public static string Of(PaidOption option, GameKind game) => option switch
        {
            PaidOption.SpareForGold => game switch
            {
                GameKind.Sort => "spare_vial",
                GameKind.Jam => "spare_slot",
                _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game."),
            },
            PaidOption.RewindForGold => "rewind",
            PaidOption.AdForSpare => "ad_spare",
            PaidOption.AdForRewind => "ad_rewind",
            _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown paid option."),
        };

        public static string Of(SelfBlameAnswer answer) => answer switch
        {
            SelfBlameAnswer.MyMistake => "my_mistake",
            SelfBlameAnswer.Unfair => "unfair",
            SelfBlameAnswer.DidntKnow => "didnt_know",
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown survey answer."),
        };

        public static string Of(GoldSource source) => source switch
        {
            GoldSource.Win => "win",
            GoldSource.Daily => "daily",
            GoldSource.Spare => "spare",
            GoldSource.Rewind => "rewind",
            GoldSource.Purchase => "purchase",
            GoldSource.TestGrant => "test_grant",
            GoldSource.Skin => "skin",
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown gold source."),
        };

        public static string Of(AdGrant grant) => grant switch
        {
            AdGrant.Spare => "spare",
            AdGrant.Rewind => "rewind",
            AdGrant.Life => "life",
            _ => throw new ArgumentOutOfRangeException(nameof(grant), grant, "Unknown ad grant."),
        };

        public static string Of(FirstGame firstGame) => firstGame switch
        {
            FirstGame.InProgress => "in_progress",
            FirstGame.Completed => "completed",
            _ => throw new ArgumentOutOfRangeException(nameof(firstGame), firstGame, "Unknown first-game state."),
        };

        /// <summary>An amount of money: its currency's ISO 4217 code and the amount in minor units, as "USD 50".</summary>
        public static string Of(Money money) => string.Concat(money.Currency.Iso4217, " ", money.MinorUnits.ToString(CultureInfo.InvariantCulture));

        /// <summary>The schema's real_money_label: the amount of money, as "USD 50", or gold_not_sold when the storefront sells no gold.</summary>
        public static string Of(RealMoneyLabel label) => label switch
        {
            RealMoneyLabel.Shown shown => Of(shown.Equivalent),
            RealMoneyLabel.GoldNotSold => "gold_not_sold",
            _ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown real-money label: the family is closed."),
        };
    }
}
