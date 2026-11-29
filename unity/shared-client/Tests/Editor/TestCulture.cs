#nullable enable
using System;
using System.Globalization;
using NUnit.Framework;

namespace SharedClient.Tests
{
    /// <summary>
    /// Runs the package's tests under the culture PUZZLE_TEST_CULTURE names, tr-TR or sv-SE, as each game's checks run
    /// every Unity test once per culture. Unset or naming another culture, it fails every test of the package and says
    /// what the variable held, so a run never passes under the machine's own culture. Afterwards it puts back the cultures
    /// it found.
    /// </summary>
    [SetUpFixture]
    public sealed class TestCulture
    {
        public const string EnvironmentVariable = "PUZZLE_TEST_CULTURE";

        /// <summary>The current and UI cultures as this fixture found them; null until it applies the requested one.</summary>
        private SavedCultures? _found;

        [OneTimeSetUp]
        public void Apply()
        {
            string? requested = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (requested != "tr-TR" && requested != "sv-SE")
            {
                throw new InvalidOperationException(EnvironmentVariable + " must name tr-TR or sv-SE for the shared client package's tests; it "
                    + (requested is null ? "is unset." : "holds '" + requested + "'."));
            }

            _found = new SavedCultures(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            CultureInfo culture = CultureInfo.GetCultureInfo(requested);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        [OneTimeTearDown]
        public void PutBack()
        {
            if (_found is not null)
            {
                CultureInfo.CurrentCulture = _found.Current;
                CultureInfo.CurrentUICulture = _found.Ui;
            }
        }

        /// <summary>The two cultures a run changes, kept together.</summary>
        private sealed class SavedCultures
        {
            public SavedCultures(CultureInfo current, CultureInfo ui)
            {
                Current = current;
                Ui = ui;
            }

            public CultureInfo Current { get; }

            public CultureInfo Ui { get; }
        }
    }
}
