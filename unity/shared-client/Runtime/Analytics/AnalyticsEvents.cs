#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleCore.Json;
using PuzzleCore.Packs;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleMeta;

namespace SharedClient.Analytics
{
    /// <summary>
    /// Builds the analytics events of both games (shared-design.md §5), each with the fields the schema gives it, in the
    /// schema's words (<see cref="EventWords"/>). The game reads the clock and passes the moment; the package never does.
    /// A field that does not apply is left out, never written as null, and a value that has no place in its event is
    /// refused with an ArgumentException: a price on an ad's option or none on a gold option, a win without a star or stars
    /// on an attempt that was not won, a rewind's length on a spare, a survey answer at a rate of zero, a count that should
    /// include the screen or the ad it comes with and does not, a rewarded ad in the player's first game, a plain level
    /// graded Think.
    /// </summary>
    public static class AnalyticsEvents
    {
        /// <summary>A game session started (Q44).</summary>
        public static AnalyticsEvent SessionStart(UtcInstant at) => Build(EventName.SessionStart, at);

        /// <summary>A game session ended, with the gold earned and spent in it. Build it with named arguments: both are gold.</summary>
        public static AnalyticsEvent SessionEnd(UtcInstant at, Gold goldEarned, Gold goldSpent) =>
            Build(EventName.SessionEnd, at, Whole("gold_earned", goldEarned.Value), Whole("gold_spent", goldSpent.Value));

        /// <summary>
        /// An attempt at a level of <paramref name="game"/> started. level_id is the level's own id; pack_version is the version
        /// of the pack that it is played from, as an update may put another board under the same id; seed is its pack's seed
        /// (<see cref="Seed.ForPack"/>), as a decimal string, since JSON numbers cannot hold every seed; plan_grade and
        /// deduction_grade are the level's grades as its presentation file gives them, deduction_grade on a Think level only,
        /// which is never a plain one.
        /// </summary>
        public static AnalyticsEvent LevelStart(
            UtcInstant at, GameKind game, PlayMode mode, LevelRef level, PackVersion packVersion, AttemptIndex attempt, LevelSet set, LevelGrade grade)
        {
            if (level.Pack == default || level.Level == default)
            {
                throw new ArgumentException("An attempt's start names its level and pack.", nameof(level));
            }

            if (packVersion.Value < 1)
            {
                throw new ArgumentException("A pack's versions are numbered from 1.", nameof(packVersion));
            }

            if (attempt.Value < 1)
            {
                throw new ArgumentException("Attempts are numbered from 1.", nameof(attempt));
            }

            if (set == LevelSet.Plain && grade.Kind == LevelKind.Think)
            {
                throw new ArgumentException("A plain level has nothing to deduce, so it is never graded Think.", nameof(grade));
            }

            var fields = new List<JsonMember>
            {
                Text("game", EventWords.Of(game)),
                Text("mode", EventWords.Of(mode)),
                Text("level_id", level.Level.Value),
                Whole("pack_version", packVersion.Value),
                Text("seed", Seed.ForPack(level.Pack).ToString()),
                Whole("attempt_index", attempt.Value),
                Text("set", EventWords.Of(set)),
                Text("kind", EventWords.Of(grade.Kind)),
                new JsonMember("plan_grade", PlanGradeJson(grade.Plan)),
            };
            if (grade.Deduction.TryGet(out DeductionGrade.Graded? deduction))
            {
                fields.Add(new JsonMember("deduction_grade", DeductionGradeJson(deduction)));
            }

            return Build(EventName.LevelStart, at, fields);
        }

        /// <summary>
        /// An attempt ended: how (ended_by, which gives its result), its moves, its time in milliseconds, its par stars (1 to
        /// 3 on a win, which always earns one, and 0 otherwise), whether its spare was used, and the gold it earned.
        /// </summary>
        public static AnalyticsEvent LevelEnd(UtcInstant at, EndedBy endedBy, MoveCount moves, ElapsedMs time, ParStars stars, SpareUse spare, Gold goldEarned)
        {
            string result = EventWords.ResultOf(endedBy);
            bool isWon = endedBy == EndedBy.Won;
            if (isWon != (stars.Value > 0))
            {
                throw new ArgumentException("A win earns 1 to 3 par stars, and only a win earns any.", nameof(stars));
            }

            return Build(
                EventName.LevelEnd,
                at,
                Text("result", result),
                Text("ended_by", EventWords.Of(endedBy)),
                Whole("moves", moves.Value),
                Whole("time_ms", time.Value),
                Whole("par_stars", stars.Value),
                YesNo("spare_used", IsUsed(spare)),
                Whole("gold_earned", goldEarned.Value));
        }

