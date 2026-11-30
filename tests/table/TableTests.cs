using System.Text.Json;
using House.Core;
using House.Screens.Logic;
using House.Table.Logic;

public class TableTests
{
    [Fact]
    public void QuietWindowShrinksWithRepetitionAndWidensWithAssist()
    {
        var timing = new TimingConfig(0.6, 1.0, 2.0, 0.4, 0.62, 0.045, 0.06, 0.12, 0.7, 0.08);
        timing.Validate();
        QuietWindow baseWindow = timing.WindowFor(repetitions: 0, extended: false, gloves: false);
        QuietWindow repeated = timing.WindowFor(repetitions: 3, extended: false, gloves: false);
        QuietWindow assisted = timing.WindowFor(repetitions: 0, extended: true, gloves: false);
        if (!baseWindow.Contains(0.51) || baseWindow.Contains(0.2)
            || (repeated.End - repeated.Start) >= (baseWindow.End - baseWindow.Start)
            || (assisted.End - assisted.Start) <= (baseWindow.End - baseWindow.Start))
            throw new InvalidOperationException("Timing quiet window narrowing and assist bounds failed.");
    }

    [Fact]
    public void MagnetContactGainsDoseAndSpendsCharge()
    {
        var wheelRules = new WheelInputRules(
            PeriodSeconds: 3.2,
            DurationSeconds: 10,
            ContactWidth: 0.025,
            MagnetDrain: 0.28,
            PedalDrain: 0.16,
            MagnetHeat: 0.65,
            PedalHeat: 0.38,
            Cooling: 0.42,
            PedalSpeed: 0.38,
            DoseThresholds: new[] { 0.12, 0.30, 0.52 },
            ExposureHeat: 0.8,
            AssistedContactMultiplier: 1.6);

        var magnet = new WheelManipulation(wheelRules, WheelTool.Magnet, targetIndex: 0, radius: 2, assisted: true);
        magnet.Tick(0.25, held: true, paused: false);
        magnet.Tick(0.25, held: false, paused: false);
        WheelGestureResult wheelResult = magnet.Finish();
        if (wheelResult.Dose <= 0 || wheelResult.Charge >= 1 || wheelResult.PeakHeat <= 0 || wheelResult.Exposed)
            throw new InvalidOperationException("Wheel magnet charge, dose and cooling checks failed.");
    }

    [Fact]
    public void DiceReleaseNearTheMarkHasHighQuality()
    {
        var diceRules = new DiceInputRules(1.25, 0.08, new[] { 0.38, 0.64, 0.50 }, 0.45, 1.4, 0.9);
        var diceThrow = new DiceThrowControl(diceRules, rim: 0, assisted: false);
        diceThrow.Tick(0.475, held: true, paused: false);
        DiceThrowResult throwResult = diceThrow.Release();
        if (!throwResult.Thrown || throwResult.Quality < 95 || throwResult.Exposed)
            throw new InvalidOperationException("Dice rim throw near ideal power must yield high quality without exposure.");
    }

    [Fact]
    public void CoinFlickStartsWithTheConfiguredLayout()
    {
        var flickConfig = new CoinFlickConfig(
            Title: "Фішки на сукні",
            Width: 720, Height: 400, Radius: 10, MaximumSpeed: 620, Friction: 450, Restitution: 0.9,
            FixedStep: 1.0 / 240.0, StopSpeed: 1.5, MaximumRollingSeconds: 8, CollisionPasses: 3,
            TargetScore: 2, MaximumShots: 40, MinimumPower: 0.05, OpponentThinkSeconds: 0.9,
            OpponentOvershoot: 12, VisitorPrize: 5m, HitScore: 1, BankScore: 2, MaximumRunHits: 3, FoulPenalty: 1,
            Profiles: new[] { new FlickOpponent("patient", "Обережний гість", 35, 0.18, 0.07) },
            Layouts: new[] { new FlickLayout("night_felt", new[] { new FlickPoint(120, 200), new FlickPoint(320, 200), new FlickPoint(520, 200) }, Array.Empty<FlickCup>()) });
        flickConfig.Validate();
        var flickGame = new CoinFlick(flickConfig, new SeededRandom(7));
        if (flickGame.Coins.Count != 3 || !flickGame.Start() || flickGame.State != FlickState.Aiming)
            throw new InvalidOperationException("CoinFlick must initialize configured coins and transition to Aiming on Start.");
    }

