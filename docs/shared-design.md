# Shared design: Covered Lot and Sealed Vials

This file is the one copy of the design that Covered Lot and Sealed Vials share: the engine, its rules and records, the analytics schema, the money and ad rules, the daily, the pointers to each game's plan, and the rules for the two Claude Code sessions that build the games. The briefs (`CoveredLot.md` and `SealedVials.md`) point here and do not repeat it. In a brief, "shared §1" to "shared §8" mean the numbered sections below.

- **Changes:** small and additive, merged as soon as their checks pass (Q53). Some changes need the user's approval first; "Contracts" under "Coordination between the two sessions" lists them.
- **Sketches:** a phase that changes a type sketched here updates the sketch in the same branch.
- **Ids:** decision ids (Q1-Q84, TC1-TC27, U1-U14) are those in Appendix A of Covered Lot's plan, `CoveredLot/docs/development-plan.md`. Phase ids (P0-P19, W1, W2) are that plan's phases, unless a line names the Sealed Vials plan.
- **Sessions:** a *game session* is a play session (§7). In names such as `ThisSession` and `session_start`, "session" means a game session. "The two sessions" are the Claude Code sessions that build the games: the Covered Lot session and the Sealed Vials session.
- **Sources:** `GAME_DESIGN.md` (Rule of Rows), the report (`Puzzle-Type-Octalysis.md`) and the other source documents are in `CoveredLot/docs/sources` (Q12, Q38).

## Shared engine (used by both games)

Both games run on one deterministic C# engine. The client never decides the rules: the game, the generator, the bots and the server validator all call the same code. The engineering conventions follow the Rule of Rows design doc (`GAME_DESIGN.md` §15-16): netstandard2.1 / C# 9 libraries delivered to Unity as DLLs, the Block engine's build guards, golden packs and golden replays.

### 1. Layout

Each game has its own Unity project in its own repo. The engine and one shared client package live in the engine repo (Q55). Both Unity projects use the same Unity LTS: the newest LTS when the first session starts its Unity work (Q36). That session records the version under "Coordination between the two sessions".

```
puzzle-engine/                         (engine repo, shared by both games)
  Directory.Build.props / .targets     TreatWarningsAsErrors, overflow checks, layering rules
  src/Shared/IsExternalInit.cs         one linked file: C# 9 records on netstandard2.1 (Rule of Rows §15)
  src/PuzzleCore            netstandard2.1  ids, Option/results, ReadOnlyArray, Pcg32, rules interfaces,
                                            solver, grader, near-miss, offer eligibility, clue checker,
                                            records, PuzzleEvent
  src/PuzzleCore.Sort       netstandard2.1  SortState, Pour, SortRules, SortClues, SortGenerator
  src/PuzzleCore.Jam        netstandard2.1  LotState, Exit, JamRules, LotLoader, LotClues, LotGenerator
  src/PuzzleCore.Bot        netstandard2.1  skill-profile bots (shipped to Unity only if hints need them)
  src/PuzzleCore.Validation netstandard2.1  IReplayValidator, embedded-pack level source (no UGS refs)
  src/PuzzleMeta            netstandard2.1  Gold, GoldPack, Money, CurrencyCode, real-money labels (no rules)
  src/PuzzleClient          netstandard2.1  client rules: Interstitials.After (pure; integer inputs, no clock)
  src/PuzzleCore.Gen        net10.0         offline pack writer: JSON packs, presentation files,
                                            build reports, grading reports (CSV), the bench, the greybox build
  src/PuzzleCore.Cli        net10.0         gen / rungs / validate / sim / bench / greybox / replay / demo (text renderer)
  src/Server.CloudCode      net (UGS)       thin adapter: request -> IReplayValidator -> response
  tests/PuzzleCore.Tests    net10.0, xUnit  golden, property and guard tests (tr-TR / sv-SE culture)
  clients/Playtest          net10.0         Blazor playtest harness (not shipped; not in the sln)
  packs/sort/  packs/jam/                   packs + presentation files + golden fingerprints
  packs/jam/greybox/                        Covered Lot's greybox plan, both forms' packs and presentation files, the
                                            couples and candidates reports (P12)
  src/Shared.Client         netstandard2.1  the .NET build of the shared client package's Runtime files, under the
                                            guards above (tested in tests/PuzzleCore.Tests/SharedClient)
  unity/shared-client/                      the shared client package (com.saturnwave.shared-client; assembly
                                            Shared.Client, namespace SharedClient): the game-session and day counters
                                            (P11); the offer-screen logic, analytics adapter, input and UI kit join it
                                            -> PuzzleCore (PuzzleMeta and PuzzleClient once it needs them)
covered-lot/                           (Covered Lot's game repo, with its own Unity project)
  Assets/Generated/PuzzleCore/         DLLs staged by sync-engine.sh (precompiled refs)
  Assets/Generated/Resources/Levels/   the pack's level texts, its presentation file and the Example, staged by sync-engine.sh
  Assets/Generated/Resources/Golden/   the engine's golden records, staged by sync-engine.sh (P11)
  Assets/Generated/SharedClient/       the shared client package's Runtime and Tests/Editor, staged by sync-engine.sh (P11)
  Assets/CoveredLot/Core/   CoveredLot.Core.asmdef     -> PuzzleCore, PuzzleCore.Jam; no UnityEngine: the
                                                        catalogue, play session and screen models (text, layout)
  Assets/CoveredLot/Client/ CoveredLot.Client.asmdef   -> CoveredLot.Core, PuzzleCore, PuzzleCore.Jam, and
                                                        Shared.Client from P11: the Unity screens, no rules or text
  Assets/CoveredLot/Editor/ CoveredLot.Editor.asmdef   -> CoveredLot.Core, CoveredLot.Client; editor only:
                                                        project settings, scene setup, Android dev build
  Assets/Tests/        EditMode and PlayMode tests (tr-TR, sv-SE); from P11 the EditMode tests hold EngineSmokeTest,
                       which replays the golden records, and a development build replays them on the phone
  dotnet/              the .NET build of Core's same files with its xUnit tests (tr-TR / sv-SE), a port of the
                       Unity-bound API policy, and CoveredLot.UnityChecks, which reads what Unity builds
  tools/               sync-engine.sh, check.sh (every check, Unity's included), build-android.sh, scan-before-push.sh
(Sealed Vials' game repo)              (its own Unity project, laid out the same way)
  Assets/SealedVials/  SealedVials.Client.asmdef    -> Shared.Client, PuzzleCore, PuzzleCore.Sort
```