        /// <summary>
        /// A fail: the near miss (with moves_from_win on yes), the rewind reach, the fail kind, the fail cause when the game
        /// worked it out (with losing_move_back unless the cause is unknown), and the share cleared, rounded down.
        /// </summary>
        public static AnalyticsEvent FailDetail(UtcInstant at, NearMiss nearMiss, RewindReach rewindReach, FailKind failKind, Option<FailCause> cause, PerMille cleared)
        {
            var fields = new List<JsonMember> { Text("near_miss", EventWords.Of(nearMiss)) };
            if (nearMiss is NearMiss.Yes yes)
            {
                fields.Add(Whole("moves_from_win", yes.MovesFromWin.Value));
            }

            fields.Add(Text("rewind_reach", EventWords.Of(rewindReach)));
            fields.Add(Text("fail_kind", EventWords.Of(failKind)));
            if (cause.TryGet(out FailCause? known))
            {
                fields.Add(Text("fail_cause", EventWords.Of(known)));
                if (LosingMoveBackOf(known).TryGet(out MoveCount back))
                {
                    fields.Add(Whole("losing_move_back", back.Value));
                }
            }

            fields.Add(Whole("cleared_permille", cleared.Value));
            return Build(EventName.FailDetail, at, fields);
        }

        /// <summary>The player has been idle over 20 seconds with legal moves left (§5).</summary>
        public static AnalyticsEvent Stall(UtcInstant at) => Build(EventName.Stall, at);

        /// <summary>
        /// One paid option of a fail screen in <paramref name="game"/>, shown: its type (the spare's is the game's), its
        /// price and real-money label (gold options only), the wallet as the screen shows it, and the fail screens of this
        /// game session, this one counted.
        /// </summary>
        public static AnalyticsEvent OfferShown(UtcInstant at, GameKind game, PaidOption option, Option<GoldPrice> price, Gold balance, OfferCount screensThisSession) =>
            Build(EventName.OfferShown, at, OfferFields(game, option, price, balance, screensThisSession));

        /// <summary>
        /// What the player did with one paid option of a fail screen: the fields of <see cref="OfferShown"/>, then
        /// accepted, and rewind_moves when a rewind was taken.
        /// </summary>
        public static AnalyticsEvent OfferResult(UtcInstant at, GameKind game, PaidOption option, Option<GoldPrice> price, Gold balance, OfferCount screensThisSession, OfferChoice choice)
        {
            List<JsonMember> fields = OfferFields(game, option, price, balance, screensThisSession);
            switch (choice)
            {
                case OfferChoice.Declined:
                    fields.Add(YesNo("accepted", false));
                    break;
                case OfferChoice.Accepted when GrantsRewind(option):
                    throw new ArgumentException("A rewind taken says how many moves it went back.", nameof(choice));
                case OfferChoice.Accepted:
                    fields.Add(YesNo("accepted", true));
                    break;
                case OfferChoice.RewindAccepted when !GrantsRewind(option):
                    throw new ArgumentException("Only a rewind is taken with a length.", nameof(choice));
                case OfferChoice.RewindAccepted rewind:
                    fields.Add(YesNo("accepted", true));
                    fields.Add(Whole("rewind_moves", rewind.Moves.Value));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(choice), choice, "Unknown offer choice: the family is closed.");
            }

            return Build(EventName.OfferResult, at, fields);
        }

        /// <summary>The answer to the fail survey, and the share of fails that show the survey, in per mille (1000 is every fail).</summary>
        public static AnalyticsEvent SelfBlame(UtcInstant at, SelfBlameAnswer answer, PerMille surveyRate)
        {
            if (surveyRate.Value == 0)
            {
                throw new ArgumentException("An answer comes from a survey that shows.", nameof(surveyRate));
            }

            return Build(EventName.SelfBlame, at, Text("answer", EventWords.Of(answer)), Whole("survey_rate", surveyRate.Value));
        }

        /// <summary>The pencil marks placed in the attempt.</summary>
        public static AnalyticsEvent PencilMarks(UtcInstant at, MarkCount marks) => Build(EventName.PencilMarks, at, Whole("count", marks.Value));

        /// <summary>Whether the level's Insight was used in the attempt, as a count of 0 or 1.</summary>
        public static AnalyticsEvent InsightUsed(UtcInstant at, InsightUse use) => Build(EventName.InsightUsed, at, Whole("count", CountOf(use)));

        /// <summary>
        /// Gold came in or went out: the source, the amount, signed by the source (a spare or a rewind spends), and the
        /// balance after it. Build it with named arguments: the amount and the balance are both gold.
        /// </summary>
        public static AnalyticsEvent GoldChange(UtcInstant at, GoldSource source, Gold amount, Gold balance) =>
            Build(EventName.GoldChange, at, Text("source", EventWords.Of(source)), Whole("amount", Signed(source, amount)), Whole("balance", balance.Value));