    [Fact]
    public void ExercisesAcceptTheMatchingTimingCardStakeOrPath()
    {
        var sleightRules = new SleightRules(
            ResultSeconds: 1.15, BoldWindowMultiplier: 0.72, BoldRewardMultiplier: 2,
            MaximumDifficulty: 2, DifficultyWindowPenalty: 0.1, TimingHits: 2, SweepSeconds: 1.5,
            TrackSwaps: 3, SwapSeconds: 0.48, WarningSeconds: 0.3, ExposureLimit: 0.32,
            PressureRise: 0.58, PressureFall: 0.3, HeatRise: 0.78, HeatFall: 0.95, SettleSeconds: 0.48,
            FocusSpeed: 0.65, FocusRadius: 0.13, FocusTargetSpeed: 1.25, TraceRadius: 0.105,
            TraceDwell: 0.16, RhythmLead: 1.1, RhythmSpacing: 1.05, RhythmJitter: 0.15,
            PerfectThreshold: 0.82, Denominations: new[] { 5, 10, 20, 25 }, TraceNodes: 6,
            TraceAspect: 3.806451612903226, TraceSeconds: 14);
        var microConfig = new MicroChallengeConfig(6, 1.1, 0.24, 1.8, 1.5, 0.9, 4, sleightRules);
        microConfig.Validate();

        // 1. Ритм руху (Hold під відведеним поглядом)
        var holdChallenge = new MicroChallenge(MicroInput.Hold, microConfig, new SeededRandom(11));
        for (int i = 0; i < 600 && !holdChallenge.Finished; i++)
        {
            holdChallenge.Holding = holdChallenge.SafeGaze && !holdChallenge.GazeWarning;
            holdChallenge.Tick(0.01, paused: false);
        }
        if (!holdChallenge.Finished || !holdChallenge.Success)
            throw new InvalidOperationException("Hold micro-challenge must succeed when holding only during safe gaze.");

        // 2. Стеження за картою (Track)
        var trackChallenge = new MicroChallenge(MicroInput.Track, microConfig, new SeededRandom(12));
        trackChallenge.Tick(3.2, paused: false);
        if (!trackChallenge.TrackReady)
            throw new InvalidOperationException("Track challenge should finish shuffling before 3.2s.");
        trackChallenge.Submit(trackChallenge.TrackedSlot);
        if (!trackChallenge.Finished || !trackChallenge.Success)
            throw new InvalidOperationException("Track micro-challenge must succeed when selecting the tracked ten.");

        // 3. Змінена ставка (Search)
        var searchChallenge = new MicroChallenge(MicroInput.Search, microConfig, new SeededRandom(13));
        searchChallenge.Tick(1.2, paused: false);
        int changed = searchChallenge.ChangedStack;
        int origAmount = searchChallenge.OriginalAmounts[changed];
        int denomIndex = searchChallenge.Denominations.ToList().IndexOf(origAmount);
        searchChallenge.Submit(changed);
        searchChallenge.Submit(denomIndex);
        if (!searchChallenge.Finished || !searchChallenge.Success)
            throw new InvalidOperationException("Search micro-challenge must succeed when naming changed stack and original stake.");

        // 4. Пам'ять карт (Memory)
        var memoryChallenge = new MicroChallenge(MicroInput.Memory, microConfig, new SeededRandom(14));
        memoryChallenge.Tick(1.2, paused: false);
        foreach (int symbol in memoryChallenge.Sequence)
            memoryChallenge.Submit(symbol);
        if (memoryChallenge.Finished || !memoryChallenge.MemoryReady)
            throw new InvalidOperationException("Memory must collect the whole answer before confirmation.");
        memoryChallenge.ConfirmMemory();
        if (!memoryChallenge.Finished || !memoryChallenge.Success)
            throw new InvalidOperationException("Memory micro-challenge must succeed when reproducing the exact sequence.");

        var editableMemory = new MicroChallenge(MicroInput.Memory, microConfig, new SeededRandom(14));
        editableMemory.Tick(editableMemory.ObserveSeconds + 0.01, paused: false);
        for (int i = 0; i < editableMemory.Sequence.Count; i++)
        {
            int digit = editableMemory.Sequence[i];
            editableMemory.Submit(i == 2 ? (digit + 1) % 4 : digit);
            if (editableMemory.Finished)
                throw new InvalidOperationException("A digit must not end the attempt before confirmation.");
        }
        editableMemory.EraseMemoryDigit();
        editableMemory.Submit(editableMemory.Sequence[^1]);
        editableMemory.ConfirmMemory();
        if (!editableMemory.Finished || editableMemory.Success || !editableMemory.Reason.Contains("№3"))
            throw new InvalidOperationException("Memory must report the first wrong digit after confirmation.");

        // 5. Точний слід (Trace)
        var traceChallenge = new MicroChallenge(MicroInput.Trace, microConfig, new SeededRandom(15));
        if (!traceChallenge.TryGrabTrace(traceChallenge.TracePoints[0]))
            throw new InvalidOperationException("Trace must grab at starting node.");
        for (int node = 1; node < traceChallenge.TracePoints.Count && !traceChallenge.Finished; node++)
        {
            SleightPoint target = traceChallenge.TracePoints[node];
            SleightPoint prev = traceChallenge.TracePoints[node - 1];
            for (int s = 1; s <= 10; s++)
            {
                double f = s / 10.0;
                traceChallenge.SetPointer(prev.X + (target.X - prev.X) * f, prev.Y + (target.Y - prev.Y) * f);
                traceChallenge.Tick(0.01, paused: false);
            }
            traceChallenge.Tick(0.20, paused: false);
        }
        if (!traceChallenge.Finished || !traceChallenge.Success)
            throw new InvalidOperationException("Trace micro-challenge must succeed when guided through all trace nodes.");

        // 6. Перевірка колоди (DeckSpreadCheck)
        var deckConfig = new DeckSpreadConfig(PreviewSeconds: 1.4, ExtendedBonus: 1.0, Options: 4);
        var deckCheck = new DeckSpreadCheck(deckConfig, new SeededRandom(21), extended: true);
        deckCheck.Tick(2.5);
        if (deckCheck.State != DeckSpreadState.Choose || deckCheck.Spread.Count != 12)
            throw new InvalidOperationException("DeckSpreadCheck must transition to Choose after extended preview.");
        int missingOption = deckCheck.Options.ToList().IndexOf(deckCheck.Missing);
        if (!deckCheck.Choose(missingOption) || deckCheck.State != DeckSpreadState.Correct)
            throw new InvalidOperationException("Choosing the missing rank must complete DeckSpreadCheck as Correct.");
    }