- **Layering:** `Sort` and `Jam` depend only on `PuzzleCore` and never on each other (nor would a later hybrid module). `Bot` references Core and Jam (P5); Sort is added when Sort's bots are built. `Validation` references Core and Jam (P6); Sort is added when the Sort module is built. `Gen` (net10.0, never shipped) references Core and Jam (P4) and Bot (P5, sim's driver), and the CLI references Gen, through which it also reaches Bot, and Validation (P6, `validate`). Only the root namespace `PuzzleCore.Bot` is shared: the bot contracts, their fixed names and the run loop. Each game's bots live in its own namespace (Covered Lot: `PuzzleCore.Bot.Jam`) and stay that game's own, and a guard keeps game types out of the shared namespace (Q75). `PuzzleMeta` depends on nothing in the engine, holds no rules and is never referenced by Core, Sort, Jam, Bot or Validation. `PuzzleClient` references PuzzleCore and PuzzleMeta (P8). Nothing under `src/` (except the Cloud Code adapter) references UnityEngine or UGS. Enforce this with the `UnityBoundApiPolicy` and the architecture guard tests.
- **Shared client package:** logic and plain building blocks only: the offer-screen logic, the analytics adapter, the game-session and day counters, input and the UI kit. Each game styles its own screens. The package has its own tests, which both Unity projects run. The first session to reach its Unity work creates it in the engine repo and names its folder; the other extends it additively (Covered Lot: P11, which made `unity/shared-client`). Unity compiles its source, so it carries no `.rsp` or `.props` file, which the engine's guard refuses: the engine builds the same files under its own rules and guards (`src/Shared.Client`) and tests them under tr-TR and sv-SE, each file opts into nullable itself and writes its own `checked` expressions, and each game's Unity checks fail on a compiler warning in the package and run its tests in both cultures (the package's README).
- **No extra runtime DLLs:** Core uses its own `ReadOnlyArray<T>` instead of `ImmutableArray<T>`, so `sync-engine.sh` does not have to stage System.Collections.Immutable for Unity.
- **Portability:** the Cloud Code adapter is the only piece that depends on UGS. To move the server later, write a new adapter (for example an ASP.NET endpoint) around the same `IReplayValidator`.

### 2. Core abstractions (sketches; C# 9, closed sets as closed types)

The sketches follow the code in `src/`. Types that the code does not have yet are marked with the phase that builds them.

```csharp
// Identity/unit values: each gets its own type, so two of them cannot be swapped at a call site.
public readonly struct ColourId      : IEquatable<ColourId>      { public byte Value { get; } }  // 1-15 (0 = empty in packing)
public readonly struct VialId        : IEquatable<VialId>        { public byte Value { get; } }  // Sort
public readonly struct LayerIndex    : IEquatable<LayerIndex>    { public byte Value { get; } }  // Sort: 0 = bottom
public readonly struct PieceId       : IEquatable<PieceId>       { public byte Value { get; } }  // Jam: ascending anchor order
public readonly struct SlotIndex     : IEquatable<SlotIndex>     { public byte Value { get; } }  // Jam holding row
public readonly struct HiddenCell    : IEquatable<HiddenCell>    { public byte Value { get; } }  // Sort: vial×4+layer; Jam: PieceId
public readonly struct LevelIndex    : IEquatable<LevelIndex>    { public int Value { get; } }
public readonly struct ActionIndex   : IEquatable<ActionIndex>   { public int Value { get; } }   // into ActionRecord.actions
public readonly struct MoveCount     : IEquatable<MoveCount>     { public int Value { get; } }
public readonly struct StepCount     : IEquatable<StepCount>     { public int Value { get; } }   // deduction steps
public readonly struct PerMille      : IEquatable<PerMille>      { public int Value { get; } }   // validated 0..1000
public readonly struct CapacityCount : IEquatable<CapacityCount> { public int Value { get; } }   // vials (Sort) or slots (Jam)
public readonly struct OfferCount    : IEquatable<OfferCount>    { public int Value { get; } }   // fail screens shown
public readonly struct AdCount       : IEquatable<AdCount>       { public int Value { get; } }   // rewarded ads watched
public readonly struct NodeBudget    : IEquatable<NodeBudget>    { public int Nodes { get; } }   // nodes allowed (at least 1)
public readonly struct NodeCount     : IEquatable<NodeCount>     { public int Value { get; } }   // nodes used
public readonly struct Option<T> { public bool TryGet(out T value); public T Or(T fallback); }  // Option.Some(x), Option.None<T>()
public readonly struct ReadOnlyArray<T> { /* wraps a private T[]; no System.Collections.Immutable */ }  // ReadOnlyArray.Of/CopyOf/Empty

// State: readonly structs packed into integers. Apply returns a new value, so state is never shared.
public interface IPuzzleState<TSelf> : IEquatable<TSelf> where TSelf : struct, IPuzzleState<TSelf>
{
    ExactKey Exact { get; }          // 128-bit FNV-1a over all packed words in id order: replays, rewind, golden tests
    CanonicalKey Canonical { get; }  // reduced: the solver's transposition table only
}
// SortState (not in code yet; the Sealed Vials plan): ≤14 vials (13 + one spare) × 4 layers × 4-bit ColourId = 4 ulongs, plus one ulong for the 56-bit
//            HiddenMask and the 4-bit vial count. Canonical: vial words sorted by (word, hidden-mask nibble).
// LotState:  exited mask (≤24 bits) + slot order (≤8 slots × 4 bits, i.e. 7 + one spare) + slot count. Geometry
//            lives in the level. Canonical: exited mask + slot count (slot order matters only to ExactKey).

public abstract record Outcome { private Outcome() { }
    public sealed record InPlay : Outcome;  public sealed record Won : Outcome;
    public sealed record Failed(FailKind Kind) : Outcome; }
public enum FailKind { NoLegalMove, SlotsFull }

public abstract record PuzzleEvent { private PuzzleEvent() { }   // closed set, as Rule of Rows' BoardEvent; add at the end only
    /* sealed, in code: Exited, CoverLifted, SetCleared, SpareAdded, Rewound, Won, Failed.
       Sort's Poured, LayerRevealed and VialCompleted are added at the end with the Sort module. */ }

public interface IPuzzleRules<TState, TMove, TRejection>    // TRejection: the game's closed set (Jam: ExitRejection)
    where TState : struct, IPuzzleState<TState> where TMove : struct, IEquatable<TMove> where TRejection : class
{
    void AppendLegalMoves(in TState state, List<TMove> into);              // stable order: ascending ids
    MoveResult<TState, TRejection> TryApply(in TState state, TMove move);  // Applied(next, events) | Illegal(reason)
    Outcome Evaluate(in TState state);
    Option<TState> TryWithOneSpare(in TState state);            // Sort: +1 empty vial; Jam: +1 slot.
                                                                // None at the packing limit.
    CapacityCount CapacityOf(in TState state);                  // capacity in play, spare included (for SpareAdded)
    RewindFence RewindFence { get; }                            // how far back a rewind may reach
}
// Moves: Sort `Pour(VialId From, VialId To)` (not in code yet); Jam `Exit(PieceId Piece)`.
public enum RewindFence { None, AtReveal }   // AtReveal: never back past the last move that revealed a hidden cell.
                                             // Both games use AtReveal (Q3, Q19): Jam since Covered Lot's P1, and Sort
                                             // when its rules are built. None stays in the contract; no game uses it.
public interface IInsightRules<TState> where TState : struct   // optional, next to IPuzzleRules (TC6; Covered Lot P6)
{
    InsightTiming InsightTiming { get; }                       // when Insight is allowed
    bool IsHidden(in TState state, HiddenCell cell);           // started hidden, and no move has revealed it
}
public enum InsightTiming { AnyTime, InPlayOnly }              // Jam: InPlayOnly (Q27)
// Optional, so existing implementers keep compiling. Jam implements it: its hidden cells are the covered vehicles still
// in the lot. Under it an attempt refuses Insight, unspent, on any other cell, on a seen one and, under InPlayOnly,
// outside play.

public enum RandomPurpose { Layout, Palette, Scramble, Cover, Clues, Bot, Playout }  // names FIXED FOREVER
// Pcg32, Seed and SeedDerivation are ported from Block.Core.Randomness (FNV-1a-64 over UTF-8 -> SplitMix64).
// Seed.ForPack(pack) = SplitMix64 of FNV-1a-64("pack|" + id); SeedDerivation.Stream(seed, key) seeds PCG32 from
// SplitMix64(seed XOR FNV-1a-64(key)). StreamKey.ForGenerator / ForBot / ForPlayout build keys with string.Concat
// and explicit ToString(CultureInfo.InvariantCulture), never $"" interpolation (the IL guard bans it):
//   generator: "{purpose name}|{packId}:{levelIndex}:{try}"
//   bots:      "Bot|{packId}:{levelIndex}:{profile name}:{run}"
//   playouts:  "Playout|{packId}:{levelIndex}:{playout}"
// Use the name, never the enum ordinal. Add new purposes at the end only.

public interface ILevelGenerator<TLevel>   // not in code yet: a shared shape for the games' generators
{
    GenerateResult<TLevel> Generate(GeneratorVersion version, PackSeed seed, LevelIndex levelIndex,
                                    NodeBudget perTry);
}   // Generated(level, grade, tries) | Rejected(GenerateFailure reason). Reverse-scramble from solved.
    // At most 20 tries per slot, on the schedule pinned by the golden packs.
// In code today, Jam's generator is static: LotGenerator.Generate(PackId, LevelIndex, LotPlan[, NoveltyWindow]),
// seeded from Seed.ForPack, with fixed 200,000-node budgets (LotCoverer too). It returns Generated(GeneratedLot)
// | Rejected(one TryFailure per try). GeneratorVersion is in PuzzleCore.Packs (P7). Since P9 a GeneratedLot also names
// why each try before it failed, and a BuildResult carries its failed plain tries and the coverer's clue checks
// (ClueChecks), for the bench to count what the budgets lose. Since P10 Jam's slots come from a content plan read as data
// (LotContentPlan, a pc-lot-plan file read by LotPlanJson: boards, segments of slots, covers with their tag families,
// bot gates, tries per slot: the golden plan's 20, the campaign's 60), a level the bot gates refuse counts as a failed
// try, and a pack carries its plan's generator version; the golden plan is version 1. Since P12 a covered slot's
// BuildResult.Built also keeps the plain level the coverer covered (Plain), which the greybox plays as its plain twin.

public abstract record SolveResult<TMove> { private SolveResult() { }
    public sealed record Solved(ReadOnlyArray<TMove> Path) : SolveResult<TMove>;  // Path.Length = Par
    public sealed record Unsolvable : SolveResult<TMove>;
    public sealed record BudgetExceeded(NodeCount NodesUsed) : SolveResult<TMove>; }
// Solver (not in code yet; Sort's, in the Sealed Vials plan): BFS for small boards, IDA* with an integer admissible
// heuristic otherwise; its transposition table is a fixed-size array keyed by CanonicalKey (bounded), where a
// collision replaces the old entry. Jam has its own feasibility DFS (LotSolver) behind the same SolveResult, with a
// fixed-size dead-mask table.
public interface IPositionSolver<TState, TMove>   // each game supplies one (Jam: LotPositionSolver)
{
    SolveResult<TMove> SolveFrom(in TState state, NodeBudget budget);  // full information, from any position in play
}

// Grades (PuzzleCore.Search; built in Covered Lot's P4, Q62-Q69). Only Graded levels ship, so a level's deduction is
// Graded (Q65). LevelGrade refuses a Think level without a deduction grade and a Plan level with one (Q64).
public sealed record LevelGrade(PlanGrade Plan, Option<DeductionGrade.Graded> Deduction, LevelKind Kind);
public sealed record PlanGrade(MoveCount Par, PerMille DeadEnd, CapacityCount SpareNeed,
                               CapacityCount MinFreeCapacity, Option<CapacityCount> PeakPar);  // build with named arguments
public abstract record DeductionGrade { private DeductionGrade() { }
    public sealed record Graded(DeductionRung Rung, StepCount Steps) : DeductionGrade;
    public sealed record NeedsGuess : DeductionGrade;
    public sealed record BudgetExceeded(NodeCount NodesUsed) : DeductionGrade; }
public enum DeductionRung { D1, D2, D3 }                                       // the one ladder: see the notes
public enum LevelKind { Plan, Think }      // the sawtooth reads this; Think = a clue level (Sort: sealed; Jam: covered)

public abstract record NearMiss { private NearMiss() { }         // THE single definition; computed on Failed only
    public sealed record Yes(MoveCount MovesFromWin) : NearMiss;   // solver wins from TryWithOneSpare(final); Jam: vehicles left
    public sealed record No : NearMiss;
    public sealed record SpareUnavailable : NearMiss;              // spare already used, or TryWithOneSpare is None
    public sealed record Unknown(NodeCount NodesUsed) : NearMiss; } // budget hit: log it, never offer on it
public enum RewindReach { Winnable, NotWinnable, Unknown }       // does some rewind the attempt allows (1 to RewindLimit) win?
                                                                 // NotWinnable at limit 0; never offer a rewind on Unknown
public static class FailAnalysis   // generic over <TState, TMove, TRejection>; Failed only, otherwise InvalidOperationException
{
    public static NearMiss NearMissOf(Attempt<…> attempt, IPositionSolver<…> solver, NodeBudget budget);
    public static RewindReach RewindReachOf(Attempt<…> attempt, IPositionSolver<…> solver, NodeBudget budget);
    public static FailCause CauseOf(Attempt<…> attempt, IPositionSolver<…> solver, IHiddenMoveCheck<…> hiddenCheck,
                                    NodeBudget budgetPerEntry);
}   // NearMissOf solves PeekSpare(). RewindReachOf solves PeekRewind(RewindLimit) once, because winning rewinds are
    // upward-closed. CauseOf binary-searches the line for its last winnable entry (see the notes). The caller passes
    // the budget. Covered Lot's defaults are LotBudgets in PuzzleCore.Jam, set by P9's bench.
public abstract record FailCause { private FailCause() { }         // logs and debug lines only, see the notes
    public sealed record Capacity(MoveCount LosingMoveBack) : FailCause;    // LosingMoveBack: 1 = the last move
    public sealed record Deduction(MoveCount LosingMoveBack) : FailCause;
    public sealed record Unknown(NodeCount NodesUsed) : FailCause; }       // a solve hit its budget: no losing move
public interface IHiddenMoveCheck<TState, TMove>   // each game's: did the move touch a cell hidden when it was played?
{
    bool TouchesHiddenCell(in TState before, TMove move, SeenSet seenBefore);   // seenBefore leaves out the move's own reveal
}   // Jam: LotHiddenMoveCheck. Sort: its own, from its label in the notes

public sealed class Attempt<TState, TMove, TRejection>   // one attempt; the client and the replay validator both drive it
{
    public const int MaxRewind = 5;
    public Attempt(IPuzzleRules<TState, TMove, TRejection> rules, TState start, PlayMode mode);
    public StepResult<TRejection> Move(TMove move);
    public StepResult<TRejection> TakeSpare();               // once per attempt, on a fail only (Campaign only)
    public StepResult<TRejection> Rewind(MoveCount moves);   // 1 to RewindLimit moves, on a fail only (Campaign only)
    public StepResult<TRejection> UseInsight(HiddenCell cell);   // under IInsightRules: InsightUnavailable, unspent
    public StepResult<TRejection> Concede();
    public MoveCount RewindLimit { get; }    // min(MaxRewind, moves on the current line, and under AtReveal the moves
                                             // since the last move that revealed a hidden cell); ignores mode and outcome
    public Option<TState> PeekRewind(MoveCount moves);   // the state a rewind would restore; None outside 1 to RewindLimit
    public Option<TState> PeekSpare();                   // the state TakeSpare would give; None when used or at the limit
    public SeenSet Seen { get; }                         // the attempt's seen hidden cells
}
// StepResult = Done(events) | Illegal(the game's rejection: a free bump, never recorded) | Refused(InvalidReason).
// The mode is checked first (K7), then the end of the attempt, then the action's own rule.

public enum PlayMode { Campaign, DailyProof, Competitive, Casebook, WeeklyTwist, Siege }  // add at the end only
public enum FirstGame { InProgress, Completed }   // K24: no rewarded ad until the player's first game is completed
public sealed record RewardedAdCapState(FirstGame FirstGame, AdCount ThisAttempt, AdCount ThisSession, AdCount ThisUtcDay);
    // AllowsOneMore: FirstGame is Completed and every cap has room: 1 per attempt (K8), 2 per game session, 5 per UTC day (Q4)
public enum FailScreen { NotYetShown, AlreadyShown }   // a fail never shows a second screen
public enum SpareUse { Unused, Used }                  // one spare per attempt
public sealed record OfferContext(PlayMode Mode, NearMiss NearMiss, RewindReach RewindReach,
                                  OfferCount OffersShownThisSession, FailScreen ThisFail,
                                  SpareUse SpareThisAttempt, RewardedAdCapState AdCap);  // build both with named arguments
public enum PaidOption { SpareForGold, RewindForGold, AdForSpare, AdForRewind }  // listed in this order
public static class FailOffer { public static OfferSet Eligible(OfferContext context); }  // called on Failed only
// OfferSet = RetryOnly (no screen, not counted) | Screen(ReadOnlyArray<PaidOption> Paid) (free retry + paid; counted).
// RetryOnly unless Mode == Campaign && ThisFail == NotYetShown && OffersShownThisSession < 4. Otherwise Screen,
// shown and counted even when it holds no paid option:
//   SpareForGold   when NearMiss is Yes && SpareThisAttempt == Unused
//   RewindForGold  (1 to RewindLimit moves, length chosen by the player) when RewindReach == Winnable
//   AdForSpare if SpareForGold is offered, else AdForRewind if RewindForGold is; only when AdCap.AllowsOneMore (§7)
// Each check compares with the one value that allows an option, so a value outside its enum offers nothing.
// Pure function: no prices, no clock. The client passes the game-session and day counts in.

public abstract record Uniqueness { private Uniqueness() { }   // brute force over the few hidden cells
    public sealed record Unique(HiddenAssignment Answer) : Uniqueness;
    public sealed record Multiple(HiddenAssignment First, HiddenAssignment Second) : Uniqueness;
    public sealed record Contradiction : Uniqueness;
    public sealed record BudgetExceeded(NodeCount NodesUsed) : Uniqueness; }
public interface IClueModel   // implemented by SortClues (tags + shelf ledger) and LotClues (tags + ledger). Built from
{                             // the level, it models the level start; only public information enters it.
    ReadOnlyArray<HiddenCell> HiddenCells { get; }                   // ascending order
    void AppendCandidates(int position, List<ColourId> into);        // by position in HiddenCells; ascending ColourId
    bool IsConsistent(PartialAssignment assignment);                 // prunes early
}
// UniquenessCheck.Run(IClueModel model, NodeBudget budget) stops at the second solution.

// src/PuzzleCore.Bot (P5). Only this root namespace is shared (Q75); each game's bots live in their own namespace.
public enum BotProfileId { Greedy, Planner1, Planner3, Expert }          // names FIXED FOREVER (BotNames.Of);
                                                                        // Sealed Vials appends its own
public enum BotEndReason { Won, NoLegalMove, SlotsFull, Cycle, StepCap }  // names FIXED FOREVER (BotNames.Of)
public sealed record BotProfile(BotProfileId Id, BotSearch Search, PerMille Mistakes) { public string Name { get; } }
                                                                        // Name seeds the run's Bot stream
public abstract record BotSearch { private BotSearch() { }
    public sealed record Limited(MoveCount LookaheadPlies, DeductionRung Ceiling) : BotSearch;  // sees what players see
    public sealed record FullSolver : BotSearch;   // full information: a solver's line (Covered Lot: the par path, Q74)
    public sealed record Habit : BotSearch; }      // full information, no lookahead: a game's habit (Covered Lot: Greedy)
public interface IBotPolicy<TState, TMove> {       // one game's way of choosing; it reads only what its profile may see
    void Observe(ReadOnlyArray<PuzzleEvent> events);
    TMove Intend(TState state, IReadOnlyList<TMove> legal, Pcg32 random); }
// BotRunner.Run(rules, start, profile, policy, random, moveCap) plays one run through the shared Attempt in Campaign mode,
// moves only (no spare, rewind, Insight or concession), and gives BotRun(EndReason, Attempt, Steps). A run ends on Won or
// Failed, on a repeated ExactKey (Cycle) or at the move cap (StepCap; Par × 3 by the shared estimate), both checked by
// PuzzleCore.Play.RunGuard. A mistake: on a move with two or more legal moves and a rate above 0, the runner draws a
// number below 1,000 after the policy has chosen; under the rate it plays a uniformly drawn other legal move, drawing only
// when two or more remain. Draw order on a run's Bot stream (TC23): the policy's draws first (Covered Lot: the start
// guess, a redraw after a lift that breaks it, the tie among the best first moves), then the mistake roll, then the
// mistaken move, each drawn only with two or more choices. BotRun.NearMissWith(solver, budget) gives a failed run's near
// miss by the shared definition. BotStreams.For(pack, slot, profile, run) is the run's stream.
// Covered Lot (Q71-Q79): Greedy (Habit, 0‰), Planner1 (Limited 1, D1, 150‰), Planner3 (Limited 3, D2, 50‰; the
// reference) and Expert (FullSolver, 0‰). The Planners read the covers up to their ceiling (LotClues.Read; a cover seen
// lifting counts as open, Q72). They guess the rest uniformly over the arrangements that keep each cover's set and the
// ledger's counts, keep the guess while it fits, and redraw every hidden cover when a lift breaks it (Q71). They look ahead
// on their own lot model (Q79).
// Bot results only describe levels until the difficulty pass (Covered Lot: P10); from then on, bot gates may reject.

public interface IReplayValidator { ReplayVerdict Validate(string recordJson); }
// Valid(Outcome, MoveCount moves, bool spareUsed) | Invalid(ActionIndex at, InvalidReason reason) | UnknownLevel
// | UnsupportedVersion | Malformed(problems with their JSON paths). (A Jam Failed(NoLegalMove) is Valid but logged as
// an engine fault.)
// PuzzleCore.Validation's LotReplayValidator (Covered Lot P6) looks the level up by pack id and level id, then compares
// the fingerprint (TC13): UnknownLevel for a level no source has, UnsupportedVersion for another pc-record format or a
// rulesVersion the engine does not implement, Malformed for text that is not a record of its game, or longer than 256 Ki
// characters (refused unparsed); a Malformed verdict keeps at most 20 problems. Replaying never solves.
// Its sources are hand-made levels (the golden 6×6 board) and, since P7, PackedLotLevels over embedded packs.
// LotSlotLevels (a slot built on demand) is for tools and tests only: it accepts any pack and building runs the generator.
// Replay.Run(rules, start, mode, actions) gives ReplayReport(Verdict, Events, Final ExactKey) for golden replays;
// Replay.Run(attempt, actions) leaves the caller the attempt (the validate command reads its final position).
public enum InvalidReason { IllegalMove, SpareOutsideFail, SecondSpare, RewindOutsideFail, RewindOutOfRange,
                            BoosterInCompetitiveMode, InsightLimit, ActionAfterEnd,
                            InsightUnavailable }  // add at the end only; the mode is checked first; see §4
```

**Notes on the abstractions**
- **No-guess certificate, two-solver shortcut.** A level ships only if all three hold: `Uniqueness` returns `Unique`, its answer equals the true colours of the hidden cells, and every tag is needed (the clue check: Q6, Q21); the technique grader returns `Graded` rather than `NeedsGuess`, so the clues pin every hidden cell before the first move; and the planner, given full information, returns `Solved` (Jam: with the level's own N bays). This avoids building a partial-information certifier. The exact rung is a generator rule, not part of this certificate (TC10).
- **Cap the board to keep the budgets small:** before the spare, start at ≤ 13 vials of capacity 4, and at ≤ 8×8 lots with ≤ 24 vehicles and ≤ 7 holding slots. Keep the hidden-cell count small. Measure solver, grader and uniqueness times with `bench` as each core is built, and set the default `NodeBudget`s from them (Covered Lot: set in P9 as `LotBudgets`, aiming at a fail screen that answers within 250 ms for 95% of fails on a mid-range Android phone, Q45). Until then, every caller passes its own budget.
- **One spare per attempt, in both games.** `FailOffer.Eligible` enforces it through `SpareThisAttempt`, and the validator through `Invalid(SecondSpare)`. The start caps (13 vials, 7 bays) mean the spare always fits. `TryWithOneSpare` returns `None` at the 14-vial / 8-slot packing limit, and a guard test checks it.
- **Grade fields, defined once (game-neutral):**

  | Field | Meaning |
  |---|---|
  | `Par` | Length of the shortest winning path, in moves (pours or exits). In the jam it equals the vehicle count, so it is constant |
  | `DeadEnd` | Per-mille of 1,000 seeded random legal playouts (`RandomPurpose.Playout`) that end in `Failed`, `Cycle` or `StepCap` |
  | `SpareNeed` | Spares needed beyond the level's own capacity to win. 0 for every shipped level |
  | `MinFreeCapacity` | Fewest free capacity units on the best line. Sort: empty vials on the par line. Jam: free bays at the peak, i.e. the slack N − `PeakPar`. Lower is tighter |
  | `PeakPar` | Optional, in capacity units. Jam: `Some(lowest peak bay use over winning orders)`; Sort: `None`. `Par` always means path length |
  | `DeductionRung` | The level's hardest deduction step, on the deduction ladder below. A needed what-if case split = `NeedsGuess`, rejected |

  Jam-only grader features (`GreedyWinPerMille`, branching, buried third, late-fail share) stay outside `PlanGrade`, in the CSV. Branching and buried third go in `PuzzleCore.Gen`'s grading report, `{packId}.grades.csv` (Covered Lot's P4; defined in its brief, Q62, Q63); `GreedyWinPerMille` and the late-fail share come with the bots, from P5's sim reports: GreedyWinPerMille is Greedy's Won per mille in `{packId}.sim.csv` (Q80), and the late-fail share is counted from `{packId}.sim-fails.csv`, Planner3's fails with cleared_permille ≥ 700 over its fails (Q81). `LevelKind` and `DeductionRung` names, like the mode and game names, come only from `ContractNames`.
- **The deduction ladder (one text for both games; Q5, Q16, Q41, TC10).** Each brief gives examples in its own terms; the rungs are defined only here.
  - **D1:** one tag, with the ledger, fixes a hidden cell. Ledger completion is D1 too: once a colour's ledger count is used up by cells already fixed, that colour comes off every other hidden cell (Q41).
  - **D2:** two or more tags about one hidden cell are needed together (Q60).
  - **D3:** a tag that works only through a hidden cell deduced earlier, or one tag or the ledger counting over several unknown cells. Forcing a colour by count over unknown cells is D3 (Q41).
  - A level's rung is its hardest step. A case split is `NeedsGuess`, and such levels are rejected.
  - **Steps (Q57–Q61):** a step fixes one hidden cell, the easiest rung first. Between steps only the cells fixed so far carry over; the tags and the ledger are read afresh. A tag is about one cell when it constrains that cell alone and what it says does not depend on other cells. A tag that says the same of each of its cells (for example "touches no red") counts over them while two or more are unknown (D3); once the others are fixed, it is a tag about the last one. A tag whose statement about its last cell depends on cells fixed earlier stays D3. Two tags or counts over several cells needed together are D3, with or without the ledger among them, and so is a link between two unknown cells.
  - **Exact rung (Q17):** every clue slot in a campaign grades exactly at its slot's rung, or is rejected. This is a generator rule, not part of the ship certificate (TC10). If a rung's build rate falls below 90%, the user gets the numbers first.
  - **In code:** Covered Lot's P3 switched `LotClues` to this ladder: covered levels were pinned first, then re-pinned once after a per-slot diff, with the user's approval (TC10). P3 also removed the third definition: the `DeductionRung` doc comment and the unused `ForUnknownCount` (Q5). Sort's grader follows this text, steps included.
- **Fail offer (identical in both games; confirmed, Q44):** every Campaign fail shows the offer screen until 4 have been shown in the game session (each one counts), then a free retry only; a concede never shows it. Each game's onboarding may hold the offer back on its first levels (Covered Lot: P10 sets the level where it first appears). Copy: "This offer only appears when one more vial (bay) can still win" and "A rewind of up to N moves can still win", never which length. N is the picker's longest rewind at that fail (`Attempt.RewindLimit`), which the fence can make less than 5 (2026-12-07, Q129). Rewind is sold only there, and only when it can still win: no paid rewind on either HUD, no free undo. The rewarded ad grants +1 spare on `Yes`, otherwise a free rewind. A game session ends after 30 minutes in the background (§7).
- **Fail cause for analytics** (`FailCause`, in PuzzleCore next to `FailAnalysis`; built in Covered Lot's P2; Q2, Q20, Q23-Q26, TC1, TC5, TC9): a cause is given for every fail, and only for fails: never for a concede, a retry or a quit (Q23, Q24). A concede after a fail keeps that fail's cause, which was logged at the fail. The losing move is the move that left the last winnable position.
  - **The scan:** it goes back from the fail to the first winnable position, with one budgeted solve per position, using each game's position solver. A binary search is allowed, because a lost line never becomes winnable again; `FailAnalysis.CauseOf` uses one. It never scans behind the spare: its floor is the spare's entry once the spare is taken, otherwise the start, and it takes the floor as winnable without a solve, because the spare is sold only on a near miss of `Yes` and a shipped level's start is certified winnable. A rewind behind the spare moves the floor to the rewind's target, which gets the spare back; it is winnable too, because the line's own moves led from it to the entry where the spare was sold. The floor is assumed, not checked: for a record whose spare was not sold on `Yes`, the cause can name the move after the floor. The caller passes a node budget for each position, with no default until the bench; the first overrun gives `Unknown` (TC5, TC9).
  - **Deduction:** the losing move involved a hidden cell, judged with the attempt's `SeenSet` from just before that move, because the losing move reveals its own cell (TC5). Jam: the losing move sent out a vehicle that started covered and was not in that `SeenSet` (Q2, Q20, Q25); the label looks only at the losing move's own vehicle. Sort: the losing move poured from or into a vial that held a layer that started hidden and was not in that `SeenSet` (Q20). This Sort label is a *proposal*: the Sealed Vials session settles it in its own grilling (Q39).
  - **Capacity:** every other losing move, including (Jam) every open vehicle.
  - **Unknown:** a solve hit its budget.
  - **Position:** the result carries `losing_move_back` (1 = the last move), absent when the cause is `Unknown` (Q23, TC9).

  It is logged for every fail and never shown to players or sold, because an exact "rewind to the last winnable position" sells the answer. The playtest's fail screen and Covered Lot's Unity debug overlay show it on a debug line (Q26, TC19); Sealed Vials' screens are its session's (Q47). The bench decides from measured cost whether the cause is worked out on the phone or offline from records (TC9). Covered Lot's bench (P9) put it on the phone, after the fail screen has answered.
- **Rewind, the fence and the `SeenSet`:** in both games `Rewind(n)` restores the exact earlier state, where n counts `Move` actions, from 1 to the attempt's `RewindLimit`. A rewind never goes back past the last move that revealed a hidden cell (`RewindFence.AtReveal`, a shared rule: Q3, Q19), so a paid rewind sells planning, never a second look. It never removes a spare already taken. `UseInsight` never moves the fence; a move that reveals a cell already shown by Insight does.
  - The `SeenSet` (hidden cells seen revealed, or shown by `UseInsight`, which changes nothing else) belongs to the attempt (Q22). It lives outside the rules state, and the rules never read it. Replaying the record rebuilds it. It grows within the attempt.
  - In both games, "hidden" means not in the attempt's `SeenSet` (Q20).
  - A retry starts fresh (Q22, Q42): a new attempt, whose `SeenSet` holds only the level's Insight cell. Every other revealed cell is drawn hidden again (Jam: covered again), and pencil marks clear.
  - The client shows the `SeenSet` as lifted covers (Jam). Sealed Vials proposes automatic pencil marks for seen layers; its session settles that (Q39).
  - `Attempt` sees reveals through its events: today only Jam's `CoverLifted`. Sort's `LayerRevealed` joins there with the Sort module, or `AtReveal` does nothing for Sort.
- **Insight (Q27, Q28):** one Insight shows one hidden cell (`UseInsight(cell)`), in Campaign only.
  - Covered Lot: it works only on a covered vehicle that is still in the lot and not yet seen, and only while the attempt is in play. A refused Insight is not spent; the refusal is a new value, `InsightUnavailable`, at the end of `InvalidReason` (TC13; P6).
  - Covered Lot: the player picks the cover, once per level. The engine checks the limit per attempt (`InsightLimit`), the client per level (Q28).
  - Both refusals take a per-game input (`IInsightRules`: the hidden cells and `InsightTiming`). Whether they bind Sealed Vials is decided in the Sealed Vials session's grilling (Q39).
- **Records:** `ActionRecord` contains:
  - format `pc-record`, `formatVersion`, `game` (`Sort`/`Jam`), `mode` (the `PlayMode` name), level `{packId, levelId, fingerprint}` and `rulesVersion`. A pack's level ids have the form `{packId}-{slot:0000}` (TC14), built by `LevelId.For`, which refuses an id over 64 characters. The reader still accepts any id of lowercase letters, digits and '-', so hand-made levels outside a pack's slots keep their own: the golden 6×6 records use `six-by-six` (Q66);
  - the actions `Move`, `Rewind(n)`, `TakeSpare`, `UseInsight(HiddenCell)` and `Concede`, each with `sincePreviousMs` stamped by the client. Illegal moves cost nothing and are never recorded.

  `Undo` is reserved: neither game emits it, and it can be added later by addition. The validator returns `Invalid(at, BoosterInCompetitiveMode)` for `TakeSpare`, `Rewind` or `UseInsight` outside Campaign. The reader and writer are PuzzleCore's `RecordJson` (`Records/RecordJson.cs`), modelled on the Block engine's Classic `RecordJson`. The format is a public contract: it changes only by addition, with a version bump.
- **Packs (Q29, Q30, TC14; built in Covered Lot's P7):** one JSON container after Rule of Rows §16, for both games.
  - **Format** (`PuzzleCore.Packs`: `PackFile`, `PackJson`): `pc-pack`, `formatVersion` 1, canonical JSON, read as strictly as `pc-record`.
  - **Header:** format, formatVersion, packId, packVersion, `rulesVersion` (in place of Rule of Rows' `grammarVersion`: Covered Lot plan, Appendix C change 4), `generatorVersion` and `game`.
  - **Levels**, in strictly ascending slot order: `levelId` (`{packId}-{slot:0000}`), `slot`, `fingerprint` and `text`, the canonical level text embedded as is. The fingerprint is the SHA-256 of the text (`LevelFingerprint.OfText`), and the container refuses a mismatch.
  - **Retired:** a list of retired revisions with the same four fields, kept so old records stay verifiable; one slot may have several.
  - **Updates (Q120, Q155, Q166):** a released pack keeps its id, and its `packVersion` rises by one when its levels change. Each board an update replaces or drops moves to `retired`. Each try is seeded from the pack id, the slot and the try, and a pack's slots are built in order through the novelty gate below (TC8). So a slot rebuilds the same board when its plan, the generator and the levels built before it have not changed: levels added at the end keep every released board, but a change at one slot can change the boards after it. A level keeps its id in every version.
    - **Pack map** (`PuzzleCore.Packs`: `PackMap`, `PackMapJson`): `pc-pack-map`, `formatVersion` 1, canonical JSON, read as strictly as `pc-record`, and written beside the new version as `{packId}.v{newPackVersion}.pack-map.json`. Its header is `game`, `packId`, `oldPackVersion` and `newPackVersion` (the old one plus one). Then come `slots`, one for each slot either version has a level at, in strictly ascending order, each `{slot, change}` with `change` `Kept`, `Dropped` or `Added`. It is a public contract: it changes only by addition, with a version bump.
    - **Progress:** at the first launch after an update, `PackMap.ApplyTo` carries a player's `PackProgress` (the version it was played on, the won levels with their stars, the place, and the wins off the map) to the next version. A win whose slot keeps a level stays won, with its stars. A win whose level is dropped leaves the map but stays in the player's stats, and it comes back with its stars when a later version has a level at that slot again, even with a new board. The place keeps its slot, or moves on to the next slot that has a level; with none, the player has finished. A level added behind the place opens unwon and blocks nothing. A player who had finished moves on to the first level added past both the released version's last level and every win, and stays finished when there is none. Gold is not the map's: nothing is paid again or taken back. Every update ships every map since the first release, and a game applies them in order.
    - **Before a pack's first revision ships:** `validate` finds a replaced board by its fingerprint, the analytics events carry the pack version, each game's save keeps the version its progress was played on, and Jam's writer refuses a revision across a change of `rulesVersion`, which no map covers.
  - A rejected slot is left out of the pack and listed in the pack's build report. Players see level numbers without gaps: a level's number is its place in `levels`, from 1.
  - **`generatorVersion`:** version 1 is the generator as it stands at P7, after the ladder switch and with the novelty gate (Covered Lot plan, Appendix C change 3). From version 1 on, any change that alters generated content bumps it, and old versions are not kept runnable (Q29).
  - **Novelty gate** (TC8; Jam's is `LotShape` and `NoveltyWindow`): a try fails when its level has the size, pillars, vehicles and colour pattern (colours relabelled by first appearance) of one of the last 20 levels built in the pack. A pack's slots are therefore built in order (`LotPackSequence`).
  - **Jam's build report** is `{packId}.build.csv`: each left-out slot with the builder's reason and every try's failure. `gen` with an output folder writes it with the pack.
  - **Validator:** `PackedLotLevels` serves the current levels of the packs a host embeds (loaded by `LotPackLoader`); retired revisions are not served yet. Covered Lot's campaign pack is `packs/jam/campaign-jam.pack.json`, with its presentation file and build report. The CLI's `validate` judges against the golden 6×6 board, that pack and any pack files given with `--pack`, such as the greybox forms `packs/jam/greybox/greybox-jam-1-a.pack.json` and `-b` (P12).
  - Grades go in a separate `{packId}.presentation.json` with each level's grade fields. Players see no tiers or labels until the difficulty pass (TC11).
    - **Format** (`PuzzleCore.Packs`, built in Covered Lot's P4, Q67): `pc-presentation`, `formatVersion` 1, `game`, `packId`, then `levels` in strictly ascending slot order. Each level has its `levelId`, `slot` and `fingerprint`, its `kind`, its `plan` (the five `PlanGrade` fields) and, on Think levels only, its `deduction` (`rung`, `steps`).
    - It is canonical JSON, read as strictly as `pc-record`. An absent value is left out, never written as null: Plan levels have no `deduction`, and a Sort grade has no `peakPar`. The reader and `PresentationFile` refuse a Think level without `deduction`, a Plan level with one, a Jam level without `peakPar` and a Sort level with one (Q70). It has no tier or label fields until the difficulty pass.
  - **Pins:** the covered-levels pin (P3, re-pinned once) and the golden pack pin: the SHA-256 of the canonical pack for `golden-gen` slots 0-99, plain and covered, with the presentation file pinned separately. Today's plain golden hash stays pinned (Q30, TC14).
- **Events:** golden replays compare the `PuzzleEvent` sequence, the outcome and the final `ExactKey` of a valid record, and the `Invalid` action index and reason of a record kept to be refused (§4).
- **Server cost:** the validator replays the moves, which costs time linear in the move count. It never solves the board again.

### 3. Determinism rules

- [ ] Integer maths only in Core, Sort, Jam, Bot, Validation, PuzzleMeta and PuzzleClient. No `float`/`double`/`decimal` (IL guard). Ratios are `PerMille` integers.
- [ ] No `System.Random`, `DateTime`, `Stopwatch`, `Environment.TickCount` or `Guid.NewGuid` in the core. Time enters only as recorded `sincePreviousMs`. Game-session and day counts enter only through `OfferContext`, `RewardedAdCapState` and `LevelEndContext`.
- [ ] Never iterate `Dictionary`/`HashSet` where the order affects output. Use arrays indexed by id, or sort by key first.
- [ ] Text is compared and ordered ordinally only: `StringComparison.Ordinal` or `OrdinalIgnoreCase` written at the call, `StringComparer.Ordinal` for sorts, searches and sorted collections. Never pass a null provider, culture or comparer (IL guard).
- [ ] Stable sorting only: an explicit `(key, id)` tiebreak or insertion sort on small arrays. Never rely on `Array.Sort` stability.
- [ ] Hashes use FNV, never `string.GetHashCode` or `System.HashCode`. Hash code goes in `unchecked { }` blocks, each with a comment.
- [ ] Every string the engine emits, stream keys included, is built with explicit `ToString(CultureInfo.InvariantCulture)`, never `$""` interpolation. The `HostileCulture` tests run under tr-TR and sv-SE.
- [ ] Budgets count nodes, never wall-clock time, so the same seed gives the same pack on any machine. The CLI may add a wall-clock safety cap that **fails the run loudly** instead of emitting a different pack.
- [ ] A level is always judged under the `rulesVersion` / `generatorVersion` its pack names. A new version never re-judges old levels.

### 4. Testing

| Test | Checks |
|---|---|
| Golden replays | The golden replay tests pin each committed `pc-record`'s expected verdict; the files carry none. A valid record reproduces the same `PuzzleEvent` sequence, outcome and final `ExactKey`; a record kept to be refused gives the same `Invalid` action index and reason (Jam's `six-by-six-rewind-across-reveal`: action 4, `RewindOutOfRange`). They also run in Unity's `EngineSmokeTest`, which lists the same expected verdicts |
| Grades | Each `PlanGrade` field and the `LevelKind` of a built level; `LevelGrade`'s kind rule; the presentation file's canonical text, round trip and strict reader; each grading-report column (Covered Lot P4) |
| Golden generator packs | The golden pack pin: the SHA-256 of the canonical pack for `golden-gen` slots 0-99, plain and covered, per `generatorVersion`, including the try schedule; the presentation file is pinned separately, and today's plain golden hash stays. The covered-levels pin. Re-pinned only with the user's approval (Q30) |
| Apply/rewind property | For random legal move sequences, `Rewind(n)` returns the exact earlier `ExactKey`, no accepted rewind crosses the last reveal, and the `SeenSet` only grows within the attempt. `TryApply` never mutates its input |
| Key split | Sort: permuting identical vials changes `ExactKey` but not `CanonicalKey`. Jam: the same exited set with a different slot order shares the `CanonicalKey` and differs in `ExactKey` |
| Spare limit | `TryWithOneSpare` returns `None` at the packing limit (14 vials, 8 slots). A second `TakeSpare` in one attempt gives `Invalid(SecondSpare)` |
| Solver ⇔ validator | Every `Solved.Path` validates as `Valid(Won)`. Every illegal move injected into it gives `Invalid` at that index |
| Near-miss soundness | `NearMiss.Yes` ⇒ the validator accepts `TakeSpare` plus the solver path as a win. After a spare it is `SpareUnavailable`. No offer is ever built from `Unknown` |
| Offer eligibility | Table tests: a counted screen on every Campaign fail until 4 per game session, then `RetryOnly`; no paid option in any other mode; never a second screen per fail; no spare without `Yes` or after a spare; no rewind (gold or ad) unless `Winnable`; no ad that grants nothing, breaks a cap or comes before the first game is completed |
| Fail cause | Every fail gets a cause, and no other ending does. An overrun gives `Unknown`. `losing_move_back` is present for every cause except `Unknown` (P2) |
| Validator modes | Outside Campaign, `TakeSpare`, `Rewind` or `UseInsight` → `BoosterInCompetitiveMode`. In Campaign: `TakeSpare` / `Rewind` while not `Failed` → `SpareOutsideFail` / `RewindOutsideFail`; n outside 1 to the attempt's `RewindLimit` → `RewindOutOfRange`; a second `UseInsight` in one attempt → `InsightLimit`; any action after `Won` or `Concede` → `ActionAfterEnd`. From P6, a Covered Lot `UseInsight` outside play, or on a cell that is not a covered vehicle still in the lot and unseen → `InsightUnavailable`, and the Insight is not spent |
| Uniqueness | Each shipped clue level passes the clue check (Q6, Q21): `Unique`, with the answer equal to the true colours of the hidden cells and every tag needed, and `Graded` |
| Bot bands | One test plays the calibration pack with every profile (Q82). In order: the pack pin, the SHA-256 of one line per slot, the level's fingerprint or REJECTED and the reason (TC25); the invariants: every run ends, and Covered Lot's every run ends Won or SlotsFull, Expert wins every run, and no near miss is Unknown; an exact digest of every run; then the bands recorded at calibration with the user's approval (Covered Lot's nine: Won and the near-miss Yes share for Greedy, Planner1 and Planner3, the same two for Planner3 on covered levels, and Planner3's late-fail share). A moved pack pin stops everything until the user is asked. A moved digest with every band held is re-pinned 'bands unchanged', and a tripped band is re-recorded; both need the user's approval, and neither is ever settled by changing levels before the difficulty pass |
| Money | `RealMoney.For(150 gold)` with $1.99 = 600 as the smallest pack gives 50 USD cents. JPY (0 minor units) rounds up to a whole yen. No gold pack gives `GoldNotSold` |
| Interstitials | A table test covers every rule of `Interstitials.After` (§7): `Skip` after every level that is not won, after a `DailyProof` or `Competitive` result, during onboarding, with `AdsRemoved`, at each K8 cap, within the first 72 hours, within 7 days of a purchase and after the day's rewarded-ad limit; `Show` only after a won level that breaks none of them |
| Guards | IL/determinism guards, layering guards, the PuzzleCore-family consumer compile test: the Unity-bound DLLs referenced together from a netstandard2.1, C# 9 project that names every type they export (P9) |

### 5. Shared analytics schema

Both games log the same events from the greybox onward, with `game` = `sort` or `jam`. The client stamps the time. The engine supplies the grades, near-miss and fail cause.

| Event | Fields |
|---|---|
| `level_start` | game, mode, level_id, seed, attempt_index (1-based, per level), set (`clue` = sealed/covered, or `plain`), kind (`think`/`plan`), plan_grade, deduction_grade (absent on plain) |
| `level_end` | result (win/fail/abandoned), ended_by (`won`/`no_legal_move`/`slots_full`/`retry`/`concede`/`quit`; quit = left the level or the app), moves, time_ms, par_stars, spare_used, gold_earned |
| `fail_detail` | near_miss (`yes`/`no`/`spare_unavailable`/`unknown`, by the single definition), moves_from_win, rewind_reach (`winnable`/`not_winnable`/`unknown`), fail_kind (`no_legal_move`/`slots_full`), fail_cause (`capacity`/`deduction`/`unknown`), losing_move_back (1 = the last move; absent when fail_cause is `unknown`), cleared_permille (Sort: share of layers in completed vials; Jam: share of vehicles exited; rounded down). If the bench puts the fail cause offline, `validate` adds fail_cause and losing_move_back from the records, and the phone's event may lack them |
| `stall` | idle > 20 s with legal moves left |
| `offer_shown` / `offer_result` | offer_type (`spare_vial`/`spare_slot`, `rewind`, `ad_spare`/`ad_rewind`), rewind_moves (1-5, the length chosen; absent otherwise), price, real_money_label (currency + minor units, or `gold_not_sold`), gold_balance, offers_shown_this_session, accepted |
| `self_blame` | answer to the fail survey: `my_mistake` / `unfair` / `didnt_know`, plus survey_rate |
| `pencil_marks`, `insight_used` | count per level. Insight is earned only, ≤ 1 per level |
| `proof_result`, `share_card_tap` | solved, attempts, counted (true for the first attempt only: N = 1, §8), time_ms |
| `gold_change` | source (`win`/`daily`/`spare`/`rewind`/`purchase`/`test_grant`/`skin`), amount (signed), balance |
| `iap_purchase`, `ad_rewarded`, `session_start`, `session_end` | The ad event carries the cap state and the grant (`spare`/`rewind`). `session_end` carries gold earned and spent |
| `interstitial_shown`, `remove_ads_purchased` | The interstitial event carries mode, level_id and the K8 and K24 cap state. `remove_ads_purchased` carries the price (currency + minor units) |

**The events as the shared client package writes them** (its analytics adapter, `SharedClient.Analytics`; Covered Lot P12 item 8, Q91). Each event is one flat JSON object: its name under `event`, the phone's clock under `client_time_s` (whole seconds since 1970-01-01 UTC), then its fields. Words are lower case with underscores, from `EventWords` only; the deduction rung keeps its contract name (`D1` to `D3`), as the presentation files write it. A field that does not apply is left out, never null. As written:
- `level_start`: `seed` is the level's pack seed (`Seed.ForPack`) as a decimal string; `plan_grade` is an object (`par`, `dead_end_permille`, `spare_need`, `min_free_capacity`, and `peak_par` on Jam); `deduction_grade` (`rung`, `steps`) only on a `think` level, never a plain one.
- `level_end`: `result` follows from `ended_by` (`won` is a win, `no_legal_move` and `slots_full` fails, `retry`, `concede` and `quit` abandoned); `par_stars` is 1 to 3 on a win and 0 otherwise; `spare_used` is true or false.
- `fail_detail`: `moves_from_win` only on `yes`; `fail_cause` only when the game worked it out, and `losing_move_back` only beside `capacity` or `deduction`.
- `offer_shown` and `offer_result`: one event per paid option; `price` and `real_money_label` (`USD 50`, or `gold_not_sold`) only on gold options; `offers_shown_this_session` counts this screen, so it is at least 1; `accepted` and, on a rewind taken, `rewind_moves` only on `offer_result`.
- `self_blame`: `answer` and `survey_rate`, in per mille of fails (1000 is every fail). `pencil_marks` and `insight_used`: `count` (0 or 1 for Insight).
- `gold_change`: `amount` is negative for `spare` and `rewind`; `balance` is after the change. `ad_rewarded`: `grant`, `first_game` (always `completed`: K24 offers no ad before), and `ads_this_attempt`, `ads_this_session` and `ads_this_utc_day` with this ad counted, so each at least 1. `session_end`: `gold_earned`, `gold_spent`.

The outbox keeps the events with each attempt's record (the exact `RecordJson` text), one batch per game session, and sends each batch whole as an envelope (format `puzzle-play-data` 1: game, build, tester, notice, consent time, session, opening second, whether the session ended, the batch's change count, the events and records dropped, events, records) through a sink the game picks: one write at a time, at most a daily cap of writes, each counted as it starts.

**Metric definitions (shared)**
- **Stall rate** = the share of clue-level attempts with at least one `stall` event.
- **Self-blame survey:** shown after every fail in the greybox, so there are enough answers to judge a 70% band. After release the starting value is 1 in 10 fails; each game sets its release rate in its plan (Covered Lot: P15). `survey_rate` is logged with each answer.
- **Player near-miss rate** is reported per `ended_by`. **Bot near-miss rate** is reported per `BotEndReason` (offline CSV column `bot_end_reason`).
- **Free-retry win rate** = the win rate of attempt k + 1 after a fail on attempt k, with no paid aid.
- **Gold per day** = the sum of positive `gold_change` amounts per tester per UTC day.

### 6. Game-specific vs shared

| Concern | Shared (PuzzleCore / PuzzleMeta / PuzzleClient / Shared.Client) | Sealed Vials (Sort) | Covered Lot (Jam) |
|---|---|---|---|
| State packing | `IPuzzleState`, `ExactKey`, `CanonicalKey` | vial words + hidden mask | exited mask + slot order; geometry in the level |
| Move | `IPuzzleRules` contract, typed rejection | `Pour(from, to)` | `Exit(piece)`: leaves only if the path is clear |
| Win/fail | `Outcome`, `FailKind` | all vials single-colour / no legal pour | lot cleared / all bays full after clears |
| Spare (rescue) | `TryWithOneSpare`, near-miss check, one per attempt | +1 empty vial (≤ 14) | +1 holding slot (≤ 8) |
| Rewind / reveals | exact `Rewind(n)` up to the fence (`AtReveal`), the attempt's `SeenSet` | seen layers as automatic pencil marks (*proposal*) | seen covers drawn as lifted |
| Clues | `IClueModel`, `Uniqueness`, the D1-D3 ladder, the clue check | tags + shelf ledger | tags on covered pieces + ledger (original rule set) |
| Generator | Pcg32, purposes, try schedule, the JSON pack container | reverse-pour scramble; `pc-sort` text | reverse-exit scramble, `LotLoader`; `pc-lot` text |
| Solver/grader/bots | `SolveResult`, BFS/IDA*, `LevelGrade`, `BotProfile`, `IBotPolicy`, `BotRunner` and bot termination (`RunGuard`) | heuristic: Σ (vials holding a colour − 1) | feasibility DFS; "blocked exits + slot pressure" bound only if `bench` needs it |
| Fail offer / records / validator / analytics / money | all shared | labels only | labels only |
| Presentation | the shared client package: offer-screen logic, analytics adapter, UI kit; each game styles its own screens | pour VFX, ledger UI | vehicle motion, slot row |

### 7. Money types, caps, game session and day

> **Draft for Covered Lot's P14 gate, on the branch `p14-shared-s7`; `master` does not have it.** It replaces the 2026-11-07 "Streaks: yes" and "Paid random rewards: yes" and the "To design" list with the meta design's two rules for both games (Covered Lot's Q103 and Q106, which answer Sealed Vials' questions 2 and 6) and the check before paid random rewards ship, from Q106's research. It brings §7's Covered Lot notes up to date from that design: the daily gold note, the rewarded-ad placements, K24's N and purchase side; and, outside §7, the meta line under "Coordination" and the ownership row. The user approves it at P14's gate (U16). Until then:
> - each `[P14 gate: …]` holds a figure that the economy simulator's re-run on P13's tester data sets, or that the user picks at the gate, with the bots' provisional value beside it;
> - whether lives, the life ad, Insight and the wallet bind both games or Covered Lot only is the user's choice (see "Lives, the life ad, Insight and the wallet").
>
> At the merge the figures are filled in, the choice is applied, and this block is removed.

Money types live in `PuzzleMeta`, which references nothing in the engine. `Interstitials.After` lives in the client-rules project, `src/PuzzleClient`, which references PuzzleCore and PuzzleMeta (TC7, TC15). The game-session and day counters live in the shared client package (`Shared.Client`), never in `PuzzleCore`. The engine sees only the counts. Covered Lot's P8 built PuzzleMeta and PuzzleClient as the sketches below show: every amount is an integer, and prices are inputs (Q43).

```csharp
public readonly struct Gold         : IEquatable<Gold>         { public int Value { get; } }       // never negative
public readonly struct CurrencyCode : IEquatable<CurrencyCode> { public string Iso4217 { get; } }  // "USD", "TRY", "JPY": three capital letters A-Z
public readonly struct ProductId    : IEquatable<ProductId>    { public string Value { get; } }    // store product id: printable ASCII, no spaces
public readonly struct Money        : IEquatable<Money>
{   // from the store product's localised price; minor units follow the currency (JPY has 0); never negative, always in a named currency
    public CurrencyCode Currency { get; } public long MinorUnits { get; }
}
public sealed record GoldPack(ProductId Product, Gold Contents, Money Price);  // refuses no product, no gold or no price (P8)
public static class RealMoney { public static RealMoneyLabel For(Gold price, IReadOnlyList<GoldPack> storefront); }
// RealMoneyLabel = Shown(Money Equivalent) | GoldNotSold (no gold pack in this storefront). Equivalent =
// ceil(price.Value × pack.Price.MinorUnits / pack.Contents.Value) for the smallest pack (fewest Contents, ties by
// ProductId ordinal), per currency, in long maths as (a × b + c − 1) / c. The maths is checked: an overflow throws.
// A storefront prices every pack in one currency and lists each product once; any other is refused (P8).
// Test: 150 gold with $1.99 = 600 gold → 50 USD cents. Formatting for display happens in the client.
```

- **Starting gold (both games, the report's values, unconfirmed):** 10 plain / 20 clue spike, +5 per star (1-3 stars, every win earns at least 1).
- **Daily gold note:** the report's ~150-200 gold a day assumes almost no stars. With at least 1 star per win, the floor is about 230 a day. With 2 stars per level it is about 290 a day, about 2 free rescues a day at the report's 150-gold spare (estimates). Each game re-derives it in the economy simulator. Covered Lot's P14 run measures the gold earned by play on days with campaign play: [P14 gate: the re-run's figures for the population mix and the regular player; the bots' run gave 235 and 286, so the estimate holds for the reference player]. The greybox measures gold earned per UTC day per tester (`gold_change`), which checks the re-run.
- **Caps (Q4):** at most 4 fail screens per game session. Rewarded ads: at most 1 per attempt (K8), none in the player's first game (K24), 2 per game session and 5 per UTC day. In Covered Lot the first game ends at the player's first won level (its P12, Q97): a lost or conceded level does not end it. Sealed Vials decides its own and records it here.
- **Game session (Q44):** runs from app foreground until the app has been in the background for 30 minutes. **Day:** the UTC day, with the same 00:00 UTC rollover as the daily (E1). The shared client package counts both and passes them into `OfferContext` / `RewardedAdCapState`, and into `LevelEndContext` for interstitials. The engine never reads a clock.

```csharp
// unity/shared-client/Runtime (P11): pure and immutable; the game reads the clock and passes each moment in.
public readonly struct UtcInstant { public long UnixSeconds { get; } public UtcDay Day { get; } }  // never before 1970
public readonly struct UtcDay { public long Number { get; } }                // days from 1970-01-01; rolls over at 00:00 UTC
public readonly struct GameSessionNumber { public int Value { get; } }       // 1 for the device's first session, then +1
public readonly struct DayAdCount { public UtcDay Day { get; } public AdCount Ads { get; } public AdCount On(UtcDay day); }  // 0 on another day
public sealed class PlayCounters
{   // FirstLaunch(at), Restore(...saved properties...); then Launched, Foregrounded, Backgrounded, FailScreenShown and
    // RewardedAdWatched, each (UtcInstant at), each giving the counts after it. A session ends after 30 minutes in the
    // background (a clock that went back counts no time); an event on another UTC day starts that day's count at zero.
    public GameSessionNumber Session { get; } public OfferCount FailScreensThisSession { get; }  // -> OfferContext
    public AdCount RewardedAdsThisSession { get; } public DayAdCount RewardedAdsOfDay { get; }  // the day of the latest event
    public RewardedAdCapState AdCap(UtcInstant now, FirstGame firstGame, AdCount thisAttempt);
}
```

**Confirmed by the user on 2026-11-07 (both games):**
- **Gold is sold for real money.** The gold packs and the starter pack are real IAP from soft launch on. Every gold price shows its real-money equivalent on the same screen (`RealMoney.For`). `GoldNotSold` is left only for a storefront that has no gold pack.
- **Pastel Rows' ad rules carry over:** interstitials under K8's caps, rewarded ads under K8, and a Remove Ads purchase. Since then, K8 and K24 apply in full, narrowed by Q43 (Q33): see the ad rules below.

**Ad rules from the Block plan.** K8, K24 and T33 are recorded in the Block project's `docs/plan-ve-kararlar.md` (read only). Their ad rules are translated from Turkish below. **Here:** marks each place where these games differ.

*K8, ads:*
- **Rewarded ads**, in four places in the Block game: a continue after a loss (1 ad continue per attempt); doubling a level's reward; a daily chest (1 extra chest a day); a life (+1 life, at most 3 a day).
  - **Here:** the fail screen is the rewarded-ad placement in both games (Q43), with the caps under "Caps" above (Q4). The meta design adds one more, K8's life ad: "+1 life" on the out-of-lives card (Covered Lot's Q104, under "Lives, the life ad, Insight and the wallet" below).
- **Interstitial limits:**
  - none in the first 3 days. **Here:** the 72 hours count as T33 and Q34 say below, and in Covered Lot as Q122 says;
  - only after a game or a level has ended (K24 sets the exact placement);
  - between two interstitials, at least 4 minutes and at least 3 completed games. **Here:** only won levels count as completed games (Q33);
  - at most 6 a day;
  - none within 5 minutes after a purchase or a rewarded ad;
  - none before or during a competitive attempt. **Here:** also none after a `DailyProof` or `Competitive` result (Q35);
  - Remove Ads turns interstitials off completely; the rewarded ad stays optional.

*K24, the ad rules:*
- **Network:** AdMob through the official Unity plugin, with its version pinned. No other ad network at launch; more networks come later through AdMob mediation, once there is soft-launch data. No banner, app-open or rewarded interstitial ads.
- **Placement:** the interstitial shows once the attempt is final, after a transition of about 1 second with taps locked, only if the ad has loaded, and **before** the result screen opens, because of a Google Play rule (K8's note). K8's numbers do not change. **Here:** after wins only (Q32). `Interstitials.After` decides only once the attempt is final; the 1 s lock and the "only if loaded" check are client work (Q32; Covered Lot P15).
- **After a purchase:** no interstitial for 7 days after each purchase.
- **Remove Ads by spend:** Remove Ads switches on by itself once the player's total spend reaches its price. A refund of Remove Ads brings the interstitials back.
- **Rewarded-ad day limit:** once a player has watched N rewarded ads in a day, no interstitial shows for the rest of that day. N comes from the economy simulator. **Here:** the day is the UTC day, and N = [P14 gate: the re-run's N; the bots' run kept the starting 3 (Q33) as the smallest N that keeps at least 90% of the interstitials shown with no limit: 93%, where N = 2 keeps 77%], from Covered Lot's simulator (P14). `Interstitials.RewardedAdDayLimit` holds it for both games.
- **The first game:** everyone is asked once, after the first finished game, a neutral birth-year question, and only the age band is stored. So no ad continue is offered in the player's first game (a small exception to K8's first placement); the gold continue stays open. **Here:** in Covered Lot the first game ends at the first won level (Q97; see "Caps").
- **Consent and content:** Google's consent form in the EEA, the UK and Switzerland. No personalised ads under 18. Ad content is capped at G under 13 and at PG for everyone else, and the gambling, alcohol, social casino, dating, "get rich quick", sexual reference and sensational categories are blocked. **Here:** K24's own consent card for Turkey (KVKK) and its seller clause are not carried over, because the Block decision K37 voided them for the same accounts (Covered Lot plan, Appendix C change 9).
- **iOS tracking (ATT):** asked only of players 18 and over, after the first finished game and the regional consent; refusing changes nothing. On Android, the advertising-id permission stays and is managed with the consent.
- **Here (Q43):** K24's purchase side (the products and prices, its rule of no random products and no subscriptions, the 28-day pass, the under-18 purchase gate, the IAP plugin and its version, refunds of gold) is decided in production. Its rule of no random products holds at release in both games (Q106, below). Covered Lot decided the rest of its own in its P14 (Q109, Q110): its products and prices (its brief), with no pass and no subscription at release; real-money purchases off by default while the player's age band is under 18 or not yet known, until a parent turns them on; refunded gold taken back down to zero, never below. Its P15 picks the IAP plugin and its version. Sealed Vials decides its own. Prices are inputs.

*T33, days and anchors:* daily counters reset at 00:00 UTC (E1), and weeks start on Monday at 00:00 UTC (K9). K8's "first 3 days" are 72 hours from the moment the server created the account, and a device with no account sees no interstitials. **Here:** with no account, the 72 hours count from the app's first launch (Q34). In Covered Lot they count from the earlier of the account's creation and this phone's first launch; the game passes that time (Q122; see the note under the sketch below).

**Interstitials and Remove Ads (both games):**
- **Rules:** `Interstitials.After` applies K8's caps and K24's ad rules above, with the differences marked (Q33, Q43). An interstitial comes only after a won level (Q32, Q33), decided once the attempt is final. Never on the fail path (between a fail and its offer, or right after a rescue), never after a `DailyProof` or `Competitive` result (Q35), and never during onboarding: onboarding is an input, and the difficulty pass sets its range (TC7; Covered Lot P10). The fail screen keeps the rewarded ad only, so the one Black Hat moment stays a single, opted-in offer.
- **Remove Ads:** a non-consumable, restorable purchase that removes interstitials only (K8). It also switches on by itself once total spend reaches its price, and a refund brings the interstitials back (K24). The rewarded ad stays an opt-in choice on the fail screen, with the same caps. It is sold in the shop beside the gold packs, never on the fail screen and never chained after another purchase.
- **Greybox:** no interstitials and no ads SDK. `Interstitials.After` and its tests are built in Covered Lot's P8; the ads SDK comes in P15.
- **Types:** `Interstitials.After` decides the ad slot; the engine never does.

```csharp
// src/PuzzleClient (P8): pure, with integer inputs, and it never reads a clock (TC7, TC15).
public enum RemoveAdsPurchase { NotOwned, Owned }            // from the store receipt: bought or restored; a refund: NotOwned
public enum AdEntitlement { Standard, AdsRemoved, AdsRemovedBySpend }  // AdsRemoved: Remove Ads owned (K8); AdsRemovedBySpend:
                                                             // the net spend reached its price (K24). A refund takes either back
public sealed record RemoveAdsState(RemoveAdsPurchase Purchase, Money NetSpend, Money Price);  // one currency; the net spend
                                                             // is every purchase less every refund; the price is an input (Q43)
public static class RemoveAds { public static AdEntitlement EntitlementOf(RemoveAdsState state); }
// Decided when a purchase, a restore or a refund lands, and kept: Remove Ads switches on by itself (K24), so a later price
// change does not take it back. A refunded Remove Ads keeps interstitials off only while the rest of the spend reaches the
// price. Counting a spend in other currencies into the price's is K24's purchase side (Q43; Covered Lot P14 and P15).
public readonly struct Duration { public long Seconds { get; } }  // whole seconds, never negative; the client clamps a clock that went back
public enum OnboardingStage { InProgress, Completed }        // the difficulty pass sets onboarding's range (TC7, P10); the client says which side
public sealed record SinceLastInterstitial(Duration Elapsed, WonLevelCount WonLevels);  // won levels since, the one just ended included
public sealed record InterstitialCapState(                   // build it with named arguments: the four times share one unit
    Option<Duration> SinceAccountCreated, Duration SinceFirstLaunch,  // None: no account, so the 72 hours count from the first launch (Q34)
    Option<SinceLastInterstitial> LastInterstitial,           // None before the first interstitial
    Option<Duration> SinceLastPurchase, Option<Duration> SinceLastRewardedAd,  // None before the first
    InterstitialCount InterstitialsThisUtcDay, AdCount RewardedAdsThisUtcDay);
public sealed record LevelEndContext(PlayMode Mode, Outcome Outcome, OnboardingStage Onboarding,
                                     AdEntitlement Entitlement, InterstitialCapState Caps);
public enum InterstitialSkipReason
{
    AdsRemoved, AdsRemovedBySpend, NotAWin, CompetitiveMode, Onboarding, FirstThreeDays, RecentPurchase, RecentRewardedAd,
    RewardedAdDayLimit, InterstitialDayLimit, TooSoonAfterLastInterstitial, TooFewWinsSinceLastInterstitial,
}
// One reason per rule, in the order After checks them, so a level that breaks several gets the first (TC15). CompetitiveMode
// replaced the first sketch's DailyMode and covers DailyProof and Competitive results (Q35); its CapReached became the seven
// reasons after Onboarding. The onboarding input took the place of the first sketch's level index, which no rule read.
public abstract record InterstitialSlot
{
    private InterstitialSlot() { }
    public sealed record Show : InterstitialSlot;
    public sealed record Skip(InterstitialSkipReason Reason) : InterstitialSlot;
}
public static class Interstitials { public static InterstitialSlot After(LevelEndContext context); }  // pure
// The limits: 72 hours from the account's creation (an account made later starts them again, as T33 counts from it) or,
// with no account, from the first launch; 7 days after a purchase (K8's 5 minutes inside them); 5 minutes after a rewarded
// ad; 3 rewarded ads (Q33) and 6 interstitials per UTC day; 4 minutes and 3 won levels between two interstitials. Only
// Campaign, Casebook, WeeklyTwist and Siege results may show one, so an enum value outside its set shows none. A rescue
// continues the attempt, which is decided only when it ends, so a level won after a rescue counts as any won level.
// Here: SinceAccountCreated is what the caller passes as the time since the first days began. In Covered Lot, with an
// account, it is the longer of the account's age and the time since this phone's first launch, so the 72 hours count from
// the earlier of the two (Q122, reading 2). The restart above stays T33's default; Sealed Vials decides its own.
```

**Decided by the user on 2026-11-07, second round (both games):**
- **Lives: yes**, with a refill timer.
- **One currency for now:** gold only (K12 holds, for now).
- **No boosters in competitive modes:** K7 holds.

The same round's "Streaks: yes" and "Paid random rewards: yes" (for example chests or packs) went to the meta design, whose two rules below replace them. E9 still does not carry over to these games.

**Settled since then:**
- **The daily's counted attempts:** N = 1, in both games (Q9, §8).
- **K24:** it applies in full, narrowed by Q43 (Q33). Its ad rules are above, and its purchase side is decided in production. Under it the games are 13+ (K24's audience), with a minimum of iOS 15 (K24's floor; Covered Lot re-checks it against the chosen Unity LTS in P11, and did so early at its simple UI's gate: Unity 6.3 players need iOS 15 or later). K24 allows no subscriptions, only a 28-day non-renewing pass; that is part of the purchase side. Real-money equivalents on gold prices were confirmed on 2026-11-07 (above).

**The meta design's rules for both games** (Covered Lot's P14: Q103 and Q106, which answer Sealed Vials' questions 2 and 6). The Sealed Vials session had not started, so they came to the user without it (U16). It takes them when it starts, and a rule it needs to differ comes to the user as a new shared change.
- **The streak is the daily's (Q103).** It counts the UTC days on which the player solved the daily (`DailyProof`), on any attempt: a practice retry (`counted = false`) counts for the streak, and "X% solved it unaided" still counts the first attempt only (§8). A game whose daily does not ship counts the days with at least one Campaign win instead.
  - One missed day in any 7 is forgiven, automatically and for free. After a longer gap the running count quietly starts again, and "Days solved" and "Best streak" never go down.
  - Rewards come at totals of days solved that never reset (7, 30, 100 and 365), each as gold and a skin, and are never taken back. The running count itself pays nothing. Each game sets the gold in its own economy. Covered Lot: [P14 gate: the streak's gold at the four totals; the lead's proposal, not derived, is 100, 300, 1,000 and 3,650].
  - No paid freeze or repair, and no notification. The daily sells no rescue (K7), so a streak can never be bought.
  - It shows only on the daily's own screens and the stats screen, never on the fail screen, the map or the HUD. A setting hides it. Players whose age band is under 18 see "Days solved" and "Best streak", but no running count.
- **No paid random rewards at release (Q106).** Every reward has fixed contents, earned ones included (the daily's gold, the streak's totals, milestones), so no odds table is needed, and K24's rule of no random products holds. Even a cosmetic chest bought with gold would rate a game PEGI 16 instead of 12 (the check below). They can come later only if the user accepts the higher ratings they bring, and then only on these conditions:
  - cosmetics only; tokens and any other power only as earned rewards;
  - only for players whose age band is 18 or older, and off in every market that restricts them;
  - each item's odds on the purchase screen, equal to the server's table; no duplicates; every item also sold directly for gold;
  - sold in the shop only, never on the fail screen and never chained after a continue;
  - no reveal that borrows a game's own reveal (in Covered Lot, the cover lift's look or sound);
  - the rating questionnaire answered again, and the store listing's label added.

**Check before any paid random reward ships.** From the research for Q106 (2026-11-30; some of it through law firms' summaries, as Covered Lot's round marks); not legal advice. Each market is checked again before they ship.
- Ratings: PEGI rates paid random items 16, sometimes 18, and counts items bought with an in-game currency as paid. Australia rates games with them M or higher, and Brazil's ClassInd 18. The ESRB adds "In-Game Purchases (Includes Random Items)".
- Stores: both require each item's odds to be shown before purchase (App Store guideline 3.1.1; Google Play's payments policy), and South Korea requires them on the purchase screen. The UK's advertising regulator requires "contains loot boxes" on the store listing.
- Markets: Belgium treats paid loot boxes as gambling, and Brazil's ECA Digital bans them in games minors are likely to use. The EU's Digital Fairness Act proposal (COM(2026) 1100, not law) would switch them off for minors and give every player an off switch.

**Lives, the life ad, Insight and the wallet** (Covered Lot's P14: Q102, Q104, Q105 and Q108).

*Draft, open at P14's gate: these answers go in either as Covered Lot notes or as rules for both games, and only this heading's scope changes with the choice. The options: (1) all four as Covered Lot notes, and Sealed Vials decides its own; (2) all four for both games, each game setting its own numbers; (3) the wallet for both games, and the other three as Covered Lot notes. The lead recommends (3); the reasons are in Covered Lot's gate packet (`CoveredLot/docs/grilling/p14/gate.md`).*
- **Lives (Q102), with free routes only:** [P14 gate: the maximum and the refill; the starting values are 5 lives with one back every 30 minutes, the simulator's test gives 6 with the same refill, and the user chooses 5 or 6], with a full set once onboarding ends (in Covered Lot, when level 20 is won).
  - A life is spent only when a Campaign attempt fails on a level not yet won, at the fail and whatever the player picks next, and a rescue never gives it back. Retries, restarts, concedes, quits, replays of won levels and the other modes are free.
  - At 0 lives, only starting another unwon level waits. The fail screen does not change: its free retry stays, and it never shows a lost life. The out-of-lives card shows the timer, offers the life ad, and links to the daily and to won levels.
  - Lives are never sold: no gold or real-money refill, no "unlimited lives", none in a pack. Nothing notifies about them.
- **The life ad (Q104):** "Watch an ad: +1 life", on the out-of-lives card only. One ad gives one life, at most 3 a UTC day, inside the caps above (none in the first game, 2 a game session, 5 a UTC day). It is never a life offer on the fail screen, and never a pop-up of its own. No ad doubles a reward, and there is no ad chest.
- **Insight (Q105):** a small stock of charges, not a currency: [P14 gate: 3 when it is taught, one more for every 3 covered levels won and for each daily solved, at most 3 held; the simulator keeps these starting values]. It is never sold, and no ad or random reward gives a charge. A peek changes no stars, and the stats count covered levels won without one, with no penalty. Its use stays as §2 says. Covered Lot teaches it the first time a player stalls (20 seconds idle) or fails on a covered level, or else at level 27, its first D2 level.
- **The wallet (Q108):** each app keeps its own gold, starter pack and products, and nothing moves between Covered Lot and Sealed Vials. Google Play's payments policy limits a virtual currency to the game it was bought for. A cross-promotion may give a skin, never gold.

**Engine placement:** lives, the streak, Insight charges and any chest are meta (`PuzzleMeta`, `Shared.Client`, the server), never `PuzzleCore`, and the engine never reads a clock. A chest's draws would happen on the server, with a versioned odds table the client cannot predict.

**Still to do:** none of this is built, and the greybox has none of it. Covered Lot's brief holds its design, and Covered Lot builds it in P15; its analytics events join §5 then, by addition. Sealed Vials' brief takes it when that session starts.

### 8. Mode rules and the daily

- Only `Campaign` allows `TakeSpare`, `Rewind` and `UseInsight`. The validator enforces this for every other `PlayMode` (K7).
- **Daily (both games; the Proof and the Daily Lot are both `DailyProof`):**
  - It rolls over at **00:00 UTC** (E1).
  - **Board (one format for both games, Q183):** records name the day's board as the one-level pack `daily-{game}-{yyyy-MM-dd}` (UTC date, built like a stream key), level `daily-{game}-{yyyy-MM-dd}-0000`, with its fingerprint (§2). The board is not built from that name: the engine and its inputs are public, so a seed from the date (`Seed.ForPack` of that pack id) would let anyone build any future day's board. Each game's server serves it from a hidden pool instead, which `gen` builds offline under a pack id drawn at random for each run and never served, and it serves each board only on its own day. On a daily level, §5's `seed` (`Seed.ForPack` of the pack id) is not the seed its board was built from.
  - Only the **first attempt** counts toward "X% solved it unaided": N = 1 counted attempt, in both games (Q9). Later retries are practice: they are logged with `proof_result.counted = false` and not counted.
  - Rule of Rows chose 1 because a rule board's answer is revealed after the first attempt; K9's block daily uses 3.
  - No interstitial follows a `DailyProof` result (Q35, §7).

## Shared plan

The dated shared plan and the cross-game decision that stood here are retired, and the hybrid options shrink to the idea below. Each game has its own plan, with phases and gates and no dates (Q50):
- **Covered Lot:** `CoveredLot/docs/development-plan.md`.
- **Sealed Vials:** its own plan, written in the Sealed Vials session (Q50, Q56).

What changed:
- **In parallel:** the two games are built in parallel, each by its own Claude Code session (Q46). The old rule of one queue, Covered Lot first and Sealed Vials after it, no longer holds.
- **No cross-game decision:** the cross-game table and the joint-playtest gate are retired. Each game passes its own greybox bands and goes to its own release (Q52).
- **The hybrid stays an idea for later** (Q52): both games in one app, with sort and jam levels in one sawtooth map, or a jam-to-sort rule set as a new rules module that keeps `Sort` and `Jam` independent. Nothing is built for it.
- **The old "Done when" lines are gates now** (Covered Lot plan, Appendix C change 5). This is where each one stands:

| Old work | Done when | Gate now |
|---|---|---|
| Engine scaffold: guards, ids and counts, `Pcg32` and seeds | The guards fail on a planted `float` and a planted `System.Random`; golden values pass; the tests pass under tr-TR and sv-SE | Met before the plans. Each new Unity-bound project repeats the planted-type check (Covered Lot P5, P6 and P8), and every phase runs the tests in both cultures |
| Jam Stage 0 and the rules core | Stage 0 log and table written; the Jam golden rule tests, the apply/rewind property and the key-split test pass | Rules core and tests: met before the plans, with r=1 frozen (Q7). Stage 0's desk log: `CoveredLot/docs/stage0-originality.md`. The "Differs?" table: Covered Lot W1 |
| Records, `PuzzleEvent` and replay | A hand-written record replays to `Valid(Won)`; golden replays pass | Met before the plans. The validator project: Covered Lot P6 |
| Solver and `bench` | Solver ⇔ validator test passes; p50/p99 solve times recorded at 8×8 | "The solver and the validator agree": Covered Lot P6. Solve times at 8×8: met in Covered Lot's P9 (`bench`) |
| Jam plain generator and pack writer | `gen` makes 1,000 plain levels, all `Solved` under `validate`, with zero loader rejects; generation rate recorded | Pack writer: Covered Lot P7. The 1,000-level gate run and the generation rate: met in Covered Lot's P9 |
| Near miss, spare limit, rewind reach, fail offer, grades, playouts, fail cause | Offer-eligibility, near-miss-soundness and spare-limit tests pass | Met before the plans. `FailCause`: met in Covered Lot's P2. Grades: met in Covered Lot's P4 |
| Testers and default budgets | Tester list; budgets set | Default budgets: met in Covered Lot's P9 (`LotBudgets`). Testers: P12 (greybox) and P15 (closed test) *(2026-12-08, Covered Lot's Q160: the greybox has no testers; a bot and the owner's own play stand in, and P15 still recruits for the closed test.)* |
| Jam clue layer, bots, engineering gate and greybox pack | Covered levels `Unique` and `Graded`; engineering gate passes; first calibration table | Clue layer: met before the plans; each covered slot at its exact rung: met in Covered Lot's P3. First calibration table: P5. Engineering gate: met in Covered Lot's P9. Greybox pack: met in Covered Lot's P12 item 2 (`packs/jam/greybox`) |
| Sort Stage 0, plain core and generator | Sort golden rule, solver ⇔ validator and golden pack tests pass; 1,000 plain levels `Solved` | The Sealed Vials plan |
| Covered Lot `Play` scene and greybox | The Covered Lot greybox | Covered Lot P12's gate; the test itself is P13 |
| Sort clue layer, bots, `Play` scene and greybox | The Sealed Vials greybox | The Sealed Vials plan |
| Joint playtest | The cross-game decision | Retired (Q52) |
| Paid creative test (Stage 2) | | Covered Lot: decided in P16 with the rest of Q49, or brought forward at P13's gate |

## Coordination between the two sessions

Covered Lot and Sealed Vials are built in parallel, each by its own Claude Code session with its own plan (Q46, Q50). The Sealed Vials session starts after Covered Lot's P0, with its own `HANDOFF.md`, its worktree and a session card. It opens with its own grilling (Q39) and Sort Stage 0 (Q56), and its `HANDOFF.md` points here instead of copying these rules (Q56). Both sessions follow them; they come from the standing rules of Covered Lot's plan.

- **Worktrees (Q53):** the Covered Lot session works in `CoveredLot/puzzle-engine`. The Sealed Vials session works in a git worktree of the same repo at `SealedVials/puzzle-engine`, cut from `master` after P0.
- **Branches (Q1):** each phase that changes a repo gets its own branch, cut from `master` and merged once its checks pass. Neither worktree rests on `master`: each stays on its own branch between phases, because git won't update a branch that another worktree has checked out.
- **Merging:**
  1. Merge `master` into the phase branch and re-run the checks. Each session takes in the latest `master` before merging (Q53).
  2. Fast-forward `master` with `git fetch . <branch>:master`. If git refuses, `master` has moved: take it in again and repeat.
  3. Push `master` to GitHub.
- **Checks before a merge:** `dotnet test` under tr-TR and under sv-SE, no build warnings, and `dotnet build clients/Playtest`. Before an engine phase is merged, a read-only review checks the change, and hand-made mutants of the new code each make the tests fail (Covered Lot plan, Appendix C new item 2).
- **Shared parts:** PuzzleCore; the root namespace of `PuzzleCore.Bot` (Q75); the build files and the test setup; the golden pins, the calibration pins and the bot bands; this file; the shared client package; the Unity editor version.
- **Contracts (Q53):** every change to a shared part is small and additive, PuzzleCore included, and it is merged as soon as its checks pass. The exceptions:
  - P3's removal of `ForUnknownCount` (Q5), the one exception approved with the plan. Done in Covered Lot's P3: with the user's approval it was merged without waiting for the note to the Sealed Vials session, since nothing on that session's branch used it. The note went to the user to pass on;
  - re-pins, and edits to this file, that the user approves.

  Any other contract change is raised with the user first.
- **Pins and bands:** a golden hash or another shared pin is never re-pinned without the user's approval, and bot bands are never re-recorded without it (Q53; Covered Lot plan, Appendix C change 7). Stop and ask first.
- **Meta and economy:** meta rules and economy numbers kept in this file change only through small shared changes, agreed by both sessions and approved by the user (Covered Lot P14). The one exception: Covered Lot's P14 change came to the user without the Sealed Vials session, which had not started (U16); that session takes it when it starts.
- **Records:** at each gate, each session adds a line to its own `HANDOFF.md`: the phase, the merge commit, the test counts in both cultures, and any approvals given. A phase that changes a type sketched here updates the sketch in the same branch.
- **Playtest:** only one session runs the playtest on port 5019 at a time.
- **Machine rules:** the rules for the machine both sessions run on (its other projects, its drives and its network mappings) live in each session's `HANDOFF.md`, not in this public file (U5, U6, U8).
- **Public repos (U8):** the engine repo and the game repos are public on GitHub until near the end of the project. No commit may hold a secret or personal data: no keys, keystores, passwords, tokens, or store or service credentials, and no personal email or machine-specific path. A scan of the commits runs before each push to `master`.
- **Workflows:** multi-agent workflows use 2 agents unless the user says otherwise (U9).

### Who delivers each shared piece

| Shared piece | Delivered by | In | Until then, the other session may assume |
|---|---|---|---|
| The rewind fence for Covered Lot (`JamRules.RewindFence` = `AtReveal`) | Covered Lot session | P1 (delivered) | `Attempt` already applies `AtReveal` for a game that names it. Sort names it, and adds `LayerRevealed` to the reveals `Attempt` sees, with its events |
| `FailCause`, next to `FailAnalysis`, and `losing_move_back` in `fail_detail` | Covered Lot session | P2 (delivered) | `FailAnalysis.CauseOf`, `FailCause` and `IHiddenMoveCheck` are in PuzzleCore. Each game supplies its own position solver and `IHiddenMoveCheck` (TC1); Sort's follows its label in §2 once its session settles it |
| The deduction ladder in code: `LotClues` switched; `ForUnknownCount` and the third definition removed | Covered Lot session | P3 (delivered) | `LotClues` grades on the §2 ladder, steps included (Q57–Q61), and the covered sample is re-pinned. `DeductionRung` points to §2 and `DeductionRungs.ForUnknownCount` is gone. A Sort grader follows §2's text, steps included |
| Grades: `PlanGrade`, `LevelGrade`, `LevelKind`, the presentation file, level ids `{packId}-{slot:0000}` | Covered Lot session | P4 (delivered) | `PlanGrade`, `LevelGrade` and `LevelKind` are in `PuzzleCore.Search`, with fixed names in `ContractNames`; `LevelId.For` builds slot ids; `PuzzleCore.Packs` writes and reads the presentation file. A Sort level is a Think level when it has sealed vials, and its grade has no `PeakPar` |
| `PuzzleCore.Bot`, `BotRunner` and `sim` | Covered Lot session | P5 (delivered) | The root namespace holds `BotProfile`, `BotSearch` (`Limited`, `FullSolver`, `Habit`), `IBotPolicy`, `BotRunner`, `BotRun`, `BotStep`, `BotStreams` and `BotNames`, and `RunGuard` is in `PuzzleCore.Play`. Sort's profiles and bots are the Sealed Vials session's: they go in their own namespace, with their profile names appended to `BotProfileId`. `sim` and its reports are Covered Lot's (`PuzzleCore.Gen`) |
| `PuzzleCore.Validation` (`IReplayValidator`), `InsightUnavailable`, the hidden-cell interface and `validate` | Covered Lot session | P6 (delivered) | The interface (`IInsightRules`) is optional, so Sort's rules keep compiling without it (TC6). Whether the Insight refusals bind Sealed Vials is decided in its grilling. The validator reads Covered Lot's records; Sort's join with its module |
| The JSON pack container, `generatorVersion`, the pack writer in `PuzzleCore.Gen` and the golden pack pin | Covered Lot session | P7 (delivered) | `PackFile`, `PackJson`, `PackVersion` and `GeneratorVersion` are in `PuzzleCore.Packs`, and `LevelFingerprint.OfText` fingerprints a level text. Sort's packs use the container with game `Sort` (Q29), written by Sort's own writer. Jam's writer (`LotPackWriter`), build report and golden pins are Covered Lot's |
| `PuzzleMeta` and the client-rules project `src/PuzzleClient` (`Interstitials.After`) | Covered Lot session | P8 (delivered) | `PuzzleMeta` holds `Gold`, `CurrencyCode`, `Money`, `ProductId`, `GoldPack` and `RealMoney.For`; `PuzzleClient` holds `Interstitials.After` and `RemoveAds.EntitlementOf`, as §7 sketches them. Both games use them as they are; prices are inputs (Q43) |
| `bench`, the default `NodeBudget`s and the PuzzleCore-family consumer compile test | Covered Lot session | P9 (delivered) | Covered Lot's defaults are `LotBudgets` in `PuzzleCore.Jam`; shared code still takes every budget from its caller. Sort measures its own budgets as its core is built. The consumer compile test loads every project in `ProjectRules.UnityBoundProjects`, so Sort's modules join it there |
| Meta rules and economy numbers in §7 | Covered Lot session, approved by the user; the Sealed Vials session had not started, so it takes them when it starts (U16) | Covered Lot: P14 (delivered at its gate) | §7's streak (Q103) and paid random rewards (Q106) bind both games, and "Lives, the life ad, Insight and the wallet" says which of those bind Sealed Vials. None of it is built. A rule Sealed Vials needs to differ comes to the user as a new shared change |
| The pack map (`pc-pack-map`), `PackProgress` and a pack's next version | Covered Lot session | P15 (delivered early) | `PackMap`, `PackMapJson` and `PackProgress` are in `PuzzleCore.Packs` and take game `Sort` too; `LevelId.SlotIn` is beside `LevelId.For`. Sort's writer builds its maps with `PackMap.Between`. Jam's `LotPackWriter.NextVersionOf` and `LotPackFiles.Write(pack, directory, released)` are Covered Lot's |
| The shared client package (`Shared.Client`) | Whichever session reaches its Unity work first; the other extends it additively | Covered Lot: P11 (delivered) | `unity/shared-client` (`com.saturnwave.shared-client`, namespace `SharedClient`) holds `PlayCounters` (Q4, Q44) with `UtcInstant`, `UtcDay` and `GameSessionNumber`, and its own EditMode tests with their culture guard; `src/Shared.Client` builds the same files under the engine's guards. The interstitial counts that `LevelEndContext` needs join it with the ads SDK (Covered Lot P15), and the offer-screen logic, the analytics adapter, input and the UI kit as the games build them, by small additions |
| The Unity editor version | Whichever session reaches its Unity work first | Covered Lot: the simple Unity UI after P5 (delivered) | Unity 6000.3.29f1, recorded below |
| Sort's modules: `PuzzleCore.Sort`, Sort's events, its position solver, `SortClues`, its generator and its bots | Sealed Vials session | The Sealed Vials plan | Covered Lot assumes nothing from them. Any PuzzleCore change they need is small and additive (Q53) |

**Unity editor version:** **6000.3.29f1** (Unity 6.3 LTS, changeset `96d2fe17529c`). Covered Lot chose it when it started its Unity work, the simple Unity UI right after P5, because 6.3 was then the newest LTS (Q36). The other session uses the same version (Q55). Covered Lot's P11 created the shared client package (`unity/shared-client`).
