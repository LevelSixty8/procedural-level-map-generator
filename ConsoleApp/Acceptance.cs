using DirectiveZero.Tower;

internal static class Acceptance
{
    internal static void Run()
    {
        CheckSecurity();
        CheckSecurityPresentation();
        var reference = Program.LoadFixture("corrected-593");
        var late = Program.LoadFixture("corrected-67");
        var report = BrotherValidator.Validate(reference);
        Require(report.Passes(4) && report.Routes == 300 && report.BuyThenUpgradeRoutes == 60 &&
            report.Strikes.Count == 2, "Corrected 593 route and strike counts");
        var lateReport = BrotherValidator.Validate(late);
        Require(lateReport.Passes(4) && lateReport.Routes == 35 && lateReport.BuyThenUpgradeRoutes == 10,
            "Corrected 67 late-service routes");

        var split = SplitFixture();
        var splitReport = BrotherValidator.Validate(split);
        Require(splitReport.Errors.Count == 1 && splitReport.Errors[0].StartsWith("SHOP_BEFORE_TINKERER"),
            "Stocked Shop and Tinkerer on separate branches");
        var forced = new GenerationInputs(593, attemptLimit: 0);
        var fallback = BrotherGenerator.Generate(forced, new[] { split, reference });
        Require(fallback.Section != null && fallback.Attempts.Count == 2 &&
            !fallback.Attempts[0].Accepted && fallback.Attempts[1].Accepted &&
            fallback.Attempts[1].Candidate == "fallback-corrected-593", "Ordered fallback");
        Require(BrotherGenerator.Generate(forced, new[] { split }).Section == null, "Fallback exhaustion");

        var cutOrigin = reference.Nodes.First(node => node.Role == Role.Miniboss).Id;
        var badChallenge = new Section("bad-challenge", reference.Nodes, reference.Links,
            reference.Stock.ToDictionary(item => item.Key, item => item.Value), new[] { cutOrigin });
        Require(BrotherValidator.Validate(badChallenge).Errors.Any(error => error.StartsWith("CHALLENGE_ORIGIN")),
            "Mandatory cut blocks Challenge origins");
        var early = new Section("early-service",
            reference.Nodes.Select(node => node.Id == "N02-1" ?
                new Node(node.Id, Role.Pub, node.Depth, node.Lane) : node),
            reference.Links, new Dictionary<string, Stock>(reference.Stock)
            {
                ["N02-1"] = BrotherGenerator.MockStock(Role.Pub, 0)
            }, reference.ChallengeOrigins);
        Require(BrotherValidator.Validate(early).Errors.Any(error => error.StartsWith("SERVICE_ENTRY_SPACING")),
            "Early service is a hard failure");
        Require(report.Passes(3) && !report.Passes(2), "Strike threshold boundary");

        var inputs = new GenerationInputs(593);
        var generated = Program.Generate(inputs);
        var replay = Program.Generate(inputs);
        Require(generated.Section != null && generated.Attempts.Last().Candidate.StartsWith("generated-"),
            "Fresh generation without fallback");
        Require(Program.Serialize(Program.Replay(inputs, generated, null, Array.Empty<Program.Command>())) ==
            Program.Serialize(Program.Replay(inputs, replay, null, Array.Empty<Program.Command>())), "Deterministic JSON");

        var run = new Traversal(reference, inputs);
        MoveTo(run, "N02-1");
        MoveTo(run, "N03-1", clear: false);
        Require(!run.ChallengeAvailable && run.LegalDestinations.Count == 0, "Challenge hidden until clear");
        ClearEncounter(run);
        var exits = run.LegalDestinations.ToArray();
        Require(exits.SequenceEqual(new[] { "N04-1", "N04-2" }), "Original legal fork");
        Require(run.Apply(RunAction.StartChallenge) && run.LegalDestinations.Count == 0, "Challenge active");
        Require(run.Apply(RunAction.FinishChallenge) && !run.ChallengeAvailable &&
            exits.SequenceEqual(run.LegalDestinations), "Challenge preserves every exit");
        MoveTo(run, "N04-1");
        Require(run.Bypassed().Contains("N04-2") && !run.Bypassed().Contains("N07-1"),
            "Visually bypass the branch and preserve rejoin");
        Finish(run);
        Finish(new Traversal(generated.Section!, inputs));

        int fresh = 0;
        int fallbacks = 0;
        for (int party = 1; party <= 4; party++)
        for (int seed = 1; seed <= 50; seed++)
        {
            var result = Program.Generate(new GenerationInputs(seed, party));
            Require(result.Section != null, "Seed batch generation");
            if (result.Attempts.Last().Candidate.StartsWith("generated-"))
                fresh++;
            else
                fallbacks++;
        }
        Console.WriteLine($"PASS · Brother: 200 seed/party inputs, {fresh} fresh, {fallbacks} fallback");
        CheckBuffers();
        CheckTransitions();
        CheckMeeMaw();
        Console.WriteLine("PASS · reference fixtures, hard rules, fallback, deterministic export and Tower traversal");
    }