        /// <summary>
        /// A rewarded ad paid out: its grant, and the ad caps with this ad counted: the first game's state, which is over
        /// (K24 offers no rewarded ad before), and the ads of the attempt, the game session and the UTC day, each at least
        /// this one. A life is granted outside any attempt, so its caps have no ad of one.
        /// </summary>
        public static AnalyticsEvent AdRewarded(UtcInstant at, AdGrant grant, RewardedAdCapState caps)
        {
            if (caps.FirstGame != FirstGame.Completed && caps.FirstGame != FirstGame.InProgress)
            {
                throw new ArgumentOutOfRangeException(nameof(caps), caps.FirstGame, "Unknown first-game state.");
            }

            if (caps.FirstGame == FirstGame.InProgress)
            {
                throw new ArgumentException("No rewarded ad is offered in the player's first game (K24).", nameof(caps));
            }

            bool attemptAgrees = grant == AdGrant.Life ? caps.ThisAttempt.Value == 0 : caps.ThisAttempt.Value >= 1;
            if (!attemptAgrees || caps.ThisSession.Value < 1 || caps.ThisUtcDay.Value < 1)
            {
                throw new ArgumentException("The ad caps come with this ad counted.", nameof(caps));
            }

            return Build(
                EventName.AdRewarded,
                at,
                Text("grant", EventWords.Of(grant)),
                Text("first_game", EventWords.Of(caps.FirstGame)),
                Whole("ads_this_attempt", caps.ThisAttempt.Value),
                Whole("ads_this_session", caps.ThisSession.Value),
                Whole("ads_this_utc_day", caps.ThisUtcDay.Value));
        }

        /// <summary>
        /// The player paid for a product of the store's: its id there, and its base price, from which the store makes the one of
        /// each country. What the player paid in their own currency is not said.
        /// </summary>
        public static AnalyticsEvent IapPurchase(UtcInstant at, ProductId product, Money basePrice)
        {
            if (product == default)
            {
                throw new ArgumentException("A purchase names its product.", nameof(product));
            }

            return Build(EventName.IapPurchase, at, Text("product", product.Value), Text("real_money_price", PriceText(basePrice)));
        }

        /// <summary>The player paid for Remove Ads, at this base price. The event stands beside the purchase's own.</summary>
        public static AnalyticsEvent RemoveAdsPurchased(UtcInstant at, Money basePrice) =>
            Build(EventName.RemoveAdsPurchased, at, Text("real_money_price", PriceText(basePrice)));

        /// <summary>
        /// An interstitial covered the game after a level: the level, its mode, and how often such ads come. That is the UTC
        /// day's interstitials with this one counted, the rewarded ads watched that day and, unless this one is the player's
        /// first, the seconds and the won levels since the one before. The other times of the cap state are left out: when an
        /// interstitial shows, each of them is past its limit.
        /// </summary>
        /// <param name="caps">The cap state that the rules let this one through with (<see cref="Interstitials.After"/>), so without it.</param>
        public static AnalyticsEvent InterstitialShown(UtcInstant at, PlayMode mode, LevelId level, InterstitialCapState caps)
        {
            if (level == default)
            {
                throw new ArgumentException("An interstitial names the level it follows.", nameof(level));
            }

            var fields = new List<JsonMember>
            {
                Text("mode", EventWords.Of(mode)),
                Text("level_id", level.Value),
                Whole("interstitials_this_utc_day", caps.InterstitialsThisUtcDay.Value + 1L),
                Whole("rewarded_ads_this_utc_day", caps.RewardedAdsThisUtcDay.Value),
            };
            if (caps.LastInterstitial.TryGet(out SinceLastInterstitial? last))
            {
                fields.Add(Whole("seconds_since_last", last.Elapsed.Seconds));
                fields.Add(Whole("won_levels_since_last", last.WonLevels.Value));
            }

            return Build(EventName.InterstitialShown, at, fields);
        }

        /// <summary>
        /// The game met an exception that nothing caught: its type, the build, and a hash of the stack trace, by which two of the
        /// same are known. Neither the trace nor the message is in the event: a message may hold anything.
        /// </summary>
        public static AnalyticsEvent GameError(UtcInstant at, ErrorType type, string stackTrace, BuildName build)
        {
            if (type.IsDefault || build.IsDefault)
            {
                throw new ArgumentException("An error names its type and its build; a default value names none.");
            }

            return Build(EventName.GameError, at, Text("error_type", type.Text), Text("stack_hash", HashOf(stackTrace)), Text("build", build.Text));
        }

