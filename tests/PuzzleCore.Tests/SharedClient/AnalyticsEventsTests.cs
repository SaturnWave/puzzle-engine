using System;
using System.Globalization;
using PuzzleClient;
using PuzzleCore.Jam;
using PuzzleCore.Json;
using PuzzleCore.Packs;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleMeta;
using SharedClient;
using SharedClient.Analytics;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The shared client package's analytics events (shared-design.md §5, P12 item 8): each event's canonical text, pinned
    /// whole, so a field's name, a word or a value's form never changes unnoticed; a field that does not apply is left out;
    /// and a value with no place in its event is refused.
    /// </summary>
    public sealed class AnalyticsEventsTests
    {
        private static readonly UtcInstant At = new UtcInstant(1_796_000_000);

        [Fact]
        public void Sessions_and_stalls_carry_their_moment_and_the_session_gold()
        {
            Assert.Equal("""{"client_time_s":1796000000,"event":"session_start"}""", Text(AnalyticsEvents.SessionStart(At)));
            Assert.Equal(
                """{"client_time_s":1796000000,"event":"session_end","gold_earned":120,"gold_spent":50}""",
                Text(AnalyticsEvents.SessionEnd(At, goldEarned: new Gold(120), goldSpent: new Gold(50))));
            Assert.Equal("""{"client_time_s":1796000000,"event":"stall"}""", Text(AnalyticsEvents.Stall(At)));
        }

        [Fact]
        public void A_covered_level_start_names_the_level_its_attempt_its_pack_s_version_and_seed_and_both_grades()
        {
            LevelRef level = Level("greybox-jam-1-a", "greybox-jam-1-a-0012");
            var grade = new LevelGrade(PlanOf(peakPar: Option.Some(new CapacityCount(4))), Option.Some(new DeductionGrade.Graded(DeductionRung.D1, new StepCount(2))), LevelKind.Think);
            string seed = Seed.ForPack(level.Pack).ToString();

            AnalyticsEvent start = AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, level, new PackVersion(3), new AttemptIndex(2), LevelSet.Clue, grade);

            Assert.Equal(
                $$"""{"attempt_index":2,"client_time_s":1796000000,"deduction_grade":{"rung":"D1","steps":2},"event":"level_start","game":"jam","kind":"think","level_id":"greybox-jam-1-a-0012","mode":"campaign","pack_version":3,"plan_grade":{"dead_end_permille":892,"min_free_capacity":1,"par":15,"peak_par":4,"spare_need":0},"seed":"{{seed}}","set":"clue"}""",
                Text(start));
            Assert.Equal(EventName.LevelStart, start.Name);
            Assert.Equal(At, start.At);
        }

        [Fact]
        public void A_plain_level_start_has_no_deduction_grade_and_a_sort_plan_grade_no_peak_par()
        {
            LevelRef level = Level("campaign-sort", "campaign-sort-0003");
            var grade = new LevelGrade(PlanOf(peakPar: Option.None<CapacityCount>()), Option.None<DeductionGrade.Graded>(), LevelKind.Plan);
            string seed = Seed.ForPack(level.Pack).ToString();

            AnalyticsEvent start = AnalyticsEvents.LevelStart(At, GameKind.Sort, PlayMode.DailyProof, level, PackVersion.First, new AttemptIndex(1), LevelSet.Plain, grade);

            Assert.Equal(
                $$"""{"attempt_index":1,"client_time_s":1796000000,"event":"level_start","game":"sort","kind":"plan","level_id":"campaign-sort-0003","mode":"daily_proof","pack_version":1,"plan_grade":{"dead_end_permille":892,"min_free_capacity":1,"par":15,"spare_need":0},"seed":"{{seed}}","set":"plain"}""",
                Text(start));
        }

        [Fact]
        public void A_plain_level_graded_think_is_refused()
        {
            LevelRef level = Level("greybox-jam-1-a", "greybox-jam-1-a-0013");
            var think = new LevelGrade(PlanOf(peakPar: Option.Some(new CapacityCount(4))), Option.Some(new DeductionGrade.Graded(DeductionRung.D2, new StepCount(3))), LevelKind.Think);
            var plan = new LevelGrade(PlanOf(peakPar: Option.Some(new CapacityCount(4))), Option.None<DeductionGrade.Graded>(), LevelKind.Plan);

            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, level, PackVersion.First, new AttemptIndex(1), LevelSet.Plain, think));
            Assert.DoesNotContain("deduction_grade", Text(AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, level, PackVersion.First, new AttemptIndex(1), LevelSet.Clue, plan)), StringComparison.Ordinal);
        }

        [Fact]
        public void A_level_start_refuses_a_level_without_its_names_and_a_pack_version_or_an_attempt_without_its_number()
        {
            var grade = new LevelGrade(PlanOf(peakPar: Option.None<CapacityCount>()), Option.None<DeductionGrade.Graded>(), LevelKind.Plan);
            LevelRef named = Level("campaign-jam", "campaign-jam-0001");
            var unnamed = new LevelRef(default, default, named.Fingerprint);

            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, unnamed, PackVersion.First, new AttemptIndex(1), LevelSet.Plain, grade));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, named, PackVersion.First, default, LevelSet.Plain, grade));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, named, default, new AttemptIndex(1), LevelSet.Plain, grade));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttemptIndex(0));
        }

        [Fact]
        public void A_won_level_end_gives_its_result_moves_time_stars_spare_and_gold()
        {
            AnalyticsEvent end = AnalyticsEvents.LevelEnd(At, EndedBy.Won, new MoveCount(14), new ElapsedMs(83_250), new ParStars(3), SpareUse.Unused, new Gold(35));

            Assert.Equal(
                """{"client_time_s":1796000000,"ended_by":"won","event":"level_end","gold_earned":35,"moves":14,"par_stars":3,"result":"win","spare_used":false,"time_ms":83250}""",
                Text(end));
        }

        [Theory]
        [InlineData(EndedBy.Won, "won", "win", 1)]
        [InlineData(EndedBy.NoLegalMove, "no_legal_move", "fail", 0)]
        [InlineData(EndedBy.SlotsFull, "slots_full", "fail", 0)]
        [InlineData(EndedBy.Retry, "retry", "abandoned", 0)]
        [InlineData(EndedBy.Concede, "concede", "abandoned", 0)]
        [InlineData(EndedBy.Quit, "quit", "abandoned", 0)]
        public void How_an_attempt_ended_gives_its_result(EndedBy endedBy, string word, string result, int stars)
        {
            AnalyticsEvent end = AnalyticsEvents.LevelEnd(At, endedBy, new MoveCount(9), new ElapsedMs(0), new ParStars(stars), SpareUse.Used, new Gold(0));
            string starsText = stars.ToString(CultureInfo.InvariantCulture);

            Assert.Equal(
                $$"""{"client_time_s":1796000000,"ended_by":"{{word}}","event":"level_end","gold_earned":0,"moves":9,"par_stars":{{starsText}},"result":"{{result}}","spare_used":true,"time_ms":0}""",
                Text(end));
        }

        [Fact]
        public void A_win_earns_at_least_one_star()
        {
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelEnd(At, EndedBy.Won, new MoveCount(9), new ElapsedMs(10), new ParStars(0), SpareUse.Unused, new Gold(10)));
        }

        [Theory]
        [InlineData(EndedBy.NoLegalMove)]
        [InlineData(EndedBy.SlotsFull)]
        [InlineData(EndedBy.Retry)]
        [InlineData(EndedBy.Concede)]
        [InlineData(EndedBy.Quit)]
        public void Only_a_won_attempt_earns_stars(EndedBy endedBy)
        {
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.LevelEnd(At, endedBy, new MoveCount(9), new ElapsedMs(10), new ParStars(1), SpareUse.Unused, new Gold(0)));
        }

        [Fact]
        public void A_near_miss_fail_gives_the_moves_from_win_and_a_known_cause_its_losing_move()
        {
            AnalyticsEvent fail = AnalyticsEvents.FailDetail(
                At, new NearMiss.Yes(new MoveCount(3)), RewindReach.Winnable, FailKind.SlotsFull, Option.Some<FailCause>(new FailCause.Deduction(new MoveCount(2))), new PerMille(612));

            Assert.Equal(
                """{"cleared_permille":612,"client_time_s":1796000000,"event":"fail_detail","fail_cause":"deduction","fail_kind":"slots_full","losing_move_back":2,"moves_from_win":3,"near_miss":"yes","rewind_reach":"winnable"}""",
                Text(fail));
            Assert.Equal(
                """{"cleared_permille":999,"client_time_s":1796000000,"event":"fail_detail","fail_cause":"capacity","fail_kind":"slots_full","losing_move_back":1,"near_miss":"spare_unavailable","rewind_reach":"not_winnable"}""",
                Text(AnalyticsEvents.FailDetail(At, new NearMiss.SpareUnavailable(), RewindReach.NotWinnable, FailKind.SlotsFull, Option.Some<FailCause>(new FailCause.Capacity(new MoveCount(1))), new PerMille(999))));
        }

        [Fact]
        public void A_fail_leaves_out_what_it_does_not_know()
        {
            Assert.Equal(
                """{"cleared_permille":400,"client_time_s":1796000000,"event":"fail_detail","fail_kind":"slots_full","near_miss":"no","rewind_reach":"not_winnable"}""",
                Text(AnalyticsEvents.FailDetail(At, new NearMiss.No(), RewindReach.NotWinnable, FailKind.SlotsFull, Option.None<FailCause>(), new PerMille(400))));
            Assert.Equal(
                """{"cleared_permille":0,"client_time_s":1796000000,"event":"fail_detail","fail_cause":"unknown","fail_kind":"no_legal_move","near_miss":"unknown","rewind_reach":"unknown"}""",
                Text(AnalyticsEvents.FailDetail(
                    At, new NearMiss.Unknown(new NodeCount(10_001)), RewindReach.Unknown, FailKind.NoLegalMove, Option.Some<FailCause>(new FailCause.Unknown(new NodeCount(5))), new PerMille(0))));
        }

        [Fact]
        public void A_gold_option_shows_its_price_and_label_and_the_spare_is_named_for_its_game()
        {
            var price = new GoldPrice(new Gold(150), new RealMoneyLabel.GoldNotSold());

            Assert.Equal(
                """{"client_time_s":1796000000,"event":"offer_shown","gold_balance":200,"offer_type":"spare_slot","offers_shown_this_session":2,"price":150,"real_money_label":"gold_not_sold"}""",
                Text(AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.SpareForGold, Option.Some(price), new Gold(200), new OfferCount(2))));
            Assert.Equal(
                """{"client_time_s":1796000000,"event":"offer_shown","gold_balance":200,"offer_type":"spare_vial","offers_shown_this_session":2,"price":150,"real_money_label":"gold_not_sold"}""",
                Text(AnalyticsEvents.OfferShown(At, GameKind.Sort, PaidOption.SpareForGold, Option.Some(price), new Gold(200), new OfferCount(2))));
        }

        [Fact]
        public void An_ads_option_has_no_price()
        {
            Assert.Equal(
                """{"client_time_s":1796000000,"event":"offer_shown","gold_balance":20,"offer_type":"ad_rewind","offers_shown_this_session":1}""",
                Text(AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.AdForRewind, Option.None<GoldPrice>(), new Gold(20), new OfferCount(1))));
            Assert.Equal(
                """{"accepted":true,"client_time_s":1796000000,"event":"offer_result","gold_balance":20,"offer_type":"ad_spare","offers_shown_this_session":1}""",
                Text(AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.AdForSpare, Option.None<GoldPrice>(), new Gold(20), new OfferCount(1), new OfferChoice.Accepted())));
        }

        [Fact]
        public void An_offer_result_says_whether_it_was_taken_and_a_rewind_how_far_back()
        {
            var price = new GoldPrice(new Gold(50), new RealMoneyLabel.Shown(new Money(new CurrencyCode("USD"), 13)));

            Assert.Equal(
                """{"accepted":true,"client_time_s":1796000000,"event":"offer_result","gold_balance":200,"offer_type":"rewind","offers_shown_this_session":2,"price":50,"real_money_label":"USD 13","rewind_moves":3}""",
                Text(AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.RewindForGold, Option.Some(price), new Gold(200), new OfferCount(2), new OfferChoice.RewindAccepted(new MoveCount(3)))));
            Assert.Equal(
                """{"accepted":false,"client_time_s":1796000000,"event":"offer_result","gold_balance":200,"offer_type":"rewind","offers_shown_this_session":2,"price":50,"real_money_label":"USD 13"}""",
                Text(AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.RewindForGold, Option.Some(price), new Gold(200), new OfferCount(2), new OfferChoice.Declined())));
            Assert.Equal(
                """{"accepted":true,"client_time_s":1796000000,"event":"offer_result","gold_balance":20,"offer_type":"ad_rewind","offers_shown_this_session":1,"rewind_moves":5}""",
                Text(AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.AdForRewind, Option.None<GoldPrice>(), new Gold(20), new OfferCount(1), new OfferChoice.RewindAccepted(new MoveCount(5)))));
        }

        [Fact]
        public void A_price_goes_with_gold_options_only_and_a_length_with_rewinds_only()
        {
            Option<GoldPrice> price = Option.Some(new GoldPrice(new Gold(150), new RealMoneyLabel.GoldNotSold()));
            Option<GoldPrice> none = Option.None<GoldPrice>();
            var gold = new Gold(200);
            var screens = new OfferCount(1);

            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.AdForSpare, price, gold, screens));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.AdForRewind, price, gold, screens));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.SpareForGold, none, gold, screens));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.RewindForGold, none, gold, screens));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.RewindForGold, price, gold, screens, new OfferChoice.Accepted()));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.AdForRewind, none, gold, screens, new OfferChoice.Accepted()));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.SpareForGold, price, gold, screens, new OfferChoice.RewindAccepted(new MoveCount(2))));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.AdForSpare, none, gold, screens, new OfferChoice.RewindAccepted(new MoveCount(2))));
        }

        [Fact]
        public void An_offers_count_of_screens_includes_its_own()
        {
            var gold = new Gold(20);

            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, PaidOption.AdForSpare, Option.None<GoldPrice>(), gold, new OfferCount(0)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.OfferResult(At, GameKind.Jam, PaidOption.AdForSpare, Option.None<GoldPrice>(), gold, new OfferCount(0), new OfferChoice.Declined()));
        }

        [Fact]
        public void A_rewind_goes_back_one_to_the_engines_longest_rewind()
        {
            Assert.Equal(Attempt<LotState, Exit, ExitRejection>.MaxRewind, OfferChoice.LongestRewind);
            Assert.Equal(1, new OfferChoice.RewindAccepted(new MoveCount(1)).Moves.Value);
            Assert.Equal(5, new OfferChoice.RewindAccepted(new MoveCount(5)).Moves.Value);
            Assert.Throws<ArgumentOutOfRangeException>(() => new OfferChoice.RewindAccepted(new MoveCount(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new OfferChoice.RewindAccepted(new MoveCount(6)));
        }

        [Fact]
        public void The_survey_answer_comes_with_its_rate_and_no_answer_comes_at_a_rate_of_zero()
        {
            Assert.Equal(
                """{"answer":"didnt_know","client_time_s":1796000000,"event":"self_blame","survey_rate":1000}""",
                Text(AnalyticsEvents.SelfBlame(At, SelfBlameAnswer.DidntKnow, new PerMille(1000))));
            Assert.Equal(
                """{"answer":"my_mistake","client_time_s":1796000000,"event":"self_blame","survey_rate":100}""",
                Text(AnalyticsEvents.SelfBlame(At, SelfBlameAnswer.MyMistake, new PerMille(100))));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.SelfBlame(At, SelfBlameAnswer.Unfair, new PerMille(0)));
        }

        [Fact]
        public void Pencil_marks_and_insight_are_counted_per_attempt()
        {
            Assert.Equal("""{"client_time_s":1796000000,"count":7,"event":"pencil_marks"}""", Text(AnalyticsEvents.PencilMarks(At, new MarkCount(7))));
            Assert.Equal("""{"client_time_s":1796000000,"count":1,"event":"insight_used"}""", Text(AnalyticsEvents.InsightUsed(At, InsightUse.Used)));
            Assert.Equal("""{"client_time_s":1796000000,"count":0,"event":"insight_used"}""", Text(AnalyticsEvents.InsightUsed(At, InsightUse.NotUsed)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MarkCount(-1));
        }

        [Theory]
        [InlineData(GoldSource.Win, "win", 50)]
        [InlineData(GoldSource.Daily, "daily", 50)]
        [InlineData(GoldSource.Purchase, "purchase", 50)]
        [InlineData(GoldSource.TestGrant, "test_grant", 50)]
        [InlineData(GoldSource.Spare, "spare", -50)]
        [InlineData(GoldSource.Rewind, "rewind", -50)]
        [InlineData(GoldSource.Skin, "skin", -50)]
        public void A_gold_change_is_signed_by_its_source(GoldSource source, string word, int amount)
        {
            string amountText = amount.ToString(CultureInfo.InvariantCulture);

            Assert.Equal(
                $$"""{"amount":{{amountText}},"balance":150,"client_time_s":1796000000,"event":"gold_change","source":"{{word}}"}""",
                Text(AnalyticsEvents.GoldChange(At, source, amount: new Gold(50), balance: new Gold(150))));
        }

        [Fact]
        public void A_rewarded_ad_gives_its_grant_and_the_caps_with_it_counted()
        {
            var caps = new RewardedAdCapState(FirstGame: FirstGame.Completed, ThisAttempt: new AdCount(1), ThisSession: new AdCount(2), ThisUtcDay: new AdCount(3));

            Assert.Equal(
                """{"ads_this_attempt":1,"ads_this_session":2,"ads_this_utc_day":3,"client_time_s":1796000000,"event":"ad_rewarded","first_game":"completed","grant":"spare"}""",
                Text(AnalyticsEvents.AdRewarded(At, AdGrant.Spare, caps)));
        }

        [Fact]
        public void An_ad_that_gave_a_life_counts_for_the_session_and_the_day_and_for_no_attempt()
        {
            Assert.Equal(
                """{"ads_this_attempt":0,"ads_this_session":2,"ads_this_utc_day":3,"client_time_s":1796000000,"event":"ad_rewarded","first_game":"completed","grant":"life"}""",
                Text(AnalyticsEvents.AdRewarded(At, AdGrant.Life, Caps(FirstGame.Completed, 0, 2, 3))));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Life, Caps(FirstGame.Completed, 1, 2, 3)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Life, Caps(FirstGame.Completed, 0, 0, 3)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Life, Caps(FirstGame.Completed, 0, 2, 0)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Life, Caps(FirstGame.InProgress, 0, 2, 3)));
        }

        [Fact]
        public void A_rewarded_ad_comes_after_the_first_game_with_itself_counted()
        {
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Spare, Caps(FirstGame.InProgress, 1, 1, 1)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Spare, Caps(FirstGame.Completed, 0, 1, 1)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Spare, Caps(FirstGame.Completed, 1, 0, 1)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Spare, Caps(FirstGame.Completed, 1, 1, 0)));
            Assert.Equal(EventName.AdRewarded, AnalyticsEvents.AdRewarded(At, AdGrant.Rewind, Caps(FirstGame.Completed, 1, 1, 1)).Name);
        }

        [Fact]
        public void A_purchase_names_its_product_and_its_base_price_and_one_of_remove_ads_has_an_event_of_its_own_beside_it()
        {
            var price = new Money(new CurrencyCode("USD"), 499);

            Assert.Equal(
                """{"client_time_s":1796000000,"event":"iap_purchase","product":"remove_ads","real_money_price":"USD 499"}""",
                Text(AnalyticsEvents.IapPurchase(At, new ProductId("remove_ads"), price)));
            Assert.Equal(
                """{"client_time_s":1796000000,"event":"remove_ads_purchased","real_money_price":"USD 499"}""",
                Text(AnalyticsEvents.RemoveAdsPurchased(At, price)));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.IapPurchase(At, default, price));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.IapPurchase(At, new ProductId("remove_ads"), default));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.RemoveAdsPurchased(At, default));
        }

        [Fact]
        public void The_first_interstitial_says_which_level_it_followed_and_counts_itself_for_the_day()
        {
            LevelId level = Level("campaign-jam", "campaign-jam-0024").Level;

            Assert.Equal(
                """{"client_time_s":1796000000,"event":"interstitial_shown","interstitials_this_utc_day":1,"level_id":"campaign-jam-0024","mode":"campaign","rewarded_ads_this_utc_day":2}""",
                Text(AnalyticsEvents.InterstitialShown(At, PlayMode.Campaign, level, CapsOfAnInterstitial(today: 0, Option.None<SinceLastInterstitial>()))));
            Assert.Throws<ArgumentException>(() =>
                AnalyticsEvents.InterstitialShown(At, PlayMode.Campaign, default, CapsOfAnInterstitial(today: 0, Option.None<SinceLastInterstitial>())));
        }

        [Fact]
        public void A_later_interstitial_says_how_long_ago_the_one_before_was_and_nothing_of_the_other_times()
        {
            LevelId level = Level("campaign-jam", "campaign-jam-0024").Level;
            var last = new SinceLastInterstitial(new Duration(301), new WonLevelCount(4));

            Assert.Equal(
                """{"client_time_s":1796000000,"event":"interstitial_shown","interstitials_this_utc_day":3,"level_id":"campaign-jam-0024","mode":"campaign","rewarded_ads_this_utc_day":2,"seconds_since_last":301,"won_levels_since_last":4}""",
                Text(AnalyticsEvents.InterstitialShown(At, PlayMode.Campaign, level, CapsOfAnInterstitial(today: 2, Option.Some(last)))));
        }

        [Fact]
        public void An_error_says_its_type_its_build_and_a_hash_that_the_same_trace_has_again()
        {
            BuildName build = Parsed(BuildName.Parse("1.0.0-da93f55"));
            ErrorType type = Parsed(ErrorType.Parse("NullReferenceException"));
            string hash = JsonWriter.Fingerprint(new JsonString("Lot.Draw ()\nLot.Update ()"));

            Assert.Equal(
                $$"""{"build":"1.0.0-da93f55","client_time_s":1796000000,"error_type":"NullReferenceException","event":"game_error","stack_hash":"{{hash}}"}""",
                Text(AnalyticsEvents.GameError(At, type, "Lot.Draw ()\nLot.Update ()", build)));
            Assert.NotEqual(Text(AnalyticsEvents.GameError(At, type, "Lot.Draw ()", build)), Text(AnalyticsEvents.GameError(At, type, "Lot.Update ()", build)));
            Assert.Contains(hash, Text(AnalyticsEvents.GameError(At, type, "Lot.Draw ()\n\ud83dLot.Update ()", build)), StringComparison.Ordinal);
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.GameError(At, default, "Lot.Draw ()", build));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.GameError(At, type, "Lot.Draw ()", default));
        }

        [Theory]
        [InlineData("NullReferenceException", true)]
        [InlineData("CoveredLot.Core.Faults`1+Inner_2", true)]
        [InlineData("", false)]
        [InlineData("Object reference not set to an instance of an object", false)]
        [InlineData("IOException: Disk full", false)]
        public void An_error_type_is_a_name_and_never_a_message(string text, bool isOne)
        {
            Assert.Equal(isOne ? Option.Some(text) : Option.None<string>(), ErrorType.Parse(text).TryGet(out ErrorType type) ? Option.Some(type.Text) : Option.None<string>());
        }

        [Fact]
        public void A_value_outside_its_closed_set_is_refused()
        {
            var grade = new LevelGrade(PlanOf(peakPar: Option.None<CapacityCount>()), Option.None<DeductionGrade.Graded>(), LevelKind.Plan);
            LevelRef level = Level("campaign-jam", "campaign-jam-0001");

            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.LevelStart(At, (GameKind)9, PlayMode.Campaign, level, PackVersion.First, new AttemptIndex(1), LevelSet.Plain, grade));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, (PlayMode)9, level, PackVersion.First, new AttemptIndex(1), LevelSet.Plain, grade));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.LevelStart(At, GameKind.Jam, PlayMode.Campaign, level, PackVersion.First, new AttemptIndex(1), (LevelSet)9, grade));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.LevelEnd(At, (EndedBy)9, new MoveCount(1), new ElapsedMs(1), new ParStars(0), SpareUse.Unused, new Gold(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.LevelEnd(At, EndedBy.Won, new MoveCount(1), new ElapsedMs(1), new ParStars(1), (SpareUse)9, new Gold(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.FailDetail(At, new NearMiss.No(), (RewindReach)9, FailKind.SlotsFull, Option.None<FailCause>(), new PerMille(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.FailDetail(At, new NearMiss.No(), RewindReach.Winnable, (FailKind)9, Option.None<FailCause>(), new PerMille(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.OfferShown(At, GameKind.Jam, (PaidOption)9, Option.None<GoldPrice>(), new Gold(0), new OfferCount(1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.OfferShown(At, (GameKind)9, PaidOption.SpareForGold, Option.None<GoldPrice>(), new Gold(0), new OfferCount(1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.SelfBlame(At, (SelfBlameAnswer)9, new PerMille(1000)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.InsightUsed(At, (InsightUse)9));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.GoldChange(At, (GoldSource)9, amount: new Gold(1), balance: new Gold(1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.AdRewarded(At, (AdGrant)9, Caps(FirstGame.Completed, 1, 1, 1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsEvents.AdRewarded(At, AdGrant.Rewind, Caps((FirstGame)9, 1, 1, 1)));
        }

        [Fact]
        public void Stars_and_attempts_keep_to_their_ranges()
        {
            Assert.Equal(3, ParStars.Most);
            Assert.Throws<ArgumentOutOfRangeException>(() => new ParStars(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ParStars(4));
            Assert.Equal(0, new ParStars(0).Value);
            Assert.Equal(1, new AttemptIndex(1).Value);
        }

        private static string Text(AnalyticsEvent analyticsEvent) => JsonWriter.Canonical(analyticsEvent.Json);

        private static RewardedAdCapState Caps(FirstGame firstGame, int attempt, int session, int day) =>
            new RewardedAdCapState(FirstGame: firstGame, ThisAttempt: new AdCount(attempt), ThisSession: new AdCount(session), ThisUtcDay: new AdCount(day));

        private static InterstitialCapState CapsOfAnInterstitial(int today, Option<SinceLastInterstitial> last) => new InterstitialCapState(
            SinceAccountCreated: Option.None<Duration>(), SinceFirstLaunch: Duration.FromDays(9), LastInterstitial: last,
            SinceLastPurchase: Option.Some(Duration.FromDays(8)), SinceLastRewardedAd: Option.Some(Duration.FromMinutes(6)),
            InterstitialsThisUtcDay: new InterstitialCount(today), RewardedAdsThisUtcDay: new AdCount(2));

        private static PlanGrade PlanOf(Option<CapacityCount> peakPar) =>
            new PlanGrade(Par: new MoveCount(15), DeadEnd: new PerMille(892), SpareNeed: new CapacityCount(0), MinFreeCapacity: new CapacityCount(1), PeakPar: peakPar);

        private static LevelRef Level(string pack, string id) =>
            new LevelRef(Parsed(PackId.Parse(pack)), Parsed(LevelId.Parse(id)), LevelFingerprint.OfText(id));

        private static T Parsed<T>(Option<T> option) => option.TryGet(out T? value) ? value : throw new ArgumentException("Did not parse.", nameof(option));
    }
}