    private static void CheckBuffers()
    {
        var fixture = Program.LoadFixture("buffer-02");
        var inputs = new GenerationInputs(67, profile: SectionProfile.Buffer);
        var report = SectionValidator.Validate(fixture, SectionProfile.Buffer);
        Require(report.Passes(4) && report.Routes == 3, "Buffer 02 has three paths");
        Require(!BrotherValidator.Validate(fixture).Passes(4), "Buffer cannot pass the Brother profile");

        foreach (var destination in new[] { "B02-03L", "B02-03R" })
        {
            var run = new Traversal(fixture, inputs);
            MoveTo(run, "B02-02");
            Require(run.LegalDestinations.SequenceEqual(new[] { "B02-03L", "B02-03R" }), "Buffer service fork");
            MoveTo(run, destination);
            Require(run.CanEnterService && !run.ServiceOpen, "Joining a service route does not open the service");
            if (destination == "B02-03L")
            {
                var exits = run.LegalDestinations.ToArray();
                Require(run.Apply(RunAction.EnterService) && run.OpenStock?.Weapons.Count == 3 &&
                    run.LegalDestinations.Count == 0, "Shop service and stock");
                Require(run.Apply(RunAction.LeaveService) && exits.SequenceEqual(run.LegalDestinations),
                    "Leaving a service restores its exits");
            }
            Finish(run);
            Require(run.CurrentId == "B02-06", "Both service branches reach Exit");
        }

        var loopedFork = new Section("invalid-buffer", fixture.Nodes,
            fixture.Links.Append(new Link("B02-03L", "B02-03R")),
            new Dictionary<string, Stock>(fixture.Stock), fixture.ChallengeOrigins);
        Require(SectionValidator.Validate(loopedFork, SectionProfile.Buffer).Errors
            .Any(error => error.StartsWith("BUFFER_SERVICE_FORK")), "Fork options are mutually exclusive");

        int fresh = 0, fallback = 0;
        for (int party = 1; party <= 4; party++)
        for (int seed = 1; seed <= 50; seed++)
        {
            var generated = Program.Generate(new GenerationInputs(seed, party, profile: SectionProfile.Buffer));
            Require(generated.Section != null, "Buffer generation");
            if (generated.Attempts.Last().Candidate.StartsWith("generated-"))
                fresh++;
            else
                fallback++;
        }
        var first = Program.Generate(inputs);
        Require(first.Section != null && Program.Hash(first.Section) == Program.Hash(Program.Generate(inputs).Section!),
            "Seeded Buffer is deterministic");
        var forced = Program.Generate(new GenerationInputs(67, attemptLimit: 0, profile: SectionProfile.Buffer));
        Require(forced.Section != null && forced.Attempts[0].Candidate == "fallback-buffer-02", "Buffer fallback");
        Console.WriteLine($"PASS · Buffer: 200 seed/party inputs, {fresh} fresh, {fallback} fallback");
    }