        private static List<JsonMember> OfferFields(GameKind game, PaidOption option, Option<GoldPrice> price, Gold balance, OfferCount screensThisSession)
        {
            if (screensThisSession.Value < 1)
            {
                throw new ArgumentException("The fail screens of the session count the one the option is on.", nameof(screensThisSession));
            }

            var fields = new List<JsonMember> { Text("offer_type", EventWords.Of(option, game)) };
            bool isForGold = IsForGold(option);
            if (price.TryGet(out GoldPrice? shown))
            {
                if (!isForGold)
                {
                    throw new ArgumentException("An ad's option has no gold price.", nameof(price));
                }

                fields.Add(Whole("price", shown.Gold.Value));
                fields.Add(Text("real_money_label", EventWords.Of(shown.Label)));
            }
            else if (isForGold)
            {
                throw new ArgumentException("A gold option shows its price.", nameof(price));
            }

            fields.Add(Whole("gold_balance", balance.Value));
            fields.Add(Whole("offers_shown_this_session", screensThisSession.Value));
            return fields;
        }

        private static JsonObject PlanGradeJson(PlanGrade plan)
        {
            var members = new List<JsonMember>
            {
                Whole("par", plan.Par.Value),
                Whole("dead_end_permille", plan.DeadEnd.Value),
                Whole("spare_need", plan.SpareNeed.Value),
                Whole("min_free_capacity", plan.MinFreeCapacity.Value),
            };
            if (plan.PeakPar.TryGet(out CapacityCount peakPar))
            {
                members.Add(Whole("peak_par", peakPar.Value));
            }

            return new JsonObject(members);
        }

        private static JsonObject DeductionGradeJson(DeductionGrade.Graded deduction) =>
            new JsonObject(new[] { Text("rung", ContractNames.Of(deduction.Rung)), Whole("steps", deduction.Steps.Value) });

        private static Option<MoveCount> LosingMoveBackOf(FailCause cause) => cause switch
        {
            FailCause.Capacity capacity => Option.Some(capacity.LosingMoveBack),
            FailCause.Deduction deduction => Option.Some(deduction.LosingMoveBack),
            _ => Option.None<MoveCount>(),
        };

        private static string PriceText(Money price) =>
            price == default ? throw new ArgumentException("A price is in a named currency.", nameof(price)) : EventWords.Of(price);

        /// <summary>The lower-case hex SHA-256 of the trace, but for halves of surrogate pairs, which no JSON text may hold alone.</summary>
        private static string HashOf(string stackTrace) =>
            JsonWriter.Fingerprint(new JsonString(new string(stackTrace.Where(character => !char.IsSurrogate(character)).ToArray())));

        private static bool IsForGold(PaidOption option) => option switch
        {
            PaidOption.SpareForGold => true,
            PaidOption.RewindForGold => true,
            PaidOption.AdForSpare => false,
            PaidOption.AdForRewind => false,
            _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown paid option."),
        };

        private static bool GrantsRewind(PaidOption option) => option switch
        {
            PaidOption.SpareForGold => false,
            PaidOption.RewindForGold => true,
            PaidOption.AdForSpare => false,
            PaidOption.AdForRewind => true,
            _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown paid option."),
        };

        private static bool IsUsed(SpareUse spare) => spare switch
        {
            SpareUse.Unused => false,
            SpareUse.Used => true,
            _ => throw new ArgumentOutOfRangeException(nameof(spare), spare, "Unknown spare use."),
        };

        private static int CountOf(InsightUse use) => use switch
        {
            InsightUse.NotUsed => 0,
            InsightUse.Used => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(use), use, "Unknown Insight use."),
        };

        private static long Signed(GoldSource source, Gold amount) => source switch
        {
            GoldSource.Win => amount.Value,
            GoldSource.Daily => amount.Value,
            GoldSource.Purchase => amount.Value,
            GoldSource.TestGrant => amount.Value,
            GoldSource.Spare => -(long)amount.Value,
            GoldSource.Rewind => -(long)amount.Value,
            GoldSource.Skin => -(long)amount.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown gold source."),
        };

        private static AnalyticsEvent Build(EventName name, UtcInstant at, params JsonMember[] fields) => new AnalyticsEvent(name, at, fields);

        private static AnalyticsEvent Build(EventName name, UtcInstant at, List<JsonMember> fields) => new AnalyticsEvent(name, at, fields);

        private static JsonMember Text(string name, string value) => new JsonMember(name, new JsonString(value));

        private static JsonMember Whole(string name, long value) => new JsonMember(name, new JsonInteger(value));

        private static JsonMember YesNo(string name, bool value) => new JsonMember(name, value ? JsonBoolean.True : JsonBoolean.False);
    }
}
