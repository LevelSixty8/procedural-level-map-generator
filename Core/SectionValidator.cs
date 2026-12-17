using System;
using System.Collections.Generic;
using System.Linq;

namespace DirectiveZero.Tower
{
    public sealed class ValidationReport
    {
        internal ValidationReport(List<string> errors, List<string[]> strikes, int routes, int buyThenUpgradeRoutes, MeeMawMetrics? meeMaw = null)
        {
            Errors = errors.AsReadOnly();
            Strikes = strikes.AsReadOnly();
            Routes = routes;
            BuyThenUpgradeRoutes = buyThenUpgradeRoutes;
            MeeMaw = meeMaw;
        }

        public IReadOnlyList<string> Errors { get; }
        public IReadOnlyList<string[]> Strikes { get; }
        public int Routes { get; }
        public int BuyThenUpgradeRoutes { get; }
        public MeeMawMetrics? MeeMaw { get; }
        public bool Passes(int cutoff) => Errors.Count == 0 && Strikes.Count < cutoff;
    }

    public static class BrotherValidator
    {
        public static ValidationReport Validate(Section section) => SectionValidator.Validate(section, SectionProfile.Brother);
    }

    public static class SectionValidator
    {
        public static ValidationReport Validate(Section section, SectionProfile profile)
        {
            if (profile == SectionProfile.MeeMaw)
                return MeeMawValidator.Validate(section);
            if (profile != SectionProfile.Brother && profile != SectionProfile.Buffer)
                throw new ArgumentOutOfRangeException(nameof(profile));
            bool buffer = profile == SectionProfile.Buffer;
            Role terminalRole = buffer ? Role.Exit : Role.Brother;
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
            var entries = nodes.Values.Where(node => node.Role == Role.Entry).ToArray();
            var terminals = nodes.Values.Where(node => node.Role == terminalRole).ToArray();
            if (entries.Length != 1 || terminals.Length != 1)
            {
                errors.Add($"BOUNDARIES: Expected one Entry and one {terminalRole}.");
                return Invalid();
            }

            var entry = entries[0];
            var terminal = terminals[0];
            var layers = nodes.Values.GroupBy(node => node.Depth).OrderBy(layer => layer.Key).ToArray();
            int minimumDepth = buffer ? 4 : 13;
            int maximumDepth = buffer ? 8 : 17;
            if (layers.Length < minimumDepth || layers.Length > maximumDepth || layers[0].Count() != 1 || layers.Last().Count() != 1 ||
                entry.Depth != 1 || terminal.Depth != layers.Length ||
                !layers.Select(layer => layer.Key).SequenceEqual(Enumerable.Range(1, layers.Length)))
                errors.Add($"DEPTH_RANGE: Expected {minimumDepth}–{maximumDepth} consecutive depths with Entry and {terminalRole} at the ends.");
            var forbidden = buffer
                ? new[] { Role.Brother, Role.Miniboss, Role.SpecialVendor, Role.Override }
                : new[] { Role.Exit, Role.Override };
            forbidden = forbidden.Concat(new[] { Role.FinalGate, Role.PremiumPub, Role.Junction }).ToArray();
            if (nodes.Values.Any(node => forbidden.Contains(node.Role) || !Enum.IsDefined(typeof(Role), node.Role)))
                errors.Add((buffer ? "BUFFER_ROLE" : "BROTHER_ROLE") + ": An illegal node role was found.");

            var next = nodes.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            foreach (var link in section.Links)
            {
                if (!nodes.TryGetValue(link.From, out var from) || !nodes.TryGetValue(link.To, out var to))
                {
                    errors.Add($"EDGE_ENDPOINT: {link.From} → {link.To}");
                    continue;
                }
                if (from.Id == terminal.Id || to.Depth < from.Depth || to.Depth > from.Depth + 1 ||
                    next[from.Id].Contains(to.Id))
                    errors.Add($"ILLEGAL_EDGE: {from.Id} → {to.Id}");
                next[from.Id].Add(to.Id);
            }
            if (next.Any(item => item.Value.Count > 3))
                errors.Add("LINK_CAP: More than three outgoing links.");
            if (errors.Count > 0)
                return Invalid();

            var indegree = nodes.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
            foreach (var link in section.Links)
                indegree[link.To]++;
            var queue = new Queue<string>(indegree.Where(item => item.Value == 0).Select(item => item.Key));
            var ordered = new List<string>();
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                ordered.Add(id);
                foreach (string target in next[id])
                    if (--indegree[target] == 0)
                        queue.Enqueue(target);
            }
            if (ordered.Count != nodes.Count)
            {
                errors.Add("CYCLE: Directed progression must be acyclic.");
                return Invalid();
            }

