using System;
using System.Collections.Generic;
using System.Globalization;

namespace DirectiveZero.Tower
{
    public enum SecurityGame { CodeParsing, Antivirus, Timing, TerminalRelay, FileSkimmer, CommandEntry }

    public sealed class SecurityTask
    {
        internal SecurityTask(string id, SecurityGame game, string section, int seed, bool hard)
        {
            Id = id;
            Game = game;
            Section = section;
            Seed = seed;
            Hard = hard;
        }

        public string Id { get; }
        public SecurityGame Game { get; }
        public string Section { get; }
        public int Seed { get; }
        public bool Hard { get; }
    }

    public sealed class SecurityCheckpoint
    {
        public const int DefaultQuota = 15;
        public const int BatchSize = 3;

        private readonly SecurityTask[] _tasks;
        private readonly string _key;

        internal SecurityCheckpoint(GenerationInputs inputs, Node node)
        {
            var draw = new SeededDraw(inputs, "security-checkpoint:" + node.Id, 0);
            var games = (SecurityGame[])Enum.GetValues(typeof(SecurityGame));
            _tasks = new SecurityTask[node.SecurityQuota ?? DefaultQuota];
            string section = inputs.SectionId switch
            {
                "brother-2" => "sophos",
                "buffer-2" => "sophos",
                "brother-3" => "dolomedes",
                "mee-maw" => "mee-maw",
                _ => "krateros"
            };

            // One randomly seeded family per batch. Every bout in that batch
            // uses the same game and difficulty but has a new puzzle seed.
            var pool = (SecurityGame[])Enum.GetValues(typeof(SecurityGame));
            SecurityGame? lastFamily = null;
            int batchCount = (_tasks.Length + BatchSize - 1) / BatchSize;
            for (int batch = 0; batch < batchCount; batch++)
            {
                int slot = batch % pool.Length;
                if (slot == 0)
                {
                    for (int i = pool.Length - 1; i > 0; i--)
                    {
                        int other = draw.Next(i + 1);
                        (pool[i], pool[other]) = (pool[other], pool[i]);
                    }
                    if (lastFamily.HasValue && pool[0] == lastFamily.Value)
                        (pool[0], pool[1]) = (pool[1], pool[0]);
                }

                var family = pool[slot];
                // Introduce two Standard sets before later harder variants.
                bool hard = batch >= 2 && (batch == batchCount - 1 || draw.Next(3) == 0);
                var seeds = new HashSet<int>();
                for (int bout = 0; bout < BatchSize; bout++)
                {
                    int index = batch * BatchSize + bout;
                    if (index >= _tasks.Length)
                        break; // An authored quota may end in a short final set.
                    int seed;
                    do { seed = draw.Next(int.MaxValue); } while (!seeds.Add(seed));
                    string id = FormattableString.Invariant($"{inputs.Seed}/{inputs.SectionId}/{node.Id}/{index + 1}");
                    _tasks[index] = new SecurityTask(id, family, section, seed, hard);
                }
                lastFamily = family;
            }
            _key = draw.Next(10000).ToString("D4", CultureInfo.InvariantCulture);
        }

        public int Quota => _tasks.Length;
        public int Completed { get; private set; }
        public SecurityTask? ActiveTask => Completed < Quota ? _tasks[Completed] : null;
        public string? Key => Completed == Quota && !Unlocked ? _key : null;
        public bool Unlocked { get; private set; }

        internal bool CompleteTask(string? taskId)
        {
            var active = ActiveTask;
            if (active == null || !string.Equals(active.Id, taskId, StringComparison.Ordinal))
                return false;
            Completed++;
            return true;
        }

        internal bool EnterKey(string? key)
        {
            if (Key == null || !string.Equals(Key, key?.Trim(), StringComparison.Ordinal))
                return false;
            Unlocked = true;
            return true;
        }
    }
}
