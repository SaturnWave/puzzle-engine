#nullable enable
using System;
using System.Globalization;
using NUnit.Framework;

namespace SharedClient.Tests
{
    /// <summary>
    /// Runs the package's tests under the culture PUZZLE_TEST_CULTURE names, tr-TR or sv-SE, as each game's checks run
    /// every Unity test once per culture. Unset or naming another culture, it fails every test of the package and names
    /// the variable, so a run never passes under the machine's own culture.
    /// </summary>
    [SetUpFixture]
    public sealed class TestCulture
    {
        public const string EnvironmentVariable = "PUZZLE_TEST_CULTURE";

        private CultureInfo? _found;
        private CultureInfo? _foundUi;

        /// <summary>The culture the variable names; set before the package's first test.</summary>
        public static string Requested { get; private set; } = string.Empty;

        [OneTimeSetUp]
        public void Apply()
        {
            string? requested = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (requested != "tr-TR" && requested != "sv-SE")
            {
                throw new InvalidOperationException(EnvironmentVariable + " must name tr-TR or sv-SE for the shared client package's tests.");
            }

            Requested = requested;
            _found = CultureInfo.CurrentCulture;
            _foundUi = CultureInfo.CurrentUICulture;
            CultureInfo culture = CultureInfo.GetCultureInfo(requested);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        [OneTimeTearDown]
        public void PutBack()
        {
            if (_found is not null && _foundUi is not null)
            {
                CultureInfo.CurrentCulture = _found;
                CultureInfo.CurrentUICulture = _foundUi;
            }
        }
    }
}