            var cuts = layers.Where(layer => layer.All(node => node.Role == Role.Miniboss)).ToArray();
            if (!buffer && cuts.Length != 1)
                errors.Add("MINIBOSS_CUT: Expected one pure Miniboss layer.");
            int cutDepth = cuts.Length == 1 ? cuts[0].Key : -1;
            if (cutDepth > 0 && cuts[0].Any(node => next[node.Id].Any(to => nodes[to].Depth == cutDepth)))
                errors.Add("MINIBOSS_CUT_LATERAL: The cut permits no same-depth edges.");

            var paths = new List<string[]>();
            var path = new List<string>();
            void Visit(string id)
            {
                path.Add(id);
                if (id == terminal.Id)
                    paths.Add(path.ToArray());
                else
                    foreach (string target in next[id])
                        Visit(target);
                path.RemoveAt(path.Count - 1);
            }
            Visit(entry.Id);
            var covered = new HashSet<string>(paths.SelectMany(route => route), StringComparer.Ordinal);
            foreach (string missing in nodes.Keys.Where(id => !covered.Contains(id)))
                errors.Add($"UNREACHABLE: {missing}");
            if (paths.Count == 0)
                return Invalid();

            foreach (var anchor in nodes.Values.Where(node => node.RequiredAnchor))
                if (paths.Any(route => !route.Contains(anchor.Id)))
                    errors.Add($"MANDATORY_BYPASS: {anchor.Id}");
            if (cutDepth > 0 && paths.Any(route => route.Count(id => nodes[id].Depth == cutDepth) != 1))
                errors.Add("MINIBOSS_CUT_BYPASS: A route fails to cross exactly one cut node.");

            var merchants = nodes.Values.Where(node => Roles.IsMerchant(node.Role)).ToArray();
            foreach (var merchant in merchants)
                if (!section.Stock.TryGetValue(merchant.Id, out var stock) || !ValidStock(merchant.Role, stock))
                    errors.Add($"MERCHANT_STOCK: {merchant.Id}");
            if (section.Stock.Keys.Any(id => !nodes.TryGetValue(id, out var node) || !Roles.IsMerchant(node.Role)))
                errors.Add("MERCHANT_STOCK: Inventory attached to a non-merchant.");
            if (!buffer && merchants.Length >= 2 && merchants.All(node => node.Role == Role.Shop))
                errors.Add("PUB_VARIANT: Two or more merchants must include a Pub.");

            if (buffer)
            {
                bool serviceFork = next.Values.Any(targets =>
                    targets.Where(id => Roles.IsMerchant(nodes[id].Role)).Any(shop =>
                        targets.Where(id => nodes[id].Role == Role.Tinkerer).Any(tinkerer =>
                            paths.All(route => !route.Contains(shop) || !route.Contains(tinkerer)))));
                if (!serviceFork)
                    errors.Add("BUFFER_SERVICE_FORK: Expected a local Shop-or-Tinkerer choice.");
                var approaches = paths.Select(route => route.TakeWhile(id => !Roles.IsEconomy(nodes[id].Role)).ToArray())
                    .Where((prefix, index) => prefix.Length < paths[index].Length).ToArray();
                var shortest = approaches.OrderBy(prefix => prefix.Count(id => Roles.IsOrdinary(nodes[id].Role))).FirstOrDefault();
                if (shortest != null && shortest.Count(id => Roles.IsOrdinary(nodes[id].Role)) >= 2)
                    strikes.Add(shortest);
            }

