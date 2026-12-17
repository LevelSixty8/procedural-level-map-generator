using System;
using System.Collections.Generic;
using System.Linq;

namespace DirectiveZero.Tower
{
    public enum RunAction
    {
        Move, Clear, EnterService, LeaveService, StartChallenge, FinishChallenge, AbandonChallenge,
        ContinueSection, EnterFinalPrep, OpenPrepShop, OpenPrepTinkerer, Steal, ClaimReward, EnterBoss,
        CompleteSecurityTask, EnterSecurityKey
    }

    public sealed class RewardView
    {
        internal RewardView(int player, string? claimed, string[] offers)
        {
            Player = player;
            Claimed = claimed;
            Offers = Array.AsReadOnly(offers);
        }
        public int Player { get; }
        public string? Claimed { get; }
        public IReadOnlyList<string> Offers { get; }
    }

    public sealed class Traversal
    {
        private readonly Section _section;
        private readonly GenerationInputs _inputs;
        private readonly Dictionary<string, Node> _nodes;
        private readonly Dictionary<string, string[]> _links;
        private readonly HashSet<string> _cleared = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _visited = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _closedOffers = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _usedTinkerers = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<int, string> _claims = new Dictionary<int, string>();
        private readonly Dictionary<string, SecurityCheckpoint> _security = new Dictionary<string, SecurityCheckpoint>(StringComparer.Ordinal);
        private readonly WaveTracker _wave;
        private readonly string? _gateId;
        private readonly string[] _overrides;
        private readonly string[] _ordinary;
        private string? _openService;
        private bool _vendorClosed;
        private bool _vendorLockdown;
        private int _pubUses;
        private bool _pubRevoked;
        private bool _bossEntered;
        private static readonly Stock PrepStock = SectionGenerator.MockStock(Role.Shop, 0);

        public Traversal(Section section, GenerationInputs inputs, WaveTracker? wave = null)
        {
            _section = section;
            _inputs = inputs;
            _wave = wave ?? new WaveTracker(inputs);
            _nodes = section.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
            _links = _nodes.Keys.ToDictionary(id => id,
                id => section.Links.Where(link => link.From == id).Select(link => link.To).ToArray(),
                StringComparer.Ordinal);
            _gateId = section.Nodes.SingleOrDefault(node => node.Role == Role.FinalGate)?.Id;
            _overrides = section.Nodes.Where(node => node.Role == Role.Override).Select(node => node.Id).ToArray();
            _ordinary = section.Nodes.Where(node => Roles.IsOrdinary(node.Role)).Select(node => node.Id).ToArray();
            CurrentId = section.Nodes.Single(node => node.Role == Role.Entry).Id;
            _visited.Add(CurrentId);
        }

        public string CurrentId { get; private set; }
        public bool ServiceOpen => _openService != null;
        public bool ChallengeActive { get; private set; }
        public int WaveChance => _wave.Chance;
        public bool IsWave { get; private set; }
        public bool Complete => _nodes[CurrentId].Role == Role.Exit ||
            _nodes[CurrentId].Role == Role.Brother && _cleared.Contains(CurrentId) || _bossEntered;
        public bool EncounterPending => _vendorLockdown ||
            Roles.RequiresClear(_nodes[CurrentId].Role) && !_cleared.Contains(CurrentId);
        public bool ChallengeAvailable => !EncounterPending && !ChallengeActive && !ServiceOpen &&
            _section.ChallengeOrigins.Contains(CurrentId) && !_closedOffers.Contains(CurrentId);
        public Stock? OpenStock => _openService == "prep-shop" ? PrepStock :
            _openService != null && _section.Stock.TryGetValue(_openService, out var stock) ? stock : null;
        public IReadOnlyList<string> LegalDestinations => EncounterPending || ServiceOpen || ChallengeActive || Complete ?
            (IReadOnlyList<string>)Array.Empty<string>() :
            Array.AsReadOnly(_links[CurrentId].Where(id => id != _gateId || GateUnlocked).ToArray());
        public IEnumerable<string> Cleared => _cleared.OrderBy(id => id, StringComparer.Ordinal);
        public IReadOnlyList<string> WaveTrace => _wave.Trace;
        public bool GateUnlocked => _gateId != null && _overrides.All(_cleared.Contains);
        public bool FullClearEarned => GateUnlocked && _ordinary.All(_cleared.Contains);
        public int OverridesCleared => _overrides.Count(_cleared.Contains);
        public int OrdinaryCleared => _ordinary.Count(_cleared.Contains);
        public int OrdinaryRequired => _ordinary.Length;
        public int PubAdmissions => _gateId == null || _pubRevoked ? 0 : 3 - _pubUses;
        public bool VendorLockdown => _vendorLockdown;
        public bool InFinalPrep => CurrentId == _gateId && !_bossEntered;
        public bool CanSteal => ServiceOpen && _nodes[CurrentId].Role == Role.SpecialVendor && !_vendorClosed && _gateId != null;
        public int PartySize => _inputs.PartySize;
        public SecurityCheckpoint? Security => _security.TryGetValue(CurrentId, out var checkpoint) ? checkpoint : null;

