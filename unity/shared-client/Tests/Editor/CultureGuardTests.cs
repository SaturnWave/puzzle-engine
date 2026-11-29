#nullable enable
using System;
using System.Globalization;
using NUnit.Framework;

namespace SharedClient.Tests
{
    /// <summary>
    /// The package's culture guard, with the two tests each game's checks look for in every test assembly of a run: the
    /// tests run under the culture PUZZLE_TEST_CULTURE names, which the name test reads itself and writes to its output
    /// ("culture under test: tr-TR"), the only place a test report records it; and that culture breaks at least one
    /// invariant assumption inside the runtime that runs them. A lost or misspelt variable therefore fails loudly.
    /// </summary>
    public sealed class CultureGuardTests
    {
        /// <summary>What the name test writes before the culture's name; the games' checks read the same text.</summary>
        private const string CultureLinePrefix = "culture under test: ";

        [Test]
        public void The_tests_run_under_the_culture_that_PUZZLE_TEST_CULTURE_names()
        {
            string? requested = Environment.GetEnvironmentVariable(TestCulture.EnvironmentVariable);
            TestContext.Out.WriteLine(CultureLinePrefix + CultureInfo.CurrentCulture.Name);

            Assert.That(requested, Is.Not.Null, TestCulture.EnvironmentVariable + " is unset");
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(requested), "CultureInfo.CurrentCulture");
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(requested), "CultureInfo.CurrentUICulture");
        }

        /// <summary>tr-TR lower-cases I to a dotless i; tr-TR and sv-SE both write a decimal comma.</summary>
        [Test]
        public void The_culture_breaks_at_least_one_invariant_assumption()
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            bool lowersIOtherwise = !string.Equals("I".ToLower(culture), "i", StringComparison.Ordinal);
            bool writesDecimalsOtherwise = !string.Equals(1.5m.ToString(culture), "1.5", StringComparison.Ordinal);

            Assert.That(lowersIOtherwise || writesDecimalsOtherwise, Is.True,
                "'" + culture.Name + "' lower-cases I to i and writes 1.5 as the invariant culture does, so it exposes no culture bug.");
        }
    }
}