    [Fact]
    public void SettingsStoreKeepsReboundKeysAndAccessibility()
    {
        var settingsConfig = JsonSerializer.Deserialize<SettingsConfig>(File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "settings.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load settings.json.");
        settingsConfig.Validate();
        PlayerSettings defaults = settingsConfig.FreshDefaults();
        PlayerSettings rebound = defaults.Bind(settingsConfig, GameAction.Peek, "Q") with { ExtendedTiming = true, Fullscreen = true };
        string tempSettings = Path.Combine(Path.GetTempPath(), $"house-settings-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempSettings);
            store.Write(rebound, settingsConfig);
            PlayerSettings loaded = store.Load(settingsConfig) ?? throw new InvalidOperationException("Settings failed to load.");
            if (!loaded.ExtendedTiming || !loaded.Fullscreen || loaded.Keys[GameAction.Peek] != "Q")
                throw new InvalidOperationException("SettingsStore round-trip lost fields or keybindings.");
            string formatted = KeyLabels.Format("Натисніть P для підглядання", loaded, settingsConfig);
            if (!formatted.Contains('Q'))
                throw new InvalidOperationException("KeyLabels.Format must substitute rebound key.");
            var localKeys = new LocalKeyBindings(settingsConfig, loaded, new[] { "Q", "H" }, Array.Empty<string>());
            if (localKeys.Physical("H") != "H")
                throw new InvalidOperationException("LocalKeyBindings must preserve non-conflicting local key.");
        }
        finally
        {
            if (File.Exists(tempSettings)) File.Delete(tempSettings);
        }
    }