        public bool CanEnterService
        {
            get
            {
                if (ServiceOpen || EncounterPending || ChallengeActive || Complete)
                    return false;
                Role role = _nodes[CurrentId].Role;
                if (role == Role.PremiumPub)
                    return PubAdmissions > 0;
                if (_gateId != null && role == Role.Tinkerer)
                    return !_usedTinkerers.Contains(CurrentId);
                return Roles.IsEconomy(role) && (role != Role.SpecialVendor || !_vendorClosed);
            }
        }

        public RewardView? Rewards(int player)
        {
            if (!InFinalPrep || !FullClearEarned || player < 1 || player > PartySize)
                return null;
            if (_claims.TryGetValue(player, out var chosen))
                return new RewardView(player, chosen, Array.Empty<string>());
            string[] pool = { "Agent Data File", "General Data File", "Weapon Data File", "Tower Weapon" };
            var draws = new SeededDraw(_inputs, "tower-reward-" + player, 0);
            int first = draws.Next(pool.Length);
            int second = (first + 1 + draws.Next(pool.Length - 1)) % pool.Length;
            return new RewardView(player, null, new[] { pool[first], pool[second] });
        }

        public IEnumerable<string> Bypassed()
        {
            if (_gateId != null)
                return Array.Empty<string>();
            var reachable = new HashSet<string>(StringComparer.Ordinal) { CurrentId };
            var pending = new Queue<string>();
            pending.Enqueue(CurrentId);
            while (pending.Count > 0)
                foreach (string target in _links[pending.Dequeue()])
                    if (reachable.Add(target))
                        pending.Enqueue(target);
            return _section.Nodes.Select(node => node.Id)
                .Where(id => !reachable.Contains(id) && !_visited.Contains(id));
        }

        public bool Apply(RunAction action, string? destination = null, int player = 1)
        {
            switch (action)
            {
                case RunAction.Move:
                    return destination != null && destination != _gateId && Move(destination);
                case RunAction.EnterFinalPrep:
                    return _gateId != null && Move(_gateId);
                case RunAction.Clear:
                    if (_vendorLockdown)
                    {
                        _vendorLockdown = false;
                        return true;
                    }
                    return Security == null && EncounterPending && !ServiceOpen && !ChallengeActive && _cleared.Add(CurrentId);
                case RunAction.CompleteSecurityTask:
                    return Security?.CompleteTask(destination) == true;
                case RunAction.EnterSecurityKey:
                    return Security?.EnterKey(destination) == true && _cleared.Add(CurrentId);
                case RunAction.EnterService:
                    if (!CanEnterService)
                        return false;
                    _openService = CurrentId;
                    if (_nodes[CurrentId].Role == Role.PremiumPub)
                        _pubUses++;
                    if (_gateId != null && _nodes[CurrentId].Role == Role.Tinkerer)
                        _usedTinkerers.Add(CurrentId);
                    return true;
                case RunAction.LeaveService:
                    if (!ServiceOpen)
                        return false;
                    if (_gateId != null && _nodes[CurrentId].Role == Role.SpecialVendor)
                        _vendorClosed = true;
                    _openService = null;
                    return true;
                case RunAction.Steal:
                    if (!CanSteal)
                        return false;
                    _openService = null;
                    _vendorClosed = _vendorLockdown = _pubRevoked = true;
                    return true;
                case RunAction.OpenPrepShop:
                case RunAction.OpenPrepTinkerer:
                    if (!InFinalPrep || ServiceOpen)
                        return false;
                    _openService = action == RunAction.OpenPrepShop ? "prep-shop" : "prep-tinkerer";
                    return true;
                case RunAction.ClaimReward:
                    var reward = Rewards(player);
                    if (ServiceOpen || destination == null || reward?.Offers.Contains(destination) != true)
                        return false;
                    _claims.Add(player, destination);
                    return true;
                case RunAction.EnterBoss:
                    if (!InFinalPrep || ServiceOpen)
                        return false;
                    _bossEntered = true;
                    return true;
                case RunAction.StartChallenge:
                    if (!ChallengeAvailable)
                        return false;
                    _closedOffers.Add(CurrentId);
                    ChallengeActive = true;
                    return true;
                case RunAction.FinishChallenge:
                case RunAction.AbandonChallenge:
                    if (!ChallengeActive)
                        return false;
                    ChallengeActive = false;
                    return true;
                default:
                    return false;
            }
        }

        private bool Move(string destination)
        {
            if (!LegalDestinations.Contains(destination))
                return false;
            if (ChallengeAvailable)
                _closedOffers.Add(CurrentId);
            CurrentId = destination;
            bool firstVisit = _visited.Add(destination);
            if (firstVisit && _nodes[destination].Role == Role.Security)
                _security.Add(destination, new SecurityCheckpoint(_inputs, _nodes[destination]));
            IsWave = firstVisit && _nodes[destination].Role == Role.Combat &&
                _wave.EnterCombat(_inputs.SectionId, destination);
            return true;
        }
    }
}
