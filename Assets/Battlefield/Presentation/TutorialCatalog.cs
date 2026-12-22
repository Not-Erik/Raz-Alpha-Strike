using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal enum TutorialGoal
    {
        Read, Camera, Select, Inspect, UnitDetails, Ground, Jump, Sprint, Target, Weapon, Melee, Round,
        Log, Objectives, BspPurchase, BspReady, Overheat, Charge, Dfa, ArmyScale, ArmyAdd, ArmyPilot
    }

    [Serializable]
    internal sealed class TutorialStep
    {
        public string instruction, hint, goal, focus, fixture, diagram;
        internal TutorialGoal Goal => Enum.Parse<TutorialGoal>(goal ?? "Read");
    }

    [Serializable]
    internal sealed class TutorialLesson
    {
        public string id, category, title;
        public string[] covers;
        public TutorialStep[] steps;
    }

    internal static class TutorialCatalog
    {
        [Serializable] private sealed class Data { public TutorialLesson[] lessons; }

        internal static readonly string[] Categories =
        {
            "Getting Started", "Basic Combat", "Advanced Combat", "Terrain and Environment", "Army Builder",
            "Missions", "Campaign: Getting Started", "Campaign: Management", "Strategic Warfare", "Editors and Customization"
        };

        internal static TutorialLesson[] Load()
        {
            var sources = Resources.LoadAll<TextAsset>("Tutorials");
            var lessons = sources.OrderBy(file => file.name, StringComparer.Ordinal)
                .SelectMany(file => JsonUtility.FromJson<Data>(file.text)?.lessons ??
                    throw new InvalidDataException("Invalid tutorial catalog " + file.name));
            var result = lessons.Concat(MissionTemplates.All.Select(Mission)).ToArray();
            Validate(result);
            return result;
        }

        internal static void Validate(TutorialLesson[] lessons)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var lesson in lessons)
            {
                if (string.IsNullOrWhiteSpace(lesson.id) || !ids.Add(lesson.id) || !Categories.Contains(lesson.category) ||
                    string.IsNullOrWhiteSpace(lesson.title) || lesson.steps == null || lesson.steps.Length is < 1 or > 30 ||
                    lesson.covers == null || lesson.covers.Length == 0)
                    throw new InvalidDataException("Invalid tutorial lesson " + lesson.id);
                foreach (var step in lesson.steps)
                {
                    if (string.IsNullOrWhiteSpace(step.instruction) ||
                        !Enum.TryParse(step.goal ?? "Read", out TutorialGoal goal) || !Enum.IsDefined(typeof(TutorialGoal), goal) ||
                        goal != TutorialGoal.Read && string.IsNullOrWhiteSpace(step.fixture) ||
                        step.fixture != null && !ValidFixture(step.fixture))
                        throw new InvalidDataException("Invalid tutorial step in " + lesson.id);
                }
            }
        }

        private static bool ValidFixture(string fixture) => fixture is "move" or "combat" or "heat" or "melee" or "bsp" or "bsp-ready"
            or "approach" or "mar" or "dual"
            or "army" or "army-pilot" ||
            fixture.StartsWith("mission:", StringComparison.Ordinal) &&
            MissionTemplates.All.Any(kind => fixture == "mission:" + kind);

        private static TutorialLesson Mission(MissionKind kind)
        {
            var mission = MissionTemplates.Create(kind, Team.Allied, ForceScale.Scale1);
            var allied = mission.Objectives.FirstOrDefault(rule => rule.Side == Team.Allied && !rule.Hidden);
            var opponent = mission.Objectives.FirstOrDefault(rule => rule.Side == Team.Enemy && !rule.Hidden);
            string priority = allied == null ? "Find the visible Allied priorities in Objectives." :
                $"Allied priority: {allied.Name}. It is worth {allied.Vp} VP" +
                (allied.Deadline > 0 ? $" by turn {allied.Deadline}." : ".");
            string response = opponent == null ? "" : $" One Red objective is {opponent.Name}.";
            var deployment = mission.Deployment(Team.Allied, 0, kind == MissionKind.IndividualDuel ? 1 : 3);
            string briefing = deployment.Turn > 1
                ? $"An Allied group enters on turn {deployment.Turn}. Check the deployment schedule."
                : "Confirm which Allied units are present at the start.";
            return new TutorialLesson
            {
                id = "mission-" + kind, category = "Missions", title = mission.Title,
                covers = new[] { "Mission template " + mission.Title, "Deployment", "Turn limit", "Visible objectives and scoring" },
                steps = new[]
                {
                    new TutorialStep
                    {
                        fixture = "mission:" + kind, goal = "Objectives", focus = "ui:Objective summary",
                        instruction = $"This Scale 1 fixture runs for {mission.TurnLimit} turns. Allied starts as the attacker. {briefing} Open Objectives to continue.",
                        hint = "The Objectives button sits beside the battlefield menu."
                    },
                    new TutorialStep
                    {
                        instruction = mission.Duel ? "This duel uses elimination. Use the roster and deployment layout to locate the opponent." :
                            priority + response + " Complete an objective and lead on VP to win. Equal VP is a draw.",
                        diagram = "Deployment|Objective progress|Victory points"
                    }
                }
            };
        }
    }

    [Serializable]
    internal sealed class TutorialProgress
    {
        public int version = 1;
        public string lesson;
        public int step, evidence;
        public List<string> completed = new();

        internal void Begin(TutorialLesson next)
        {
            if (lesson == next.id && step >= 0 && step < next.steps.Length) return;
            lesson = next.id;
            step = evidence = 0;
        }

        internal bool Advance(TutorialLesson active, bool performed)
        {
            if (performed) evidence |= 1 << step;
            if (++step < active.steps.Length) return false;
            if (evidence == (1 << active.steps.Length) - 1 && !completed.Contains(active.id)) completed.Add(active.id);
            lesson = null;
            step = evidence = 0;
            return true;
        }
    }

    internal sealed class TutorialStore
    {
        private readonly string path;
        internal TutorialStore(string directory) => path = Path.Combine(directory, "Lessons-v1.json");
        internal string PracticeDirectory => Path.Combine(Path.GetDirectoryName(path), "Practice");

        internal TutorialProgress Load()
        {
            if (!File.Exists(path)) return new TutorialProgress();
            if (new FileInfo(path).Length > 128 * 1024) throw new InvalidDataException("Tutorial progress is too large.");
            var progress = JsonUtility.FromJson<TutorialProgress>(File.ReadAllText(path));
            if (progress == null || progress.version != 1 || progress.step is < 0 or > 29 || progress.completed == null)
                throw new InvalidDataException("Tutorial progress uses an unsupported format.");
            return progress;
        }

        internal void Save(TutorialProgress progress)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ArmyLibrary.WriteAtomic(path, Encoding.UTF8.GetBytes(JsonUtility.ToJson(progress, true)), File.Exists(path));
        }
    }
}
