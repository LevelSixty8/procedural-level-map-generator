using System;
using System.Collections.Generic;
using System.Linq;

namespace DirectiveZero.Tower
{
    internal static class MeeMawGenerator
    {
        // These degree-two activities can be contracted without removing the authored anchors.
        private static readonly string[] Adjustable = { "CO3", "CO4", "DEC", "DEC2", "SEC5" };

        internal static Section Build(GenerationInputs inputs, Section template, int attempt)
        {
            var draw = new SeededDraw(inputs, "mee-maw-layout", attempt);
            var nodes = template.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
            var points = template.Layout!.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
            var links = template.Links.ToList();
            int budget = 20 + draw.Next(7);

            var adjustable = Adjustable.ToList();
            while (nodes.Values.Count(node => MeeMawValidator.Counts(node.Role)) > budget && adjustable.Count > 0)
            {
                int index = draw.Next(adjustable.Count);
                string id = adjustable[index];
                adjustable.RemoveAt(index);
                var neighbors = links.Where(link => link.From == id).Select(link => link.To).ToArray();
                if (neighbors.Length != 2)
                    continue;
                links.RemoveAll(link => link.From == id || link.To == id);
                if (!links.Any(link => link.From == neighbors[0] && link.To == neighbors[1]))
                {
                    links.Add(new Link(neighbors[0], neighbors[1]));
                    links.Add(new Link(neighbors[1], neighbors[0]));
                }
                nodes.Remove(id);
                points.Remove(id);
            }

            if (budget > 25)
            {
                const string a = "NWJ", b = "DEC", added = "ANNEX";
                var left = points[a];
                var right = points[b];
                nodes.Add(added, new Node(added, Role.Combat, 0, 0));
                points.Add(added, new MapPoint((left.X + right.X) / 2, (left.Y + right.Y) / 2));
                links.RemoveAll(link => link.From == a && link.To == b || link.From == b && link.To == a);
                links.AddRange(new[] { new Link(a, added), new Link(added, a), new Link(added, b), new Link(b, added) });
            }

            string gate = nodes.Values.Single(node => node.Role == Role.FinalGate).Id;
            string[] westApproaches = { "CO1", "SEC4", "DEC5" };
            string approach = westApproaches[draw.Next(westApproaches.Length)];
            links.RemoveAll(link => link.From == "CO1" && link.To == gate);
            links.Add(new Link(approach, gate));

            var ordinary = nodes.Values.Where(node => Roles.IsOrdinary(node.Role))
                .OrderBy(node => node.Id, StringComparer.Ordinal).ToArray();
            var roles = ordinary.Select(node => node.Role).ToList();
            var content = new SeededDraw(inputs, "mee-maw-content", attempt);
            foreach (var node in ordinary)
            {
                int index = content.Next(roles.Count);
                nodes[node.Id] = new Node(node.Id, roles[index], 0, 0);
                roles.RemoveAt(index);
            }

            if (content.Next(4) == 0)
                nodes["CO2"] = new Node("CO2", Role.Tinkerer, 0, 0);

            var stock = new Dictionary<string, Stock>(StringComparer.Ordinal)
            {
                ["Pub"] = SectionGenerator.MockStock(Role.PremiumPub, content.Next(6)),
                ["Vendor"] = SectionGenerator.MockStock(Role.Shop, content.Next(6))
            };
            var offers = nodes.Values.OrderBy(node => node.Id, StringComparer.Ordinal)
                .Where(node => Roles.CanHostChallenge(node, -1) && content.Next(100) < 10).ToList();
            var selected = new List<string>();
            while (offers.Count > 0 && selected.Count < budget / 8)
            {
                int index = content.Next(offers.Count);
                selected.Add(offers[index].Id);
                offers.RemoveAt(index);
            }
            return new Section(inputs.SectionId, nodes.Values, links, stock, selected, points);
        }
    }

    public sealed class MeeMawMetrics
    {
        internal MeeMawMetrics(int count, int ordinary, IDictionary<string, int> routes, int? lightRoute)
        {
            CountedNodes = count;
            OrdinaryActivities = ordinary;
            GateMovesByOrder = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(routes);
            LightRouteMoves = lightRoute;
        }
        public int CountedNodes { get; }
        public int OrdinaryActivities { get; }
        public IReadOnlyDictionary<string, int> GateMovesByOrder { get; }
        public int? LightRouteMoves { get; }
    }

