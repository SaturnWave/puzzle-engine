using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PuzzleCore.Play;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleMeta;
using SharedClient.Analytics;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The analytics schema's words (shared-design.md §5): every value of each closed set has one, pinned here as the
    /// contract the analysis reads, lower case with underscores and distinct within its set.
    /// </summary>
    public sealed class EventWordsTests
    {
        private static readonly Regex SnakeCase = new Regex("^[a-z][a-z0-9]*(_[a-z0-9]+)*$", RegexOptions.CultureInvariant);

        [Fact]
        public void Every_event_has_its_pinned_name()
        {
            Assert.Equal(
                new[]
                {
                    "session_start", "session_end", "level_start", "level_end", "fail_detail", "stall", "offer_shown", "offer_result",
                    "self_blame", "pencil_marks", "insight_used", "gold_change", "ad_rewarded", "iap_purchase", "interstitial_shown",
                    "remove_ads_purchased", "game_error",
                },
                Enum.GetValues<EventName>().Select(EventWords.Of));
        }

        [Fact]
        public void Every_closed_value_has_its_pinned_word()
        {
            Assert.Equal(new[] { "sort", "jam" }, Enum.GetValues<GameKind>().Select(EventWords.Of));
            Assert.Equal(new[] { "campaign", "daily_proof", "competitive", "casebook", "weekly_twist", "siege" }, Enum.GetValues<PlayMode>().Select(EventWords.Of));
            Assert.Equal(new[] { "plan", "think" }, Enum.GetValues<LevelKind>().Select(EventWords.Of));
            Assert.Equal(new[] { "clue", "plain" }, Enum.GetValues<LevelSet>().Select(EventWords.Of));
            Assert.Equal(new[] { "won", "no_legal_move", "slots_full", "retry", "concede", "quit" }, Enum.GetValues<EndedBy>().Select(EventWords.Of));
            Assert.Equal(new[] { "win", "fail", "fail", "abandoned", "abandoned", "abandoned" }, Enum.GetValues<EndedBy>().Select(EventWords.ResultOf));
            Assert.Equal(new[] { "winnable", "not_winnable", "unknown" }, Enum.GetValues<RewindReach>().Select(EventWords.Of));
            Assert.Equal(new[] { "no_legal_move", "slots_full" }, Enum.GetValues<FailKind>().Select(EventWords.Of));
            Assert.Equal(new[] { "my_mistake", "unfair", "didnt_know" }, Enum.GetValues<SelfBlameAnswer>().Select(EventWords.Of));
            Assert.Equal(new[] { "win", "daily", "spare", "rewind", "purchase", "test_grant", "skin" }, Enum.GetValues<GoldSource>().Select(EventWords.Of));
            Assert.Equal(new[] { "spare", "rewind", "life" }, Enum.GetValues<AdGrant>().Select(EventWords.Of));
            Assert.Equal(new[] { "in_progress", "completed" }, Enum.GetValues<FirstGame>().Select(EventWords.Of));
            Assert.Equal(new[] { "spare_vial", "rewind", "ad_spare", "ad_rewind" }, Enum.GetValues<PaidOption>().Select(option => EventWords.Of(option, GameKind.Sort)));
            Assert.Equal(new[] { "spare_slot", "rewind", "ad_spare", "ad_rewind" }, Enum.GetValues<PaidOption>().Select(option => EventWords.Of(option, GameKind.Jam)));
        }

        [Fact]
        public void The_closed_families_have_their_pinned_words()
        {
            Assert.Equal("yes", EventWords.Of(new NearMiss.Yes(new MoveCount(1))));
            Assert.Equal("no", EventWords.Of(new NearMiss.No()));
            Assert.Equal("spare_unavailable", EventWords.Of(new NearMiss.SpareUnavailable()));
            Assert.Equal("unknown", EventWords.Of(new NearMiss.Unknown(new NodeCount(1))));
            Assert.Equal("capacity", EventWords.Of(new FailCause.Capacity(new MoveCount(1))));
            Assert.Equal("deduction", EventWords.Of(new FailCause.Deduction(new MoveCount(1))));
            Assert.Equal("unknown", EventWords.Of(new FailCause.Unknown(new NodeCount(1))));
            Assert.Equal("gold_not_sold", EventWords.Of(new RealMoneyLabel.GoldNotSold()));
            Assert.Equal("EUR 0", EventWords.Of(new RealMoneyLabel.Shown(new Money(new CurrencyCode("EUR"), 0))));
            Assert.Equal("JPY 12345678901", EventWords.Of(new RealMoneyLabel.Shown(new Money(new CurrencyCode("JPY"), 12_345_678_901))));
        }

        [Fact]
        public void The_words_are_snake_case_and_distinct_within_their_set()
        {
            var sets = new List<IReadOnlyList<string>>
            {
                Enum.GetValues<EventName>().Select(EventWords.Of).ToList(),
                Enum.GetValues<GameKind>().Select(EventWords.Of).ToList(),
                Enum.GetValues<PlayMode>().Select(EventWords.Of).ToList(),
                Enum.GetValues<LevelKind>().Select(EventWords.Of).ToList(),
                Enum.GetValues<LevelSet>().Select(EventWords.Of).ToList(),
                Enum.GetValues<EndedBy>().Select(EventWords.Of).ToList(),
                Enum.GetValues<RewindReach>().Select(EventWords.Of).ToList(),
                Enum.GetValues<FailKind>().Select(EventWords.Of).ToList(),
                Enum.GetValues<SelfBlameAnswer>().Select(EventWords.Of).ToList(),
                Enum.GetValues<GoldSource>().Select(EventWords.Of).ToList(),
                Enum.GetValues<AdGrant>().Select(EventWords.Of).ToList(),
                Enum.GetValues<FirstGame>().Select(EventWords.Of).ToList(),
                Enum.GetValues<PaidOption>().Select(option => EventWords.Of(option, GameKind.Jam)).ToList(),
            };

            foreach (IReadOnlyList<string> words in sets)
            {
                Assert.All(words, word => Assert.Matches(SnakeCase, word));
                Assert.Equal(words.Count, words.Distinct(StringComparer.Ordinal).Count());
            }
        }

        [Fact]
        public void A_games_word_names_it_back_and_no_other_word_names_a_game()
        {
            foreach (GameKind game in Enum.GetValues<GameKind>())
            {
                Assert.Equal(Option.Some(game), EventWords.GameNamed(EventWords.Of(game)));
            }

            Assert.False(EventWords.GameNamed("Jam").HasValue);
            Assert.False(EventWords.GameNamed(string.Empty).HasValue);
        }

        [Fact]
        public void An_unknown_value_has_no_word()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => EventWords.Of((EventName)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => EventWords.ResultOf((EndedBy)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => EventWords.Of((LevelKind)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => EventWords.Of(PaidOption.SpareForGold, (GameKind)99));
        }
    }
}