    private static void CheckTransitions()
    {
        var initial = new GenerationInputs(593);
        var tower = new TowerRun(initial, Program.Generate);
        Require(!tower.Apply(RunAction.ContinueSection), "Before clearing, transition stays unavailable");
        foreach (var next in new[] { "buffer-1", "brother-2", "buffer-2", "brother-3" })
        {
            var current = tower.Current.Traversal!;
            Finish(current);
            var chance = current.WaveChance;
            var rolls = current.WaveTrace.Count;
            Require(tower.NextSection == next && tower.Apply(RunAction.ContinueSection), $"Enter {next}");
            var newSection = tower.Current;
            var newRun = newSection.Traversal!;
            Require(newSection.Inputs.SectionId == next && newRun.Cleared.Count() == 0 &&
                newSection.Generation.Section!.Nodes.Single(node => node.Id == newRun.CurrentId).Role == Role.Entry &&
                newRun.WaveChance == chance && newRun.WaveTrace.Count == rolls, "Entry, progress and Wave carryover");
        }
        Finish(tower.Current.Traversal!);
        Require(tower.Sections.Count == 5 && tower.NextSection == "mee-maw", "Connected Brother/Buffer sequence");
        var chanceAtSummit = tower.Current.Traversal!.WaveChance;
        Require(tower.Apply(RunAction.ContinueSection) && tower.Sections.Count == 6 && tower.NextSection == null &&
            tower.Current.Inputs.Profile == "mee-maw" && tower.Current.Traversal!.WaveChance == chanceAtSummit,
            "Connect the last Brother to Mee Maw with Wave carryover");

        var failure = new TowerRun(initial, inputs => inputs.Profile == "brother" ? Program.Generate(inputs) :
            SectionGenerator.Generate(new GenerationInputs(inputs.Seed, inputs.PartySize,
                inputs.SectionId, 0, profile: SectionProfile.Buffer), Array.Empty<Section>()));
        Finish(failure.Current.Traversal!);
        Require(!failure.Apply(RunAction.ContinueSection) && failure.RejectedTransition != null &&
            failure.Sections.Count == 1 && failure.Current.Traversal!.Complete,
            "Failed handoff keeps the completed Brother visible");
    }