    [Fact]
    public void DangerDucksTheMusicUntilTheHoldExpires()
    {
        var audioConfig = JsonSerializer.Deserialize<AudioConfig>(File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "audio.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load audio.json.");
        audioConfig.Validate();
        var dynamics = new AudioDynamics(audioConfig.Dynamics!, audioConfig.FadeSeconds);
        dynamics.SetMix(0.6, pressure: true);
        dynamics.SignalDanger();
        dynamics.Tick(0.4, paused: false);
        if (dynamics.CanCelebrate || dynamics.Duck >= 1.0 || dynamics.Mix <= 0)
            throw new InvalidOperationException("AudioDynamics must duck music and block celebration during danger.");
        dynamics.Tick(1.2, paused: false);
        if (!dynamics.CanCelebrate || dynamics.Duck < 0.99)
            throw new InvalidOperationException("AudioDynamics must recover music gain after danger hold expires.");
    }

    [Fact]
    public void MagnetReachesFullStrengthAcrossMultiplePasses()
    {
        var liveWheelRules = JsonSerializer.Deserialize<WheelInputRules>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "table", "config", "wheel-manipulation.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load wheel-manipulation.json.");
        for (int pocket = 0; pocket < 37; pocket++)
        {
            var liveMagnet = new WheelManipulation(liveWheelRules, WheelTool.Magnet, pocket, radius: 2, assisted: false);
            while (liveMagnet.Result is null && liveMagnet.Strength < liveWheelRules.DoseThresholds.Length)
                liveMagnet.Tick(0.005, held: liveMagnet.Contact, paused: false);
            WheelGestureResult result = liveMagnet.Finish();
            if (result.Strength != liveWheelRules.DoseThresholds.Length || result.Exposed || result.Charge <= 0)
                throw new InvalidOperationException($"Short, on-target holds failed to reach full strength at pocket index {pocket}.");
        }
        var heldOutside = new WheelManipulation(liveWheelRules, WheelTool.Magnet, targetIndex: 18, radius: 2, assisted: false);
        heldOutside.Tick(0.2, held: true, paused: false);
        if (heldOutside.Dose != 0 || heldOutside.Charge >= 1 || heldOutside.Heat <= 0)
            throw new InvalidOperationException("Holding outside the arc must spend charge and heat without gaining strength.");
        var singlePassMagnet = new WheelManipulation(liveWheelRules, WheelTool.Magnet, targetIndex: 18, radius: 2, assisted: false);
        singlePassMagnet.Tick(liveWheelRules.PeriodSeconds, held: false, paused: false);
        var onePassTest = new WheelManipulation(liveWheelRules, WheelTool.Magnet, targetIndex: 18, radius: 2, assisted: false);
        for (double t = 0; t < liveWheelRules.PeriodSeconds; t += 0.005)
            onePassTest.Tick(0.005, held: onePassTest.Contact, paused: false);
        if (onePassTest.Strength >= liveWheelRules.DoseThresholds.Length)
            throw new InvalidOperationException("A single pass through the magnet arc must not immediately reach full 3/3 strength.");
        var continuousHold = new WheelManipulation(liveWheelRules, WheelTool.Magnet, targetIndex: 18, radius: 2, assisted: false);
        continuousHold.Tick(1.2, held: true, paused: false);
        if (!continuousHold.Finish().Exposed)
            throw new InvalidOperationException("Holding the magnet continuously without releasing must trigger overheat exposure.");
    }

    [Fact]
    public void DeckCheckGivesTimeToScanTheCards()
    {
        var liveDeckRules = JsonSerializer.Deserialize<DeckSpreadConfig>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "table", "config", "deck-check.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load deck-check.json.");
        liveDeckRules.Validate();
        if (liveDeckRules.PreviewSeconds < 4.5 || liveDeckRules.ExtendedBonus < 1.5)
            throw new InvalidOperationException("Deck spread preview must allow enough time to scan 12 shuffled cards.");
    }

    [Fact]
    public void DirectHitsAndRicochetsScoreWithoutEndingTheMatch()
    {
        var liveFlickConfig = JsonSerializer.Deserialize<CoinFlickConfig>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "table", "config", "coin-flick.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load coin-flick.json.");
        liveFlickConfig.Validate();
        CoinFlickConfig trickFlickConfig = liveFlickConfig.ForTrick();
        if (trickFlickConfig.TargetScore < 3 || trickFlickConfig.MaximumShots < 6)
            throw new InvalidOperationException("Trick coin flick must require multiple points rather than a single hit.");
        var bankBonusConfig = new CoinFlickConfig(
            Title: "Рикошет",
            Width: 720, Height: 400, Radius: 10, MaximumSpeed: 620, Friction: 450, Restitution: 0.9,
            FixedStep: 1.0 / 240.0, StopSpeed: 1.5, MaximumRollingSeconds: 8, CollisionPasses: 3,
            TargetScore: 3, MaximumShots: 16, MinimumPower: 0.05, OpponentThinkSeconds: 0.9,
            OpponentOvershoot: 12, VisitorPrize: 5m, HitScore: 1, BankScore: 2, MaximumRunHits: 2, FoulPenalty: 1,
            Profiles: new[] { new FlickOpponent("patient", "Обережний гість", 25, 0.12, 0.06) },
            Layouts: new[]
            {
                new FlickLayout(
                    "bank_test",
                    new[] { new FlickPoint(200, 200), new FlickPoint(200, 310), new FlickPoint(560, 200), new FlickPoint(620, 310) },
                    new[] { new FlickCup(new FlickPoint(320, 255), 36) })
            },
            TrickTargetScore: 3, TrickMaximumShots: 16);
        bankBonusConfig.Validate();
        var directHitTest = new CoinFlick(bankBonusConfig, new SeededRandom(1));
        directHitTest.Start();
        directHitTest.Shoot(new FlickShot(0, Math.PI / 2, 0.6));
        while (directHitTest.State == FlickState.Rolling)
            directHitTest.Tick(bankBonusConfig.FixedStep);
        if (directHitTest.PlayerScore != 1 || directHitTest.State != FlickState.Aiming)
            throw new InvalidOperationException("A single direct hit must score 1 point and must not immediately win.");
        var bankTest = new CoinFlick(bankBonusConfig, new SeededRandom(1));
        bankTest.Start();
        // Фішка 0 відбивається від склянки в нижню фішку.
        Assert.True(bankTest.Shoot(new FlickShot(0, 0.6, 0.7)));
        while (bankTest.State == FlickState.Rolling)
            bankTest.Tick(bankBonusConfig.FixedStep);
        if (bankTest.PlayerScore != bankBonusConfig.BankScore || bankTest.OpponentScore != 0
            || bankTest.State != FlickState.Aiming || bankTest.Last is not { BankBeforeHit: true, Awarded: 2 })
            throw new InvalidOperationException("The first clean ricochet must leave the player aiming at 2:0 in a game to 3.");
    }

    [Fact]
    public void LuckChangesTheOddsOfBlackjackProfit()
    {
        var roundLuckRules = JsonSerializer.Deserialize<RoundLuckRules>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "table", "config", "round-luck.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load round-luck.json.");
        roundLuckRules.Validate();
        var dealerEdge = new RoundLuck(92, 92);
        var guestEdge = new RoundLuck(-92, 92);
        decimal[] exampleStakes = { 10m, 9m };
        ClientAction Decide(SeatSnapshot seat, Card _) => seat.Total < (seat.Seat == 0 ? 16 : 17)
            ? ClientAction.Hit : ClientAction.Stand;
        int fairWins = 0, favoredWins = 0, guestFavoredWins = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            decimal Score(int planSeed) => RoundLuck.ForecastBlackjack(new SeededRandom(planSeed), exampleStakes, Decide);
            if (Score(seed) > 0)
                fairWins++;
            var dealerRandom = new SeededRandom(seed);
            int dealerResult = dealerEdge.RollsInfluence(dealerRandom)
                ? dealerEdge.Select(roundLuckRules.CandidateCount, () => dealerRandom.NextInt(int.MaxValue), Score).Result : seed;
            if (Score(dealerResult) > 0)
                favoredWins++;
            var guestRandom = new SeededRandom(seed);
            int guestResult = guestEdge.RollsInfluence(guestRandom)
                ? guestEdge.Select(roundLuckRules.CandidateCount, () => guestRandom.NextInt(int.MaxValue), Score).Result : seed;
            if (Score(guestResult) > 0)
                guestFavoredWins++;
        }
        if (favoredWins < 875 || favoredWins < fairWins + 250 || guestFavoredWins >= fairWins - 150)
            throw new InvalidOperationException($"Unexpected blackjack luck effect: fair {fairWins}, dealer {favoredWins}, guests {guestFavoredWins}.");
    }

    [Fact]
    public void GuideCatalogAndAudioUseAvailableAssets()
    {
        var audioConfig = JsonSerializer.Deserialize<AudioConfig>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "audio.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load audio.json.");

        var tutorial = JsonSerializer.Deserialize<TutorialConfig>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "tutorial.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load tutorial.json.");
        tutorial.Validate();
        foreach (TutorialHint step in tutorial.Hints)
        {
            if (!File.Exists(ResolveAsset($"res://assets/art/tutorial/{step.Image}")))
                throw new InvalidOperationException($"Missing tutorial image: {step.Image}");
        }

        var guide = JsonSerializer.Deserialize<FirstGameGuideConfig>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "first-game-guide.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load first-game-guide.json.");
        guide.Validate();
        foreach (GuideCard card in guide.Lessons.SelectMany(l => l.Cards))
        {
            if (!File.Exists(ResolveAsset(card.Image)))
                throw new InvalidOperationException($"Missing guide asset: {card.Image}");
        }

        var catalog = JsonSerializer.Deserialize<MinigameCatalogEntry[]>(
            File.ReadAllText(Path.Combine(RepoRoot, "src", "screens", "config", "minigames.json")), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load minigames.json.");
        MinigameCatalogValidator.Validate(catalog);
        var expectedCatalog = new HashSet<string>
        {
            "cards", "wheel", "dice", "coins", "deck", "micro-Hold", "micro-Memory", "micro-Track",
            "micro-Search", "micro-Trace", "micro-Timing"
        };
        if (!expectedCatalog.SetEquals(catalog.Select(entry => entry.Id)))
            throw new InvalidOperationException("The catalog must expose every table and exercise, including magnet timing.");
        foreach (MinigameCatalogEntry entry in catalog)
        {
            if (!File.Exists(ResolveAsset(entry.Image)))
                throw new InvalidOperationException($"Missing catalog asset: {entry.Image}");
        }
        if (!File.Exists(ResolveAsset(audioConfig.Music)) || audioConfig.Effects.Values.Any(p => !File.Exists(ResolveAsset(p))))
            throw new InvalidOperationException("Missing audio asset referenced by audio.json.");

        string tempHint = Path.Combine(Path.GetTempPath(), $"house-hints-{Guid.NewGuid():N}.json");
        string tempEntry = Path.Combine(Path.GetTempPath(), $"house-entry-{Guid.NewGuid():N}.json");
        try
        {
            var hintStore = new OperationHintStore(tempHint);
            var mem = hintStore.Read();
            if (mem.HasRead("blackjack") || !mem.Remember("blackjack") || !mem.Remember("roulette"))
                throw new InvalidOperationException("OperationHintMemory tracking failed.");
            hintStore.Write(mem);
            var reloadedMem = hintStore.Read();
            if (!reloadedMem.HasRead("blackjack") || !reloadedMem.HasRead("roulette") || reloadedMem.HasRead("dice"))
                throw new InvalidOperationException("OperationHintStore persistence failed.");

            var entryStore = new FirstEntryStore(tempEntry);
            if (entryStore.Seen())
                throw new InvalidOperationException("FirstEntryStore must default to unseen.");
            entryStore.MarkSeen();
            if (!entryStore.Seen())
                throw new InvalidOperationException("FirstEntryStore failed to persist seen state.");
        }
        finally
        {
            if (File.Exists(tempHint)) File.Delete(tempHint);
            if (File.Exists(tempEntry)) File.Delete(tempEntry);
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "project.godot")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("Run the table tests from a checkout containing project.godot.");
    }

    private static string ResolveAsset(string resPath) =>
        Path.Combine(RepoRoot, resPath.Replace("res://", "", StringComparison.Ordinal));
}
