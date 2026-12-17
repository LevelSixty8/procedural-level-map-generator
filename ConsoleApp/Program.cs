using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using DirectiveZero.Tower;

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { type =>
            {
                foreach (var property in type.Properties)
                    if (type.Type == typeof(Section) && property.Name == "layout" ||
                        type.Type == typeof(Node) && property.Name == "securityQuota" ||
                        type.Type == typeof(ValidationReport) && property.Name == "meeMaw")
                        property.ShouldSerialize = (_, value) => value != null;
            } }
        },
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<int> Main(string[] args)
    {
        try
        {
            if (args is ["check"])
            {
                Acceptance.Run();
                return 0;
            }

            if (args is ["export", _, _, _, _] or ["export", _, _, _, _, _])
            {
                var inputs = new GenerationInputs(Parse(args[1]), Parse(args[2]), attemptLimit: Parse(args[3]),
                    profile: ParseProfile(args.Length == 6 ? args[5] : null));
                var result = Generate(inputs);
                File.WriteAllText(args[4], Serialize(Replay(inputs, result, null, Array.Empty<Command>())));
                return result.Section == null ? 2 : 0;
            }

            if (args is ["replay", _])
            {
                using var document = JsonDocument.Parse(File.ReadAllText(args[1]));
                var recorded = document.RootElement;
                var start = recorded.GetProperty("inputs");
                var inputs = new GenerationInputs(start.GetProperty("seed").GetInt32(),
                    start.GetProperty("partySize").GetInt32(), start.GetProperty("sectionId").GetString()!,
                    start.GetProperty("attemptLimit").GetInt32(), start.GetProperty("strikeCutoff").GetInt32(),
                    ParseProfile(start.GetProperty("profile").GetString()));
                var tower = new TowerRun(inputs, Generate);
                var result = tower.Current.Generation;
                if (result.Section == null || Hash(result.Section) != recorded.GetProperty("sectionFingerprint").GetString())
                    throw new InvalidOperationException("The generated section does not match the replay fingerprint.");
                var commands = recorded.GetProperty("actions").Deserialize<Command[]>(Json)!;
                bool legacy = !recorded.TryGetProperty("securityRules", out _);
                var replayed = new List<Command>();
                for (int i = 0; i < commands.Length; i++)
                {
                    var command = commands[i];
                    int player = command.Player ?? 1;
                    if (legacy && command.Action == RunAction.Clear && tower.Current.Traversal?.Security is { Unlocked: false } checkpoint)
                    {
                        while (checkpoint.ActiveTask is { } task)
                        {
                            tower.Apply(RunAction.CompleteSecurityTask, task.Id, player);
                            replayed.Add(new Command(RunAction.CompleteSecurityTask, task.Id, player));
                        }
                        var key = checkpoint.Key!;
                        tower.Apply(RunAction.EnterSecurityKey, key, player);
                        replayed.Add(new Command(RunAction.EnterSecurityKey, key, player));
                        continue;
                    }
                    if (!tower.Apply(command.Action, command.Destination, player))
                        throw new InvalidOperationException($"Replay action {i + 1} is unavailable.");
                    replayed.Add(command);
                }
                if (recorded.TryGetProperty("sections", out var savedSections) && savedSections.ValueKind == JsonValueKind.Array)
                {
                    var expected = savedSections.EnumerateArray().Select(item => item.GetProperty("sectionFingerprint").GetString());
                    var actual = tower.Sections.Select(item => Hash(item.Generation.Section!));
                    if (!expected.SequenceEqual(actual))
                        throw new InvalidOperationException("A later generated section does not match its replay fingerprint.");
                }
                Console.WriteLine(Serialize(Replay(inputs, result, tower.Current.Traversal, replayed, tower)));
                return 0;
            }

            if (args.Length == 0 || args is ["serve"] or ["serve", _])
            {
                await Serve(args.Length == 2 ? Parse(args[1]) : 8765);
                return 0;
            }

            Console.Error.WriteLine("Commands: serve [port] | export <seed> <party size> <attempt limit> <file> [brother|buffer|mee-maw] | replay <file> | check");
            return 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static SectionProfile ParseProfile(string? profile) => profile switch
    {
        null or "brother" => SectionProfile.Brother,
        "buffer" => SectionProfile.Buffer,
        "mee-maw" => SectionProfile.MeeMaw,
        _ => throw new ArgumentException("Choose brother, buffer or mee-maw.", nameof(profile))
    };

    internal static int Parse(string value) => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    internal static string Serialize(object value) => JsonSerializer.Serialize(value, Json);
    internal static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Json))).ToLowerInvariant();

    internal static Section LoadFixture(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json");
        var fixture = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(path), Json)!;
        var nodes = fixture.Nodes.Select(node => new Node(node.Id, node.Role, node.Depth, node.Lane,
            securityQuota: node.SecurityQuota)).ToArray();
        var links = fixture.Links.Select(link => new Link(link.From, link.To));
        var stock = nodes.Where(node => node.Role is Role.Shop or Role.Pub or Role.PremiumPub or Role.SpecialVendor)
            .ToDictionary(node => node.Id, node => BrotherGenerator.MockStock(node.Role, 0));
        return new Section(name, nodes, links, stock, fixture.ChallengeOrigins, fixture.Layout);
    }

    internal static GenerationResult Generate(GenerationInputs inputs) =>
        SectionGenerator.Generate(inputs, inputs.Profile switch
        {
            "buffer" => new[] { LoadFixture("buffer-02") },
            "mee-maw" => new[] { LoadFixture("mee-maw-11") },
            _ => new[] { LoadFixture("corrected-593"), LoadFixture("corrected-67") }
        });

    internal static object MapView(Section section, Traversal run, string? nextSection = null, int player = 1) => new
    {
        nodes = section.Nodes.Select(node => new { node.Id, node.Role, node.Depth, node.Lane,
            securityQuota = node.Role == Role.Security ? node.SecurityQuota ?? SecurityCheckpoint.DefaultQuota : (int?)null }),
        links = section.Links,
        layout = section.Layout,
        sectionId = section.Id,
        nextSection = run.Complete ? nextSection : null,
        current = run.CurrentId,
        legal = run.LegalDestinations,
        cleared = run.Cleared,
        bypassed = run.Bypassed(),
        encounterPending = run.EncounterPending,
        security = run.Security,
        serviceOpen = run.ServiceOpen,
        canEnterService = run.CanEnterService,
        openStock = run.OpenStock,
        challengeAvailable = run.ChallengeAvailable,
        challengeActive = run.ChallengeActive,
        complete = run.Complete,
        floor = section.Layout == null ? null : new
        {
            run.GateUnlocked, run.FullClearEarned, run.OverridesCleared, run.OrdinaryCleared, run.OrdinaryRequired,
            run.PubAdmissions, run.VendorLockdown, run.CanSteal, run.InFinalPrep, run.PartySize,
            reward = run.Rewards(player)
        }
    };

    internal static object Replay(GenerationInputs inputs, GenerationResult result, Traversal? run,
        IEnumerable<Command> commands, TowerRun? tower = null)
    {
        var section = result.Section;
        var logicalGraph = section == null ? null : new
        {
            nodes = section.Nodes.Select(node => new { node.Id, node.Role, node.Depth, node.RequiredAnchor }),
            links = section.Links
        };
        return new
        {
            securityRules = "security-minigames-01",
            inputs,
            section,
            result.Attempts,
            graphFingerprint = logicalGraph == null ? null : Hash(logicalGraph),
            sectionFingerprint = section == null ? null : Hash(section),
            actions = commands,
            waveTrace = run?.WaveTrace,
            finalState = run == null ? null : MapView(tower?.Current.Generation.Section ?? section!, run, tower?.NextSection),
            sections = tower?.Sections.Where(item => item.Generation.Section != null).Select(item => new
            {
                item.Inputs,
                item.Generation.Section,
                item.Generation.Attempts,
                sectionFingerprint = Hash(item.Generation.Section!)
            }),
            rejectedTransition = tower?.RejectedTransition?.Attempts,
            playerRewards = run?.InFinalPrep == true ? Enumerable.Range(1, run.PartySize).Select(run.Rewards) : null
        };
    }

    private static async Task Serve(int port)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        Console.WriteLine($"Directive Zero · http://localhost:{port}/");
        TowerRun? tower = null;
        var history = new List<Command>();

        while (true)
        {
            var context = await listener.GetContextAsync();
            var response = context.Response;
            try
            {
                string path = context.Request.Url!.AbsolutePath;
                string method = context.Request.HttpMethod;
                if (method == "GET" && path is ("/" or "/map.css" or "/map.js" or "/security-game.js" or "/security-game.css" or
                    "/security-code.html" or "/security-antivirus.html" or "/security-timing.html" or
                    "/security-relay.html" or "/security-skimmer.html" or "/security-command.html"))
                {
                    var (file, type) = path switch
                    {
                        "/" => ("index.html", "text/html"),
                        _ when path.EndsWith(".css", StringComparison.Ordinal) => (path[1..], "text/css"),
                        _ when path.EndsWith(".js", StringComparison.Ordinal) => (path[1..], "application/javascript"),
                        _ => (path[1..], "text/html")
                    };
                    response.ContentType = type + "; charset=utf-8";
                    var viewerDirectory = Path.Combine(AppContext.BaseDirectory, "Viewer");
                    if (file.StartsWith("security-", StringComparison.Ordinal) &&
                        file.EndsWith(".html", StringComparison.Ordinal))
                    {
                        // Codespaces private forwarded ports can withhold stylesheet/script responses
                        // from sandboxed iframes. Embed both small shared assets into the HTML
                        // response, so the minigame remains fully styled and functional.
                        string html = await File.ReadAllTextAsync(Path.Combine(viewerDirectory, file));
                        string css = await File.ReadAllTextAsync(Path.Combine(viewerDirectory, "security-game.css"));
                        string script = await File.ReadAllTextAsync(Path.Combine(viewerDirectory, "security-game.js"));
                        string embedded = EmbedSecurityAssets(html, css, script);
                        response.Headers["Cache-Control"] = "no-store";
                        await response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(embedded));
                    }
                    else
                    {
                        await response.OutputStream.WriteAsync(
                            await File.ReadAllBytesAsync(Path.Combine(viewerDirectory, file)));
                    }
                }
                else if (method == "POST" && path == "/generate")
                {
                    var request = await Read<StartRequest>(context);
                    var inputs = new GenerationInputs(request.Seed, request.PartySize, attemptLimit: request.AttemptLimit,
                        profile: ParseProfile(request.Profile));
                    tower = new TowerRun(inputs, Generate);
                    history.Clear();
                    if (tower.Current.Traversal == null)
                        await Write(response, new { error = "Every candidate failed validation. See the replay export." }, 422);
                    else
                        await Write(response, MapView(tower.Current.Generation.Section!, tower.Current.Traversal, tower.NextSection));
                }
                else if (method == "POST" && path == "/action")
                {
                    var command = await Read<Command>(context);
                    if (tower == null || !tower.Apply(command.Action, command.Destination, command.Player ?? 1))
                    {
                        string error = command.Action == RunAction.EnterSecurityKey && tower?.Current.Traversal?.Security?.Key != null
                            ? "The checkpoint did not recognize that key."
                            : command.Action == RunAction.ContinueSection && tower?.RejectedTransition != null
                            ? "The next section failed validation. See the replay export."
                            : "This action is unavailable from the current node.";
                        await Write(response, new { error }, 409);
                    }
                    else
                    {
                        history.Add(command);
                        await Write(response, MapView(tower.Current.Generation.Section!, tower.Current.Traversal!, tower.NextSection, command.Player ?? 1));
                    }
                }
                else if (method == "GET" && path == "/view" && tower?.Current.Traversal != null)
                {
                    int player = Parse(context.Request.QueryString["player"] ?? "1");
                    if (player < 1 || player > tower.Current.Inputs.PartySize)
                        await Write(response, new { error = "Choose a player in this party." }, 400);
                    else
                        await Write(response, MapView(tower.Current.Generation.Section!, tower.Current.Traversal, tower.NextSection, player));
                }
                else if (method == "GET" && path == "/replay" && tower != null)
                {
                    var first = tower.Sections[0];
                    response.AddHeader("Content-Disposition", "attachment; filename=tower-replay.json");
                    await Write(response, Replay(first.Inputs, first.Generation, tower.Current.Traversal, history, tower));
                }
                else
                    await Write(response, new { error = "Page unavailable." }, 404);
            }
            catch (Exception error) when (error is ArgumentException or JsonException or FormatException or OverflowException)
            {
                await Write(response, new { error = error.Message }, 400);
            }
            catch (IOException error)
            {
                Console.Error.WriteLine(error.Message);
            }
            finally
            {
                response.Close();
            }
        }
    }

    internal static string EmbedSecurityAssets(string html, string css, string script)
    {
        const string cssLink = "<link rel=\"stylesheet\" href=\"/security-game.css\">";
        const string jsLink = "<script src=\"/security-game.js\"></script>";
        if (!html.Contains(cssLink, StringComparison.Ordinal) ||
            !html.Contains(jsLink, StringComparison.Ordinal))
            throw new InvalidOperationException("Security minigame is missing its shared assets.");
        return html.Replace(cssLink, "<style>\n" + css + "\n</style>", StringComparison.Ordinal)
            .Replace(jsLink, "<script>\n" + script + "\n</script>", StringComparison.Ordinal);
    }

    private static async Task<T> Read<T>(HttpListenerContext context) where T : class
    {
        string? contentType = context.Request.ContentType?.Split(';')[0].Trim();
        if (!string.Equals(contentType, "application/json", StringComparison.OrdinalIgnoreCase))
            throw new JsonException("Expected an application/json request.");
        return await JsonSerializer.DeserializeAsync<T>(context.Request.InputStream, Json)
            ?? throw new JsonException("Expected a JSON request.");
    }

    private static async Task Write(HttpListenerResponse response, object value, int status = 200)
    {
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.Headers["Cache-Control"] = "no-store";
        await JsonSerializer.SerializeAsync(response.OutputStream, value, Json);
    }

    private sealed record Fixture(NodeRow[] Nodes, LinkRow[] Links, string[] ChallengeOrigins, Dictionary<string, MapPoint>? Layout = null);
    private sealed record NodeRow(string Id, Role Role, int Depth, double Lane, int? SecurityQuota = null);
    private sealed record LinkRow(string From, string To);
    private sealed record StartRequest(int Seed, int PartySize, int AttemptLimit = 6, string? Profile = null);
    internal sealed record Command(RunAction Action, string? Destination, int? Player = null);
}