    private static void CheckMeeMaw()
    {
        var floor = Program.LoadFixture("mee-maw-11");
        var inputs = new GenerationInputs(593, partySize: 2, profile: SectionProfile.MeeMaw);
        var metrics = MeeMawValidator.Validate(floor).MeeMaw;
        Require(metrics != null && metrics.CountedNodes == 25 && metrics.OrdinaryActivities == 19 &&
            metrics.GateMovesByOrder.Count == 6 && metrics.GateMovesByOrder.Values.Min() == 15 &&
            metrics.LightRouteMoves == 16, "Draft 11 range and gate measures");

        var cut = new Section("vendor-bridge", floor.Nodes, floor.Links.Where(link =>
            !(link.From == "VD" && link.To == "B" || link.From == "B" && link.To == "VD")),
            new Dictionary<string, Stock>(floor.Stock), floor.ChallengeOrigins,
            new Dictionary<string, MapPoint>(floor.Layout!));
        Require(MeeMawValidator.Validate(cut).Errors.Any(error => error.StartsWith("VENDOR_CLOSURE")),
            "Vendor closure cannot strand an ordinary activity");

        var pub = new Traversal(floor, inputs);
        Walk(pub, "J1", "Pub", "J1", "Pub");
        Require(pub.PubAdmissions == 3, "Pub passage is free");
        for (int remaining = 2; remaining >= 0; remaining--)
        {
            Require(pub.Apply(RunAction.EnterService) && pub.PubAdmissions == remaining &&
                !pub.Apply(RunAction.EnterService) && pub.OpenStock?.Weapons.Count == 2 &&
                pub.Apply(RunAction.LeaveService), "Fresh Pub admission");
        }
        Require(!pub.Apply(RunAction.EnterService) && pub.LegalDestinations.Contains("J1"),
            "Fourth admission fails while passage stays open");

        var theft = new Traversal(floor, inputs);
        Walk(theft, "CO9", "J8", "CO5", "J6", "Vendor");
        Require(theft.Apply(RunAction.EnterService) && theft.Apply(RunAction.Steal) &&
            theft.PubAdmissions == 0 && theft.VendorLockdown && theft.LegalDestinations.Count == 0,
            "Stealing revokes unused admissions and locks movement locally");
        int ordinary = theft.OrdinaryCleared;
        Require(theft.Apply(RunAction.Clear) && !theft.VendorLockdown && !theft.CanEnterService &&
            theft.OrdinaryCleared == ordinary && theft.LegalDestinations.Count > 0, "Passage returns after lockdown");
        Walk(theft, "B");
        Require(!theft.GateUnlocked && !theft.Apply(RunAction.EnterFinalPrep), "Gate cannot open early");

        var tinkererFloor = new Section("mee-maw-tinkerer", floor.Nodes.Select(node => node.Id == "CO2"
            ? new Node(node.Id, Role.Tinkerer, node.Depth, node.Lane) : node), floor.Links,
            new Dictionary<string, Stock>(floor.Stock), floor.ChallengeOrigins,
            new Dictionary<string, MapPoint>(floor.Layout!));
        Require(MeeMawValidator.Validate(tinkererFloor).Passes(4), "Optional network Tinkerer is a legal floor role");
        var tinker = new Traversal(tinkererFloor, inputs);
        Walk(tinker, "CO9", "J8", "MIDDEC", "SEC5", "CO2");
        Require(tinker.Apply(RunAction.EnterService) && tinker.Apply(RunAction.LeaveService),
            "Use the network Tinkerer");
        Walk(tinker, "SEC5", "CO2");
        Require(!tinker.Apply(RunAction.EnterService) && tinker.LegalDestinations.Contains("SEC5"),
            "Network Tinkerer is one-use while its tile stays open");

        var optional = new Traversal(floor, inputs);
        Walk(optional, "CO9", "J8", "MIDDEC", "C", "MIDDEC", "J8", "CO5", "SWSEC", "A",
            "SWSEC", "CO5", "J6", "Vendor", "B");
        Require(optional.GateUnlocked && !optional.FullClearEarned && !optional.Apply(RunAction.Move, "Gate") &&
            optional.Apply(RunAction.EnterFinalPrep) && optional.InFinalPrep && optional.Rewards(1) == null,
            "Commit separately; ordinary clears remain optional for the boss route");

        var full = new Traversal(floor, inputs);
        Walk(full, "CO9", "J1", "CO8", "CO5", "SWSEC", "A");
        MoveTo(full, "CO1", clear: false);
        Require(!full.ChallengeAvailable && full.Apply(RunAction.Clear) && full.ChallengeAvailable,
            "Challenge appears after its origin clears");
        Require(full.Apply(RunAction.StartChallenge) && full.Apply(RunAction.FinishChallenge) &&
            full.CurrentId == "CO1" && !full.ChallengeAvailable, "Mee Maw Challenge returns to origin");
        Walk(full, "NWJ", "DEC", "DEC5", "SEC4", "CO3", "DEC2", "SEC2", "CO4", "DEC3", "MIDDEC",
            "C", "SEC", "C", "MIDDEC", "SEC5", "CO2", "VS", "Vendor", "VD", "B");
        Require(full.GateUnlocked && full.FullClearEarned && full.OrdinaryCleared == 19 && full.PubAdmissions == 3 &&
            full.Apply(RunAction.EnterFinalPrep) && full.LegalDestinations.Count == 0, "Full clear with zero service use");
        Require(full.Apply(RunAction.OpenPrepShop) && full.OpenStock?.Weapons.Count == 3 &&
            full.Apply(RunAction.LeaveService) && full.Apply(RunAction.OpenPrepTinkerer) &&
            full.Apply(RunAction.LeaveService), "Guaranteed prep services");
        var offer = full.Rewards(1)!.Offers[0];
        Require(full.Apply(RunAction.ClaimReward, offer, 1) && !full.Apply(RunAction.ClaimReward, offer, 1) &&
            full.Rewards(1)!.Claimed == offer && full.Rewards(2)!.Offers.Count == 2,
            "Reward claim is individual and can only settle once");
        Require(full.Apply(RunAction.ClaimReward, full.Rewards(2)!.Offers[0], 2) && full.Apply(RunAction.EnterBoss) &&
            full.Complete, "Player two can claim and the party can enter the boss encounter");

        var sizes = new SortedSet<int>();
        int fresh = 0, fallback = 0;
        for (int party = 1; party <= 4; party++)
        for (int seed = 1; seed <= 50; seed++)
        {
            var generated = Program.Generate(new GenerationInputs(seed, party, profile: SectionProfile.MeeMaw));
            Require(generated.Section != null && generated.Attempts.Last().Report.Passes(4), "Mee Maw generation");
            sizes.Add(generated.Attempts.Last().Report.MeeMaw!.CountedNodes);
            if (generated.Attempts.Last().Candidate.StartsWith("generated-"))
                fresh++;
            else
                fallback++;
        }
        Require(sizes.SequenceEqual(Enumerable.Range(20, 7)), "All seven floor sizes appeared");
        var first = Program.Generate(inputs);
        Require(first.Section != null && Program.Hash(first.Section) == Program.Hash(Program.Generate(inputs).Section!),
            "Mee Maw generation is deterministic");
        var forced = Program.Generate(new GenerationInputs(593, attemptLimit: 0, profile: SectionProfile.MeeMaw));
        Require(forced.Section != null && forced.Attempts[0].Candidate == "fallback-mee-maw-11", "Mee Maw fallback");
        Console.WriteLine($"PASS · Mee Maw: 200 seed/party inputs, {fresh} fresh, {fallback} fallback, sizes 20–26");
        Console.WriteLine("PASS · Override orders, Pub admissions, Vendor lockdown, final prep and individual rewards");
    }

