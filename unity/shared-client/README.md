# Shared Client

The puzzle games' shared client package (Q55): logic and plain building blocks for both Unity projects, never a
game's look. Each game styles its own screens. Today it holds the game-session and UTC-day counters that the fail offer
reads (`PlayCounters`, Q4 and Q44, with `UtcInstant`, `UtcDay`, `DayAdCount` and `GameSessionNumber`). The interstitial
counts join it with the ads SDK, and the offer-screen logic, the analytics adapter, input and the UI kit as the games build
them, by small additions.

- `Runtime/` is the package's code: assembly `Shared.Client`, namespace `SharedClient` (a namespace part named
  `Shared` is a Visual Basic keyword, which the engine's analyzers refuse: CA1716). It references no UnityEngine
  (`noEngineReferences`) and only `PuzzleCore.dll` among the engine's DLLs, which each game stages into its project.
- `Tests/Editor/` holds the package's own tests, `Shared.Client.Tests`, which each game's Unity checks run in EditMode,
  once under tr-TR and once under sv-SE (`PUZZLE_TEST_CULTURE`). They fail when the variable names neither, and their
  culture guard (`CultureGuardTests`) has the two tests, and writes the line, that the games' report checks look for.
- A game takes the package from one engine commit, as it takes the engine's DLLs, and commits the `.meta` files its
  Unity writes; the package itself carries none.

## Rules for code in the engine repo that Unity compiles

The engine's guard refuses every `.rsp` and `.props` file outside the repository's root build files, so this package
has no `csc.rsp`. Its rules come from two builds instead:

1. The engine's .NET build of the same files, `src/Shared.Client`, under the engine's build guard (netstandard2.1, C# 9,
   nullable, warnings as errors, overflow checks) and its IL and API guards (no floating point, no `System.Random`, no
   clock, no culture-dependent call), with the tests in `tests/PuzzleCore.Tests/SharedClient` under tr-TR and sv-SE.
2. Each game's Unity checks, which fail on a compiler warning in the package's files and run its tests in both
   cultures.

Unity compiles the package without the engine's settings, so the files carry them themselves: each one starts with
`#nullable enable`, arithmetic that could overflow sits in a `checked` expression, and the code uses no records (they
would need an `IsExternalInit` in the package). A guard test in the engine checks the first and the asmdef's settings.
