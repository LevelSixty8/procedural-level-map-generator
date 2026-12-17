using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace DirectiveZero.Tower
{
    public enum Role
    {
        Entry, Combat, Security, Decoding, Story, Miniboss, Shop, Pub, Tinkerer, SpecialVendor, Override, Brother, Exit, Junction, PremiumPub, FinalGate
    }

    public sealed class Node
    {
        public Node(string id, Role role, int depth, double lane, bool requiredAnchor = false,
            bool challengeBlocked = false, int? securityQuota = null)
        {
            if (securityQuota.HasValue && (role != Role.Security || securityQuota.Value < 1))
                throw new ArgumentOutOfRangeException(nameof(securityQuota), "Set a positive quota on a Security node.");
            Id = id;
            Role = role;
            Depth = depth;
            Lane = lane;
            RequiredAnchor = requiredAnchor;
            ChallengeBlocked = challengeBlocked;
            SecurityQuota = securityQuota;
        }

        public string Id { get; }
        public Role Role { get; }
        public int Depth { get; }
        public double Lane { get; }
        public bool RequiredAnchor { get; }
        public bool ChallengeBlocked { get; }
        public int? SecurityQuota { get; }
    }

    public sealed class Link
    {
        public Link(string from, string to)
        {
            From = from;
            To = to;
        }

        public string From { get; }
        public string To { get; }
    }

    public sealed class Stock
    {
        public Stock(IEnumerable<string> weapons, IEnumerable<string> dataFiles, IEnumerable<string> agentFiles)
        {
            Weapons = Array.AsReadOnly(weapons.ToArray());
            DataFiles = Array.AsReadOnly(dataFiles.ToArray());
            AgentFiles = Array.AsReadOnly(agentFiles.ToArray());
        }

        public IReadOnlyList<string> Weapons { get; }
        public IReadOnlyList<string> DataFiles { get; }
        public IReadOnlyList<string> AgentFiles { get; }
    }

    public sealed class MapPoint
    {
        public MapPoint(double x, double y) { X = x; Y = y; }
        public double X { get; }
        public double Y { get; }
    }

    public sealed class Section
    {
        public Section(string id, IEnumerable<Node> nodes, IEnumerable<Link> links,
            IDictionary<string, Stock> stock, IEnumerable<string> challengeOrigins,
            IDictionary<string, MapPoint>? layout = null)
        {
            Id = id;
            Nodes = Array.AsReadOnly(nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray());
            Links = Array.AsReadOnly(links.OrderBy(link => link.From, StringComparer.Ordinal)
                .ThenBy(link => link.To, StringComparer.Ordinal).ToArray());
            Stock = new ReadOnlyDictionary<string, Stock>(new SortedDictionary<string, Stock>(stock, StringComparer.Ordinal));
            Layout = layout == null ? null : new ReadOnlyDictionary<string, MapPoint>(
                new SortedDictionary<string, MapPoint>(layout, StringComparer.Ordinal));
            ChallengeOrigins = Array.AsReadOnly(challengeOrigins.OrderBy(origin => origin, StringComparer.Ordinal).ToArray());
        }

        public string Id { get; }
        public IReadOnlyList<Node> Nodes { get; }
        public IReadOnlyList<Link> Links { get; }
        public IReadOnlyDictionary<string, Stock> Stock { get; }
        public IReadOnlyList<string> ChallengeOrigins { get; }
        public IReadOnlyDictionary<string, MapPoint>? Layout { get; }
    }

    public enum SectionProfile { Brother, Buffer, MeeMaw }

    public sealed class GenerationInputs
    {
        public GenerationInputs(int seed, int partySize = 1, string? sectionId = null,
            int attemptLimit = 6, int strikeCutoff = 4, SectionProfile profile = SectionProfile.Brother)
        {
            if (!Enum.IsDefined(typeof(SectionProfile), profile))
                throw new ArgumentOutOfRangeException(nameof(profile));
            sectionId ??= profile switch { SectionProfile.MeeMaw => "mee-maw", SectionProfile.Buffer => "buffer-1", _ => "brother-1" };
            Kind = profile;
            if (partySize < 1 || partySize > 4)
                throw new ArgumentOutOfRangeException(nameof(partySize));
            if (string.IsNullOrWhiteSpace(sectionId))
                throw new ArgumentException("Enter a section ID.", nameof(sectionId));
            if (attemptLimit < 0 || attemptLimit > 100)
                throw new ArgumentOutOfRangeException(nameof(attemptLimit));
            if (strikeCutoff < 1 || strikeCutoff > 20)
                throw new ArgumentOutOfRangeException(nameof(strikeCutoff));
            Seed = seed;
            PartySize = partySize;
            SectionId = sectionId;
            AttemptLimit = attemptLimit;
            StrikeCutoff = strikeCutoff;
        }

        public int Seed { get; }
        public int PartySize { get; }
        public string SectionId { get; }
        public int AttemptLimit { get; }
        public int StrikeCutoff { get; }
        public string World => "tower";
        internal SectionProfile Kind { get; }
        public string Profile => Kind switch { SectionProfile.MeeMaw => "mee-maw", SectionProfile.Buffer => "buffer", _ => "brother" };
        public string Difficulty => "reference";
        public string RulesVersion => Profile + "-01";
        public string SchemaVersion => "tower-map-01";
        public string RegistryVersion => Kind switch { SectionProfile.MeeMaw => "tower-roles-03", SectionProfile.Buffer => "tower-roles-02", _ => "tower-roles-01" };
    }

    internal static class Roles
    {
        internal static bool IsMerchant(Role role) => role == Role.Shop || role == Role.Pub || role == Role.PremiumPub;
        internal static bool IsEconomy(Role role) => IsMerchant(role) || role == Role.Tinkerer || role == Role.SpecialVendor;
        internal static bool IsOrdinary(Role role) => role == Role.Combat || role == Role.Decoding || role == Role.Security;
        internal static bool RequiresClear(Role role) =>
            IsOrdinary(role) || role == Role.Story || role == Role.Miniboss || role == Role.Brother || role == Role.Override;
        internal static bool CanHostChallenge(Node node, int cutDepth) =>
            !node.ChallengeBlocked && (IsOrdinary(node.Role) || node.Role == Role.Miniboss && node.Depth != cutDepth);
    }
}
