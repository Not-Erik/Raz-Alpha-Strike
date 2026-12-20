using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyDraft
    {
        internal readonly struct RandomSettings
        {
            internal readonly int Target, Count, Skill;
            internal readonly IReadOnlyCollection<string> Classes;
            internal readonly int[] SizeWeights;
            internal readonly bool Pilots, Training;
            internal readonly ForcePurpose Purpose;
            internal readonly ForceExperience Experience;
            internal readonly ForceComposition Composition;

            internal RandomSettings(int target, int count, int skill, IReadOnlyCollection<string> classes, int[] sizeWeights,
                bool pilots, bool training, ForcePurpose purpose = ForcePurpose.Random,
                ForceExperience experience = ForceExperience.Random, ForceComposition composition = ForceComposition.Random)
            {
                (Target, Count, Skill, Classes, SizeWeights, Pilots, Training) = (target, count, skill, classes, sizeWeights, pilots, training);
                (Purpose, Experience, Composition) = (purpose, experience, composition);
            }
        }

        internal string Generate(RandomSettings settings, ArmySetupRules rules, Random random, out ArmySlot[] roster) =>
            Generate(settings, rules, random, out roster, out _);

        internal string Generate(RandomSettings settings, ArmySetupRules rules, Random random, out ArmySlot[] roster,
            out ForceRosterGenerator.Result forecast, MissionDefinition mission = null, Team team = Team.Allied)
        {
            roster = null;
            forecast = null;
            if (catalog == null) return "Load the local unit catalog first.";
            if (settings.Count is < 1 or > MaxUnits || settings.Skill is < -1 or > 7 || settings.Target <= 0)
                return "Enter a positive PV target, a valid unit count and a skill from 0 to 7 or leave skill blank.";
            if (mission?.Kind == MissionKind.IndividualDuel && settings.Count != 1) return "An individual duel needs one unit.";
            if (mission?.Kind == MissionKind.TeamDuel && settings.Count < 2) return "A team duel needs at least two units.";
            if (HistorySetupBlock() is string setup) return setup;
            if (RequiresPvBudget && !Budget.HasValue) return "Set the battle PV cap first.";
            if (CapacityRestriction == true && !CapacityLimit.HasValue) return "Set the weighted capacity first.";
            int limit = Budget.HasValue && !PvLimitWaived ? Math.Min(Budget.Value, settings.Target) : settings.Target;
            int capacity = CapacityLimit ?? MaxUnits * 2;
            int physicalLimit = (int)(MapOverride ?? ForceScaleDefinition.For(Scale)?.DefaultMap ?? MapSize.Large) * DeploymentRows;
            if (settings.Count > capacity || settings.Count > physicalLimit)
                return "The requested unit count exceeds the scale or selected map, even at minimum unit capacity.";
            if (settings.Classes == null || settings.Classes.Count == 0 || settings.SizeWeights == null || !settings.SizeWeights.Any(weight => weight > 0))
                return "Select a unit type and at least one nonzero size weight.";

            var pool = new List<ForceRosterGenerator.Entry>();
            foreach (var unit in catalog.Query(new UnitCatalogQuery
                {
                    Year = Historical ? Year : null, FactionId = FactionRestricted ? FactionId : null,
                    PlayableOnly = true, ApplyCutoff = Historical || FactionRestriction == null
                }))
            {
                if (!settings.Classes.Contains(unit.UnitClass) || unit.Size is not int size || size < 1 || unit.Pv is not > 0) continue;
                int weight = settings.SizeWeights[Math.Min(settings.SizeWeights.Length, size) - 1];
                if (weight > 0 && catalog.TryCreateDefinition(unit.Id, 4, out var profile, out _, applyCutoff: Historical || FactionRestriction == null))
                {
                    if (mission?.Attacker == team && mission.Kind is MissionKind.Pursuit or MissionKind.Retreat)
                    {
                        if (Math.Max(profile.GroundMove, profile.JumpMove) >= 16) weight *= 3;
                        if (mission.Kind == MissionKind.Retreat &&
                            profile.Profile.Sua.Any(tag => tag.Code is "PRB" or "LPRB" or "BH" or "WAT"))
                            weight *= 2;
                    }
                    pool.Add(new ForceRosterGenerator.Entry(profile, weight));
                }
            }
            if (pool.Count == 0) return "No eligible units match this faction, year, implementation limits and unit filters.";
            if (Commands.Count > 0 && !(settings.Skill >= 0 ? AllowsSkill(settings.Skill) : AllowsSkill(3) || AllowsSkill(4) || AllowsSkill(5)))
                return "The selected count and skill cannot support the force’s existing command abilities.";
            var asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>("ForceCohesion");
            var weights = asset == null ? null : UnityEngine.JsonUtility.FromJson<ForceCohesionWeights>(asset.text);
            forecast = ForceRosterGenerator.Generate(pool, settings.Count, capacity, limit, settings.Skill < 0 ? null : settings.Skill,
                settings.Purpose, settings.Experience, settings.Composition, Doctrine(), random, weights, AllowsSkill);
            if (forecast == null)
                return "No eligible roster fits the requested composition, count, weighted capacity, skill and PV. Adjust a constraint and try again.";
            if (mission != null)
            {
                var selected = forecast.Units.Select(item => item.Definition).ToArray();
                string error = MissionBoard.ValidateMissionRole(mission, team, selected, forecast.Skill);
                if (error != null)
                {
                    var compatible = pool.Where(item => mission.Kind == MissionKind.Pursuit && team == mission.Defender
                        ? Math.Max(item.Definition.GroundMove, item.Definition.JumpMove) <= 16 : item.Definition.Profile.IsMech).ToArray();
                    forecast = ForceRosterGenerator.Generate(compatible, settings.Count, capacity, limit, settings.Skill < 0 ? null : settings.Skill,
                        settings.Purpose, settings.Experience, settings.Composition, Doctrine(), random, weights, AllowsSkill);
                    if (forecast == null) return error;
                }
            }
            var ids = forecast.Units.Select(item => item.Definition.Id).ToArray();
            int selectedSkill = forecast.Skill;
            bool AllowsSkill(int skill) => Commands.Count == 0 || rules.Commands &&
                Commands.Count <= BattleTurn.CommandSlots(skill * settings.Count, settings.Count,
                    Commands.Count == 1 ? Commands.First() : null);
            var result = new ArmySlot[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (Prepare(id, selectedSkill, Array.Empty<AbilityTag>(), out var definition) is string blocked) return blocked;
                var abilities = settings.Training && rules.Pilots
                    ? PilotRandomizer.Training(random, selectedSkill, tags =>
                        !tags.Any(tag => tag.Code == "Tactical Genius") && Project(id, selectedSkill, tags,
                            SpecialMunitions.None, ArtilleryAmmo.Standard, out _) == null)
                    : Array.Empty<AbilityTag>();
                if (abilities.Length > 0) Project(id, selectedSkill, abilities, SpecialMunitions.None, ArtilleryAmmo.Standard, out definition);
                var pilot = PilotRandomizer.NewPilot(random, OriginTag(FactionId), OriginLabel(FactionId), Year,
                    selectedSkill, abilities, settings.Pilots);
                result[i] = new ArmySlot(definition, pilot)
                    { Officer = i == 0 && Commands.Count > 0 ? ArmyOfficer.Commander : ArmyOfficer.None };
            }
            roster = result;
            return null;
        }

        internal bool ApplyGeneratedRoster(IReadOnlyList<ArmySlot> roster)
        {
            if (roster == null || roster.Count is < 1 or > MaxUnits ||
                roster.Any(slot => EntryBlock(slot) != null) ||
                CapacityLimit is int capacity && roster.Sum(slot => slot.Capacity) > capacity ||
                roster.Count > (int)(MapOverride ?? ForceScaleDefinition.For(Scale)?.DefaultMap ?? MapSize.Large) * DeploymentRows ||
                Budget.HasValue && !PvLimitWaived && roster.Sum(slot => slot.Pv.GetValueOrDefault()) > Budget)
                return false;
            RestoreRoster(roster);
            return true;
        }

        private ForceDoctrine Doctrine()
        {
            string faction = OriginLabel(FactionId) ?? "";
            if (Contains("Hell’s Horses") || Contains("Hell's Horses") || Contains("Capellan")) return ForceDoctrine.CombinedArms;
            if (Contains("Jade Falcon") || Contains("Draconis")) return ForceDoctrine.MechLed;
            if (Contains("Raven")) return ForceDoctrine.Mobile;
            if (Contains("Lyran")) return ForceDoctrine.Defensive;
            return ForceDoctrine.Flexible;

            bool Contains(string name) => faction.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal void RestoreRoster(IReadOnlyList<ArmySlot> roster)
        {
            slots.Clear();
            slots.AddRange(roster);
            foreach (var slot in slots)
                if (slot.GroupId.HasValue && !groups.Exists(group => group.Id == slot.GroupId)) slot.GroupId = null;
        }
    }
}