            var entryViolations = new SortedSet<string>(StringComparer.Ordinal);
            var pairViolations = new SortedSet<string>(StringComparer.Ordinal);
            var witnesses = new List<Streak>();
            int orderedServices = 0;
            foreach (var route in buffer ? Enumerable.Empty<string[]>() : paths)
            {
                bool buyThenUpgrade = false;
                for (int i = 0; i < route.Length; i++)
                {
                    var first = nodes[route[i]];
                    if (!Roles.IsEconomy(first.Role))
                        continue;
                    if (i < 3 && first.Role != Role.SpecialVendor)
                        entryViolations.Add(first.Id);
                    for (int j = i + 1; j < route.Length; j++)
                    {
                        var later = nodes[route[j]];
                        if (!Roles.IsEconomy(later.Role))
                            continue;
                        int minimum = Roles.IsMerchant(first.Role) && later.Role == Role.Tinkerer ||
                            first.Role == Role.Tinkerer && Roles.IsMerchant(later.Role) ? 1 : 2;
                        if (j - i - 1 < minimum)
                            pairViolations.Add($"{first.Id} → {later.Id}");
                        else if (Roles.IsMerchant(first.Role) && later.Role == Role.Tinkerer &&
                            section.Stock.TryGetValue(first.Id, out var stock) && ValidStock(first.Role, stock))
                            buyThenUpgrade = true;
                    }
                }
                if (buyThenUpgrade)
                    orderedServices++;
                CollectStreaks(route, nodes, witnesses);
            }

            foreach (string id in entryViolations)
                errors.Add($"SERVICE_ENTRY_SPACING: {id}");
            foreach (string pair in pairViolations)
                errors.Add($"ECONOMY_SPACING: {pair}");
            if (!buffer && orderedServices == 0)
                errors.Add("SHOP_BEFORE_TINKERER: No legal route offers a stocked merchant before a Tinkerer.");

            var seenOrigins = new HashSet<string>(StringComparer.Ordinal);
            foreach (string origin in section.ChallengeOrigins)
                if (!seenOrigins.Add(origin) || !nodes.TryGetValue(origin, out var node) ||
                    !Roles.CanHostChallenge(node, cutDepth) || next[origin].Count == 0)
                    errors.Add($"CHALLENGE_ORIGIN: {origin}");

            strikes.AddRange(witnesses.Select(streak => streak.Example)
                .OrderBy(route => string.Join(",", route), StringComparer.Ordinal));
            return new ValidationReport(errors, strikes, paths.Count, orderedServices);
        }

        private static bool ValidStock(Role role, Stock stock)
        {
            bool Enough(IReadOnlyList<string> items, int count) =>
                items.Count >= count && items.All(item => !string.IsNullOrWhiteSpace(item)) &&
                items.Distinct(StringComparer.Ordinal).Count() == items.Count;
            if (role == Role.Pub)
                return Enough(stock.Weapons, 2) && stock.DataFiles.Count == 0 && stock.AgentFiles.Count == 0;
            return Enough(stock.Weapons, 3) && Enough(stock.DataFiles, 2) && Enough(stock.AgentFiles, 2);
        }

        private static Role Family(Role role) => role == Role.Decoding ? Role.Security : role;

        private static void CollectStreaks(string[] route, Dictionary<string, Node> nodes, List<Streak> streaks)
        {
            int first = 0;
            while (first < route.Length)
            {
                Role family = Family(nodes[route[first]].Role);
                int end = first + 1;
                while (end < route.Length && Family(nodes[route[end]].Role) == family)
                    end++;
                if (end - first >= 3)
                {
                    var witness = route.Skip(first).Take(end - first).ToArray();
                    var overlapping = streaks.Where(streak => streak.Family == family &&
                        streak.Nodes.Overlaps(witness)).ToArray();
                    if (overlapping.Length == 0)
                        streaks.Add(new Streak(family, witness));
                    else
                    {
                        overlapping[0].Nodes.UnionWith(witness);
                        foreach (var other in overlapping.Skip(1))
                        {
                            overlapping[0].Nodes.UnionWith(other.Nodes);
                            streaks.Remove(other);
                        }
                    }
                }
                first = end;
            }
        }

        private sealed class Streak
        {
            internal Streak(Role family, string[] example)
            {
                Family = family;
                Example = example;
                Nodes = new HashSet<string>(example, StringComparer.Ordinal);
            }

            internal Role Family { get; }
            internal string[] Example { get; }
            internal HashSet<string> Nodes { get; }
        }
    }
}