    public static class MeeMawValidator
    {
        internal static bool Counts(Role role) => role != Role.Entry && role != Role.Override && role != Role.FinalGate;

        public static ValidationReport Validate(Section section)
        {
            var errors = new List<string>();
            var strikes = new List<string[]>();
            ValidationReport Invalid() => new ValidationReport(errors, strikes, 0, 0);
            if (section.Nodes.Any(node => string.IsNullOrWhiteSpace(node.Id)) ||
                section.Nodes.Select(node => node.Id).Distinct().Count() != section.Nodes.Count)
            {
                errors.Add("NODE_IDS: Expected unique nonempty IDs.");
                return Invalid();
            }
            var nodes = section.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
            var entry = nodes.Values.Where(node => node.Role == Role.Entry).ToArray();
            var gate = nodes.Values.Where(node => node.Role == Role.FinalGate).ToArray();
            var overrides = nodes.Values.Where(node => node.Role == Role.Override).Select(node => node.Id).ToArray();
            var vendor = nodes.Values.Where(node => node.Role == Role.SpecialVendor).ToArray();
            var pubs = nodes.Values.Where(node => node.Role == Role.PremiumPub).ToArray();
            var ordinary = nodes.Values.Where(node => Roles.IsOrdinary(node.Role)).Select(node => node.Id).ToArray();
            int count = nodes.Values.Count(node => Counts(node.Role));
            if (entry.Length != 1 || gate.Length != 1 || overrides.Length != 3 || vendor.Length != 1 || pubs.Length != 1)
            {
                errors.Add("MEE_MAW_ANCHORS: Expected Entry, three Overrides, Gate, Premium Pub, and Special Vendor.");
                return Invalid();
            }
            if (count < 20 || count > 26 || nodes.Values.Count(n => n.Role == Role.Junction) > 4 ||
                nodes.Values.Count(n => n.Role == Role.Tinkerer) > 1 ||
                nodes.Values.Any(n => !Enum.IsDefined(typeof(Role), n.Role) ||
                    n.Role == Role.Miniboss || n.Role == Role.Brother || n.Role == Role.Exit ||
                    n.Role == Role.Shop || n.Role == Role.Pub || n.Role == Role.Story))
                errors.Add("MEE_MAW_PROFILE: Expected 20–26 counted nodes with legal floor roles.");
            if (section.Layout == null || !nodes.Keys.All(section.Layout.ContainsKey) ||
                section.Layout.Values.Any(p => double.IsNaN(p.X) || double.IsNaN(p.Y) ||
                    double.IsInfinity(p.X) || double.IsInfinity(p.Y)))
                errors.Add("MEE_MAW_LAYOUT: Every node needs a finite map position.");

            string start = entry[0].Id, end = gate[0].Id;
            var graph = nodes.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            foreach (var edge in section.Links)
                if (!graph.ContainsKey(edge.From) || !graph.ContainsKey(edge.To) || edge.From == edge.To ||
                    edge.From == end || !graph[edge.From].Add(edge.To))
                    errors.Add($"MEE_MAW_EDGE: {edge.From} → {edge.To}");
            var approaches = graph.Keys.Where(id => graph[id].Contains(end)).ToArray();
            if (approaches.Length == 0)
                errors.Add("GATE_ACCESS: Expected at least one incoming gate approach.");
            foreach (string id in graph.Keys)
                foreach (string destination in graph[id].Where(to => to != end))
                    if (!graph[destination].Contains(id))
                        errors.Add($"MEE_MAW_DIRECTION: {id} → {destination} should be bidirectional.");

            foreach (var merchant in pubs.Concat(vendor))
                if (!section.Stock.TryGetValue(merchant.Id, out var stock) || stock.Weapons.Count < 2 ||
                    stock.Weapons.Distinct().Count() != stock.Weapons.Count ||
                    merchant.Role == Role.PremiumPub && (stock.DataFiles.Count > 0 || stock.AgentFiles.Count > 0))
                    errors.Add($"MERCHANT_STOCK: {merchant.Id}");
            if (section.ChallengeOrigins.Count > count / 8 ||
                section.ChallengeOrigins.Distinct().Count() != section.ChallengeOrigins.Count ||
                section.ChallengeOrigins.Any(id => !nodes.TryGetValue(id, out var node) || !Roles.CanHostChallenge(node, -1)))
                errors.Add("CHALLENGE_ORIGIN: Invalid source or attachment count.");

            if (errors.Count != 0)
                return Invalid();
            if (Reach(graph, start, end, null).Count != nodes.Count - 1)
                errors.Add("UNREACHABLE: The locked gate must leave all main nodes reachable.");
            var vendorClosed = Reach(graph, start, end, vendor[0].Id);
            if (!ordinary.Concat(overrides).Concat(approaches).All(vendorClosed.Contains))
                errors.Add("VENDOR_CLOSURE: A required node or gate approach gets cut off.");
            if (errors.Count != 0)
                return Invalid();

            var routes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string a in overrides)
            foreach (string b in overrides.Where(id => id != a))
            {
                string c = overrides.Single(id => id != a && id != b);
                var moves = OrderedGate(graph, start, end, new[] { a, b, c });
                if (moves == null)
                    errors.Add($"OVERRIDE_ORDER: {a}, {b}, {c}");
                else
                    routes.Add($"{a}-{b}-{c}", moves.Value);
            }
            if (errors.Count != 0)
                return Invalid();
            var light = LightGate(graph, start, end, overrides, ordinary, routes.Values.Min() + 2);
            if (light == null)
                strikes.Add(new[] { "GATE_PACING", "No route within two moves of shortest clears at most three activities." });
            foreach (string id in overrides)
                foreach (string adjacent in graph[id].Where(n => nodes[n].Role == Role.Junction).OrderBy(n => n, StringComparer.Ordinal))
                    strikes.Add(new[] { "OVERRIDE_BUFFER", id, adjacent });
            return new ValidationReport(errors, strikes, routes.Count, 0,
                new MeeMawMetrics(count, ordinary.Length, routes, light));
        }

