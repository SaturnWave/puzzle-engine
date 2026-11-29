#nullable enable
using System.Runtime.CompilerServices;

// The engine's .NET tests check UtcInstant's time arithmetic, which the package keeps internal.
[assembly: InternalsVisibleTo("PuzzleCore.Tests")]