    private static void Walk(Traversal run, params string[] route)
    {
        foreach (var id in route)
            MoveTo(run, id);
    }

    private static void MoveTo(Traversal run, string next, bool clear = true)
    {
        Require(run.Apply(RunAction.Move, next), $"Move to {next}");
        if (clear && run.EncounterPending)
            ClearEncounter(run);
    }

    private static void Finish(Traversal run)
    {
        while (!run.Complete)
        {
            if (run.EncounterPending)
                ClearEncounter(run);
            else
                MoveTo(run, run.LegalDestinations.First());
        }
        Require(run.LegalDestinations.Count == 0, "Finish Brother section");
    }

    private static void ClearEncounter(Traversal run)
    {
        if (run.Security is { Unlocked: false } security)
        {
            while (security.ActiveTask is { } task)
                Require(run.Apply(RunAction.CompleteSecurityTask, task.Id), "Complete Security task");
            Require(run.Apply(RunAction.EnterSecurityKey, security.Key), "Unlock Security checkpoint");
        }
        else
        {
            Require(run.Apply(RunAction.Clear), "Clear current encounter");
        }
    }

    private static void CheckSecurityPresentation()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Viewer");
        string css = File.ReadAllText(Path.Combine(directory, "security-game.css"));
        string script = File.ReadAllText(Path.Combine(directory, "security-game.js"));
        string[] minigames = { "code", "antivirus", "timing", "relay", "skimmer", "command" };
        foreach (var name in minigames)
        {
            var html = File.ReadAllText(Path.Combine(directory, "security-" + name + ".html"));
            var embedded = Program.EmbedSecurityAssets(html, css, script);
            Require(embedded.Contains("color-scheme: dark", StringComparison.Ordinal) &&
                embedded.Contains("const securityGame", StringComparison.Ordinal) &&
                !embedded.Contains("href=\"/security-game.css\"", StringComparison.Ordinal) &&
                !embedded.Contains("src=\"/security-game.js\"", StringComparison.Ordinal),
                "Bundled minigame styling and completion script for " + name);
        }
        Require(css.Contains("#tower-timing-pace .tt-settings", StringComparison.Ordinal),
            "Timing standalone settings are hidden inside checkpoints");
        var skimmer = File.ReadAllText(Path.Combine(directory, "security-skimmer.html"));
        Require(skimmer.Contains("Accept (A)", StringComparison.Ordinal) &&
            skimmer.Contains("Reject (R)", StringComparison.Ordinal) &&
            skimmer.Contains("fs-head [data-file]", StringComparison.Ordinal),
            "File Skimming controls and enlarged active filename");
        var code = File.ReadAllText(Path.Combine(directory, "security-code.html"));
        Require(code.Contains("const arithmeticValues", StringComparison.Ordinal) &&
            code.Contains("charge // reserve", StringComparison.Ordinal) &&
            code.Contains("charge = charge * 3", StringComparison.Ordinal),
            "Code Parsing supports mixed arithmetic and traced values");
        var relay = File.ReadAllText(Path.Combine(directory, "security-relay.html"));
        Require(relay.Contains("function firewallReset()", StringComparison.Ordinal) &&
            relay.Contains("const layout = [\"gaps\", \"pillars\", \"firewall\"]", StringComparison.Ordinal),
            "Terminal Relay seeded layouts and firewall reset");
        var antivirus = File.ReadAllText(Path.Combine(directory, "security-antivirus.html"));
        Require(antivirus.Contains("seedBlockedTiles()", StringComparison.Ordinal) &&
            antivirus.Contains("reachableOpenCells()", StringComparison.Ordinal),
            "Antivirus generates connected blocked-tile layouts");
        Console.WriteLine("PASS · all six security screens embed styles and scripts for sandboxed playback");
    }

    private static void CheckSecurity()
    {
        var inputs = new GenerationInputs(593);
        var layout = new Section("security-checkpoint",
            new[] { new Node("Entry", Role.Entry, 0, 0), new Node("SEC1", Role.Security, 1, 0),
                new Node("SEC2", Role.Security, 2, 0, securityQuota: 4), new Node("Exit", Role.Exit, 3, 0) },
            new[] { new Link("Entry", "SEC1"), new Link("SEC1", "SEC2"), new Link("SEC2", "Exit") },
            new Dictionary<string, Stock>(), Array.Empty<string>());
        var run = new Traversal(layout, inputs);
        var duplicate = new Traversal(layout, inputs);
        MoveTo(run, "SEC1", clear: false);
        MoveTo(duplicate, "SEC1", clear: false);
        var security = run.Security!;
        Require(security.Quota == 15 && security.Completed == 0 && security.Key == null &&
            !run.Apply(RunAction.Clear) && !run.Apply(RunAction.Move, "SEC2") &&
            !run.Apply(RunAction.EnterSecurityKey, "0000"), "Security cannot clear, move, or enter a key early");
        var games = new List<SecurityTask>();
        while (security.ActiveTask is { } task)
        {
            Require(Program.Serialize(task) == Program.Serialize(duplicate.Security!.ActiveTask!), "Seeded Security task");
            Require(!run.Apply(RunAction.CompleteSecurityTask, "different-task"), "Reject unknown task");
            Require(run.Apply(RunAction.CompleteSecurityTask, task.Id) &&
                !run.Apply(RunAction.CompleteSecurityTask, task.Id), "Each level counts once");
            Require(duplicate.Apply(RunAction.CompleteSecurityTask, task.Id), "Replay Security level");
            Require(run.EncounterPending && run.LegalDestinations.Count == 0, "Gate stays shut through the quota");
            if (security.Completed < security.Quota)
                Require(security.Key == null, "Hide key before quota");
            games.Add(task);
        }
        var sets = games.Select((task, index) => new { task, set = index / SecurityCheckpoint.BatchSize })
            .GroupBy(item => item.set).Select(group => group.Select(item => item.task).ToArray()).ToArray();
        Require(sets.Length == 5 && sets.All(set => set.Length == 3 &&
            set.Select(task => task.Game).Distinct().Count() == 1 &&
            set.Select(task => task.Hard).Distinct().Count() == 1 &&
            set.Select(task => task.Seed).Distinct().Count() == 3), "Each set has three distinct bouts of one game");
        Require(sets.Select(set => set[0].Game).Distinct().Count() == 5 &&
            !sets[0][0].Hard && !sets[1][0].Hard && sets[4][0].Hard,
            "Five different seeded game families and difficulty progression");
        Require(security.Key == duplicate.Security!.Key && security.Key?.Length == 4 &&
            !run.Apply(RunAction.EnterSecurityKey, "wrong") && !run.Apply(RunAction.Move, "SEC2"), "Issued key still requires entry");
        var key = security.Key;
        Require(run.Apply(RunAction.EnterSecurityKey, key) && security.Unlocked && security.Key == null &&
            !run.Apply(RunAction.EnterSecurityKey, key) && run.LegalDestinations.SequenceEqual(new[] { "SEC2" }), "Key unlocks original exit");
        MoveTo(run, "SEC2", clear: false);
        Require(run.Security is { Quota: 4, Completed: 0 } &&
            !run.Apply(RunAction.CompleteSecurityTask, games[0].Id), "Independent per-node quota and task identity");
        ClearEncounter(run);
        Require(run.LegalDestinations.SequenceEqual(new[] { "Exit" }), "Authored quota unlock");
        Console.WriteLine("PASS · Security sets of three, 15 default clears, replay, and keypad gating");
    }

    private static Section SplitFixture()
    {
        Role[][] rows =
        {
            new[] { Role.Entry }, new[] { Role.Combat }, new[] { Role.Security, Role.Security },
            new[] { Role.Shop, Role.Combat }, new[] { Role.Combat, Role.Security },
            new[] { Role.Decoding, Role.Tinkerer }, new[] { Role.Combat, Role.Combat },
            new[] { Role.Miniboss }, new[] { Role.Security }, new[] { Role.Combat },
            new[] { Role.Decoding }, new[] { Role.Combat }, new[] { Role.Brother }
        };
        var layers = rows.Select((row, depth) => row.Select((role, i) =>
            new Node($"N{depth + 1:D2}-{i + 1}", role, depth + 1, i)).ToArray()).ToArray();
        var links = new List<Link>();
        for (int i = 0; i < layers.Length - 1; i++)
        {
            var left = layers[i];
            var right = layers[i + 1];
            if (left.Length == 2 && right.Length == 2)
                links.AddRange(left.Zip(right, (a, b) => new Link(a.Id, b.Id)));
            else
                links.AddRange(from a in left from b in right select new Link(a.Id, b.Id));
        }
        return new Section("split-control", layers.SelectMany(layer => layer), links,
            new Dictionary<string, Stock> { ["N04-1"] = BrotherGenerator.MockStock(Role.Shop, 0) },
            Array.Empty<string>());
    }

    private static void Require(bool condition, string action)
    {
        if (!condition)
            throw new InvalidOperationException("Acceptance failed: " + action);
    }
}