        private static HashSet<string> Reach(Dictionary<string, HashSet<string>> graph, string start, string gate, string? closed)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { start };
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.Count > 0)
                foreach (string id in graph[queue.Dequeue()])
                    if (id != gate && id != closed && seen.Add(id))
                        queue.Enqueue(id);
            return seen;
        }

        private static int? OrderedGate(Dictionary<string, HashSet<string>> graph, string start, string gate, string[] order)
        {
            var seen = new HashSet<(string, int)> { (start, 0) };
            var queue = new Queue<(string Node, int Step, int Moves)>();
            queue.Enqueue((start, 0, 0));
            while (queue.Count > 0)
            {
                var (id, step, moves) = queue.Dequeue();
                foreach (string next in graph[id])
                {
                    if (next == gate)
                    {
                        if (step == order.Length)
                            return moves + 1;
                        continue;
                    }
                    int index = Array.IndexOf(order, next);
                    if (index > step)
                        continue;
                    int progress = index == step ? step + 1 : step;
                    if (seen.Add((next, progress)))
                        queue.Enqueue((next, progress, moves + 1));
                }
            }
            return null;
        }

        private static int? LightGate(Dictionary<string, HashSet<string>> graph, string start, string gate,
            string[] overrides, string[] ordinary, int limit)
        {
            var seen = new HashSet<(string, int, int)> { (start, 0, 0) };
            var queue = new Queue<(string Node, int Overrides, int Ordinary, int Moves)>();
            queue.Enqueue((start, 0, 0, 0));
            while (queue.Count > 0)
            {
                var (id, required, cleared, moves) = queue.Dequeue();
                if (moves >= limit)
                    continue;
                foreach (string next in graph[id])
                {
                    if (next == gate)
                    {
                        if (required == 7)
                            return moves + 1;
                        continue;
                    }
                    int ov = Array.IndexOf(overrides, next);
                    int or = Array.IndexOf(ordinary, next);
                    int newRequired = ov < 0 ? required : required | 1 << ov;
                    int newCleared = or < 0 ? cleared : cleared | 1 << or;
                    int aboveThree = newCleared;
                    for (int i = 0; i < 3; i++)
                        aboveThree &= aboveThree - 1;
                    if (aboveThree == 0 && seen.Add((next, newRequired, newCleared)))
                        queue.Enqueue((next, newRequired, newCleared, moves + 1));
                }
            }
            return null;
        }
    }
}
