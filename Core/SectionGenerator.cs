using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DirectiveZero.Tower
{
    public sealed class GenerationAttempt
    {
        internal GenerationAttempt(string candidate, ValidationReport report, bool accepted)
        {
            Candidate = candidate;
            Report = report;
            Accepted = accepted;
        }

        public string Candidate { get; }
        public ValidationReport Report { get; }
        public bool Accepted { get; }
    }

    public sealed class GenerationResult
    {
        internal GenerationResult(Section? section, List<GenerationAttempt> attempts)
        {
            Section = section;
            Attempts = attempts.AsReadOnly();
        }

        public Section? Section { get; }
        public IReadOnlyList<GenerationAttempt> Attempts { get; }
    }

    public static class BrotherGenerator
    {
        public static GenerationResult Generate(GenerationInputs inputs, IEnumerable<Section> fallbacks) =>
            SectionGenerator.Generate(inputs, fallbacks);

        public static Stock MockStock(Role role, int offset) => SectionGenerator.MockStock(role, offset);
    }

    public static class SectionGenerator
    {
        public static GenerationResult Generate(GenerationInputs inputs, IEnumerable<Section> fallbacks)
        {
            var templates = fallbacks.ToArray();
            var attempts = new List<GenerationAttempt>();
            bool Accept(string name, Section section)
            {
                var report = SectionValidator.Validate(section, inputs.Kind);
                bool accepted = report.Passes(inputs.StrikeCutoff);
                attempts.Add(new GenerationAttempt(name, report, accepted));
                return accepted;
            }

            for (int attempt = 1; attempt <= inputs.AttemptLimit; attempt++)
            {
                if (inputs.Kind == SectionProfile.MeeMaw && templates.Length == 0)
                    break;
                var candidate = inputs.Kind switch
                {
                    SectionProfile.Buffer => BuildBuffer(inputs, attempt),
                    SectionProfile.MeeMaw => MeeMawGenerator.Build(inputs, templates[0], attempt),
                    _ => BuildBrother(inputs, attempt)
                };
                if (Accept($"generated-{attempt}", candidate))
                    return new GenerationResult(candidate, attempts);
            }

            foreach (var fallback in templates)
            {
                var candidate = new Section(inputs.SectionId, fallback.Nodes, fallback.Links,
                    fallback.Stock.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                    fallback.ChallengeOrigins, fallback.Layout?.ToDictionary(item => item.Key, item => item.Value));
                if (Accept($"fallback-{fallback.Id}", candidate))
                    return new GenerationResult(candidate, attempts);
            }

            return new GenerationResult(null, attempts);
        }

        private static Section BuildBrother(GenerationInputs inputs, int attempt)
        {
            var layout = new SeededDraw(inputs, "layout", attempt);
            var services = new SeededDraw(inputs, "services", attempt);
            var stock = new SeededDraw(inputs, "stock", attempt);
            var challenges = new SeededDraw(inputs, "challenges", attempt);
            int height = 13 + layout.Next(5);
            int cut = height / 2 + layout.Next(3);
            var layers = new List<Node[]>();
            for (int depth = 1; depth <= height; depth++)
            {
                int width = depth == 1 || depth == height ? 1 :
                    depth == cut ? 1 + layout.Next(2) : 1 + layout.Next(3);
                var layer = new Node[width];
                for (int lane = 0; lane < width; lane++)
                {
                    Role role = depth == 1 ? Role.Entry : depth == height ? Role.Brother :
                        depth == cut ? Role.Miniboss : PickOrdinary(layout);
                    layer[lane] = new Node($"N{depth:D2}-{lane + 1}", role, depth, lane - (width - 1) / 2.0);
                }
                layers.Add(layer);
            }

            var links = new List<Link>();
            for (int i = 0; i < layers.Count - 1; i++)
                TieLayers(layers[i], layers[i + 1], layout, links);
            var nodes = layers.SelectMany(layer => layer).ToArray();
            var adjacency = nodes.ToDictionary(node => node.Id, _ => new List<string>(), StringComparer.Ordinal);
            foreach (var link in links)
                adjacency[link.From].Add(link.To);

            // Generation uses forward-layer edges, so every path has exactly one move per depth.
            // The validator uses the actual path lengths, including laterals in authored input.
            var slots = nodes.Where(node => node.Role == Role.Combat && node.Depth >= 4).ToArray();
            var pairs = new List<(string Merchant, string Tinkerer)>();
            foreach (var merchant in slots)
            {
                var reachable = ReachFrom(merchant.Id, adjacency);
                foreach (var tinkerer in slots)
                    if (tinkerer.Depth >= merchant.Depth + 2 && reachable.Contains(tinkerer.Id))
                        pairs.Add((merchant.Id, tinkerer.Id));
            }

            var inventories = new Dictionary<string, Stock>(StringComparer.Ordinal);
            if (pairs.Count > 0)
            {
                var pair = pairs[services.Next(pairs.Count)];
                Role merchantRole = services.Next(2) == 0 ? Role.Shop : Role.Pub;
                nodes = nodes.Select(node =>
                    node.Id == pair.Merchant ? new Node(node.Id, merchantRole, node.Depth, node.Lane) :
                    node.Id == pair.Tinkerer ? new Node(node.Id, Role.Tinkerer, node.Depth, node.Lane) : node).ToArray();
                inventories.Add(pair.Merchant, MockStock(merchantRole, stock.Next(6)));
            }

            var origins = nodes.Where(node => Roles.CanHostChallenge(node, cut) && challenges.Next(100) < 10)
                .Select(node => node.Id).ToArray();
            return new Section(inputs.SectionId, nodes, links, inventories, origins);
        }

        private static Section BuildBuffer(GenerationInputs inputs, int attempt)
        {
            var layout = new SeededDraw(inputs, "layout", attempt);
            var stock = new SeededDraw(inputs, "stock", attempt);
            var challenges = new SeededDraw(inputs, "challenges", attempt);
            int height = 4 + layout.Next(5);
            int forkDepth = 2 + layout.Next(2);
            int shopLane = layout.Next(2);
            var layers = new List<Node[]>();
            var inventories = new Dictionary<string, Stock>(StringComparer.Ordinal);

            for (int depth = 1; depth <= height; depth++)
            {
                int width = depth < forkDepth || depth == height ? 1 : depth == forkDepth ? 2 : 1 + layout.Next(3);
                var layer = new Node[width];
                for (int lane = 0; lane < width; lane++)
                {
                    Role role = depth == 1 ? Role.Entry : depth == height ? Role.Exit : depth == forkDepth ?
                        lane == shopLane ? Role.Shop : Role.Tinkerer : PickOrdinary(layout);
                    string id = $"B{depth:D2}-{lane + 1}";
                    layer[lane] = new Node(id, role, depth, lane - (width - 1) / 2.0);
                    if (role == Role.Shop)
                        inventories.Add(id, MockStock(role, stock.Next(6)));
                }
                layers.Add(layer);
            }

            var links = new List<Link>();
            for (int i = 0; i < layers.Count - 1; i++)
                TieLayers(layers[i], layers[i + 1], layout, links);

            var nodes = layers.SelectMany(layer => layer).ToArray();
            var origins = nodes.Where(node => Roles.IsOrdinary(node.Role) && challenges.Next(100) < 10)
                .Select(node => node.Id);
            return new Section(inputs.SectionId, nodes, links, inventories, origins);
        }

        public static Stock MockStock(Role role, int offset)
        {
            string[] weapons = { "rifle", "shotgun", "sidearm", "carbine", "smg", "launcher" };
            bool pub = role == Role.Pub || role == Role.PremiumPub;
            int count = pub ? 2 : 3;
            var chosen = Enumerable.Range(0, count).Select(i => weapons[(i + offset) % weapons.Length]);
            return new Stock(chosen, pub ? Array.Empty<string>() : new[] { "data-01", "data-02" },
                pub ? Array.Empty<string>() : new[] { "agent-01", "agent-02" });
        }

        private static Role PickOrdinary(SeededDraw draw)
        {
            int roll = draw.Next(11);
            return roll < 5 ? Role.Combat : roll < 8 ? Role.Security : Role.Decoding;
        }

        private static void TieLayers(Node[] left, Node[] right, SeededDraw draw, List<Link> links)
        {
            var existing = new HashSet<(int, int)>();
            for (int i = 0; i < left.Length; i++)
                existing.Add((i, i * right.Length / left.Length));
            for (int j = 0; j < right.Length; j++)
                existing.Add((j * left.Length / right.Length, j));

            var optional = (from i in Enumerable.Range(0, left.Length)
                            from j in Enumerable.Range(0, right.Length)
                            where !existing.Contains((i, j))
                            orderby i, j
                            select (i, j)).ToList();
            int extras = Math.Min(optional.Count, draw.Next(3));
            for (int i = 0; i < extras; i++)
            {
                int index = draw.Next(optional.Count);
                existing.Add(optional[index]);
                optional.RemoveAt(index);
            }

            foreach (var edge in existing.OrderBy(edge => edge.Item1).ThenBy(edge => edge.Item2))
                links.Add(new Link(left[edge.Item1].Id, right[edge.Item2].Id));
        }

        private static HashSet<string> ReachFrom(string start, Dictionary<string, List<string>> graph)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Queue<string>();
            pending.Enqueue(start);
            while (pending.Count > 0)
                foreach (string target in graph[pending.Dequeue()])
                    if (visited.Add(target))
                        pending.Enqueue(target);
            return visited;
        }
    }

    internal sealed class SeededDraw
    {
        private readonly string _key;
        private int _index;

        internal SeededDraw(GenerationInputs inputs, string purpose, int attempt)
        {
            _key = FormattableString.Invariant(
                $"{inputs.RulesVersion}|{inputs.World}|{inputs.Profile}|{inputs.Difficulty}|{inputs.Seed}|{inputs.PartySize}|{inputs.SectionId.Length}:{inputs.SectionId}|{purpose}|{attempt}");
        }

        internal int Next(int max)
        {
            using var sha = SHA256.Create();
            var payload = Encoding.UTF8.GetBytes(_key + "|" + _index++.ToString(CultureInfo.InvariantCulture));
            var hash = sha.ComputeHash(payload);
            uint value = (uint)hash[0] << 24 | (uint)hash[1] << 16 | (uint)hash[2] << 8 | hash[3];
            return (int)(value % (uint)max);
        }
    }
}
