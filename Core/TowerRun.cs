using System;
using System.Collections.Generic;

namespace DirectiveZero.Tower
{
    public sealed class WaveTracker
    {
        private readonly SeededDraw _draw;
        private readonly List<string> _trace = new List<string>();

        public WaveTracker(GenerationInputs initial) => _draw = new SeededDraw(initial, "wave", 0);

        public int Chance { get; private set; } = 10;
        public IReadOnlyList<string> Trace => _trace.AsReadOnly();

        internal bool EnterCombat(string sectionId, string nodeId)
        {
            int roll = _draw.Next(100);
            bool wave = roll < Chance;
            _trace.Add($"{sectionId}/{nodeId}: {Chance}% · roll {roll}");
            Chance = wave ? 10 : Math.Min(30, Chance + 5);
            return wave;
        }
    }

    public sealed class TowerSection
    {
        internal TowerSection(GenerationInputs inputs, GenerationResult generation, WaveTracker wave)
        {
            Inputs = inputs;
            Generation = generation;
            var section = generation.Section;
            Traversal = section == null ? null : new Traversal(section, inputs, wave);
        }

        public GenerationInputs Inputs { get; }
        public GenerationResult Generation { get; }
        public Traversal? Traversal { get; }
    }

    public sealed class TowerRun
    {
        private readonly Func<GenerationInputs, GenerationResult> _generate;
        private readonly WaveTracker _wave;
        private readonly List<TowerSection> _sections = new List<TowerSection>();

        public TowerRun(GenerationInputs initial, Func<GenerationInputs, GenerationResult> generate)
        {
            _generate = generate;
            _wave = new WaveTracker(initial);
            _sections.Add(new TowerSection(initial, _generate(initial), _wave));
        }

        public TowerSection Current => _sections[_sections.Count - 1];
        public IReadOnlyList<TowerSection> Sections => _sections.AsReadOnly();
        public GenerationResult? RejectedTransition { get; private set; }

        public string? NextSection => Current.Inputs.SectionId switch
        {
            "brother-1" => "buffer-1",
            "buffer-1" => "brother-2",
            "brother-2" => "buffer-2",
            "buffer-2" => "brother-3",
            "brother-3" => "mee-maw",
            _ => null
        };

        public bool Apply(RunAction action, string? destination = null, int player = 1)
        {
            if (action != RunAction.ContinueSection)
                return Current.Traversal?.Apply(action, destination, player) ?? false;

            string? next = NextSection;
            if (Current.Traversal?.Complete != true || next == null)
                return false;

            var old = Current.Inputs;
            var profile = next == "mee-maw" ? SectionProfile.MeeMaw :
                next.StartsWith("buffer-", StringComparison.Ordinal) ? SectionProfile.Buffer : SectionProfile.Brother;
            var inputs = new GenerationInputs(old.Seed, old.PartySize, next, old.AttemptLimit, old.StrikeCutoff, profile);
            var generation = _generate(inputs);
            if (generation.Section == null)
            {
                RejectedTransition = generation;
                return false;
            }
            RejectedTransition = null;
            _sections.Add(new TowerSection(inputs, generation, _wave));
            return true;
        }
    }
}
