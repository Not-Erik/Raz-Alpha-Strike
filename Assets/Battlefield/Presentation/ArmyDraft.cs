using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal enum ArmyOrganization { Ungrouped, Lance, MechStar, LevelII, Custom }
    internal enum ArmyOfficer { None, Commander, Deputy }

    internal readonly struct ArmySetupRules
    {
        internal readonly bool Pilots, Commands, Support, Mines, Ammunition;

        internal ArmySetupRules(bool pilots, bool commands, bool support, bool mines, bool ammunition = true) =>
            (Pilots, Commands, Support, Mines, Ammunition) = (pilots, commands, support, mines, ammunition);
    }

    internal sealed class ArmySlot
    {
        internal Guid Id { get; }
        internal string VariantId { get; private set; }
        internal string DisplayName { get; private set; }
        internal UnitDefinition Definition { get; private set; }
        internal string ProjectionBlock { get; private set; }
        internal ArmyOfficer Officer { get; set; }
        internal Guid? GroupId { get; set; }
        internal string ModelAsset { get; set; }
        internal string PaintScheme { get; set; }
        internal string PaintAsset { get; set; }
        internal string DisplayAsset => MechGameplayVisuals.RosterAsset(Definition, ModelAsset, PaintAsset, PaintScheme);
        internal int Capacity => ForceScaleDefinition.UnitCapacity(Definition?.Profile);
        internal BattlePilot Pilot { get; set; }
        internal SpecialMunitions Munitions { get; private set; }
        internal ArtilleryAmmo Artillery { get; private set; }
        internal int Skill => Pilot?.Skill ?? Definition?.Profile.Skill ?? 4;
        internal long? Pv => Definition == null ? null : CombatPointValue.Adjust(Definition.Profile.Pv, Skill);
        internal IReadOnlyList<AbilityTag> Training => Pilot?.Abilities ?? Array.Empty<AbilityTag>();

        internal ArmySlot(UnitDefinition definition, BattlePilot pilot = null)
            : this(Guid.NewGuid(), definition.Id, definition.DisplayName,
                pilot ?? new BattlePilot(Guid.NewGuid(), "", "", definition.Profile.Skill, definition.Profile.Spa,
                    PilotRandomizer.Portrait(PilotRandomizer.CreateRandom())))
        {
            Update(definition, definition.Munitions, definition.ArtilleryAmmunition);
        }

        internal ArmySlot(Guid id, string variantId, string displayName, BattlePilot pilot)
        {
            Id = id;
            VariantId = variantId;
            DisplayName = displayName;
            Pilot = pilot;
        }

        internal ArmySlot ForHistory() => (ArmySlot)MemberwiseClone();

        internal void Update(UnitDefinition definition, SpecialMunitions munitions, ArtilleryAmmo artillery, string blocked = null)
        {
            Definition = definition;
            if (definition != null)
            {
                VariantId = definition.Id;
                DisplayName = definition.DisplayName;
            }
            Munitions = munitions;
            Artillery = artillery;
            ProjectionBlock = blocked;
        }
    }

    internal sealed partial class ArmyDraft
    {
        internal const int DeploymentRows = BattleDeployment.DeploymentRows;
        internal const int MaxUnits = 48 * DeploymentRows;
        private readonly LocalUnitDatabase catalog;
        private readonly List<ArmySlot> slots = new();
        private readonly int[] support = new int[SupportRules.Count];
        private readonly HashSet<CommandAbility> commands = new();

        internal IReadOnlyList<ArmySlot> Slots { get; }
        internal IReadOnlyList<int> Support { get; }
        internal IReadOnlyCollection<CommandAbility> Commands => commands;
        internal ForceScale Scale { get; set; }
        internal MapSize? MapOverride { get; set; }
        internal int? CustomCapacity { get; set; }
        internal int? SandboxPvOverride { get; set; }
        internal int? SandboxCapacityOverride { get; set; }
        internal bool? FactionRestriction { get; set; }
        internal bool? PvRestriction { get; set; }
        internal bool? CapacityRestriction { get; set; }
        internal bool FactionRestricted => FactionRestriction ?? Historical;
        internal bool RequiresPvBudget => PvRestriction ?? Historical;
        internal int? CapacityLimit => CapacityRestriction == false ? null : ForceScaleDefinition.For(Scale)?.CapacityHalfUnits ?? CustomCapacity;
        internal int UsedCapacity => slots.Sum(slot => slot.Capacity);
        internal int? CustomBudget { get; set; } = 200;
        internal int? Budget { get => ForceScaleDefinition.For(Scale)?.TrackPv ?? CustomBudget; set => CustomBudget = value; }
        internal bool AllowSandboxPvOverage { get; set; }
        internal bool PvLimitWaived => PvRestriction.HasValue ? !PvRestriction.Value :
            Scale == ForceScale.Custom && !Historical && AllowSandboxPvOverage;
        internal long PvOverage => Budget is int budget ? Math.Max(0, TotalPv - budget) : 0;
        internal int Year { get; set; } = 3061;
        internal string FactionId { get; set; }
        internal string CampaignAllegiance { get; set; }
        private BattlePilot GeneratePilot(Random random, int skill = 4, AbilityTag[] abilities = null, bool identity = true)
        {
            string faction = CampaignAllegiance ?? FactionId;
            string birthplace = OriginTag(faction);
            if (CampaignAllegiance == LocalUnitDatabase.MercenaryFactionKey)
            {
                var origins = CampaignCreation.PoliticalFactions(catalog, Year).ToArray();
                birthplace = origins.Length == 0 ? null : origins[random.Next(origins.Length)];
            }
            return PilotRandomizer.NewPilot(random, birthplace, OriginLabel(faction), Year, skill, abilities, identity);
        }
        internal string OriginLabel(string tag) => catalog?.NativeFactionLabel(tag) ??
            SupplementalDatabase.DisplayName(DatabaseOverrides.Kind.Factions, tag, tag == "mul:34" ? "Mercenary" : tag);

        internal IEnumerable<(string Key, string Label)> BirthplaceOptions =>
            (catalog?.BrowserFactions ?? Enumerable.Empty<(string, string)>()).Concat(SupplementalDatabase.CustomFactions());

        internal string OriginTag(string label)
        {
            string value = PortraitCollection.CanonicalBirthplace(label?.Trim() ?? "");
            if (value.Length == 0) return value;
            if (catalog?.HasNativeFaction(value) == true) return $"mul:{int.Parse(value.AsSpan(4))}";
            return BirthplaceOptions.FirstOrDefault(faction => string.Equals(faction.Key, value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(faction.Label, value, StringComparison.OrdinalIgnoreCase)).Key;
        }
        internal bool Historical { get; set; } = true;
        internal bool ScaleSupportEnabled { get; set; } = true;
        internal int CustomSupportBudget { get; set; }
        internal int SupportBudget
        {
            get => ForceScaleDefinition.For(Scale) is { } scale
                ? ScaleSupportEnabled ? scale.AvailableBsp(TotalPv) : 0 : CustomSupportBudget;
            set => CustomSupportBudget = value;
        }
        internal ArmyOrganization Organization { get; set; }
        internal long TotalPv => slots.Sum(slot => slot.Pv.GetValueOrDefault());
        internal bool HasUnpricedUnits => slots.Any(slot => !slot.Pv.HasValue);
        internal decimal SpentBsp
        {
            get
            {
                decimal total = 0;
                for (int i = 0; i < support.Length; i++) total += support[i] * SupportRules.Profile((BattlefieldSupport)i).Cost;
                return total;
            }
        }

        internal int CommandLimit => BattleTurn.CommandSlots(slots.Sum(slot => slot.Skill), slots.Count,
            commands.Count == 1 ? commands.First() : null);

        internal ArmyDraft(LocalUnitDatabase catalog)
        {
            this.catalog = catalog;
            Slots = slots.AsReadOnly();
            Support = Array.AsReadOnly(support);
        }

        internal string SelectionBlock(string id)
        {
            if (catalog == null) return "Load the private schema v3 catalog.";
            if (id == LocalUnitDatabase.GenericInfantryId) return "Generic infantry needs a verified base PV.";
            var eligibility = catalog.GetEligibility(id, applyCutoff: Historical);
            if (!eligibility.CanDeploy) return eligibility.Block;
            if (!Historical && !FactionRestricted) return null;
            if (HistorySetupBlock() is string setup) return setup;
            var evidence = catalog.GetHistoricalAvailability(id, Historical ? Year : null,
                factionId: FactionRestricted ? FactionId : null);
            return evidence == HistoricalAvailability.ListedInEra ? null : "Historical availability: " + evidence + ".";
        }

        internal string HistorySetupBlock()
        {
            if (Historical && catalog?.EraForYear(Year) == null) return "Set a year covered by the MUL calendar.";
            if (!FactionRestricted || catalog == null) return null;
            if (Historical) return catalog.FactionSetupBlock(Year, FactionId);
            return catalog.BrowserFactions.Any(faction => faction.Key == FactionId) ? null : "Choose a documented faction.";
        }

        internal string TryAdd(string id, out ArmySlot slot) => TryInsert(id, slots.Count, out slot);

        internal string InsertBlock(string id) => slots.Count >= MaxUnits ? "Deployment capacity reached." : SelectionBlock(id);

        internal string TryInsert(string id, int at, out ArmySlot slot)
        {
            slot = null;
            if (InsertBlock(id) is string blocked) return blocked;
            string error = Prepare(id, 4, Array.Empty<AbilityTag>(), out var definition);
            if (error != null) return error;
            slot = new ArmySlot(definition, GeneratePilot(PilotRandomizer.CreateRandom()));
            slots.Insert(Math.Clamp(at, 0, slots.Count), slot);
            return null;
        }

        internal string TransferBlock(ArmySlot slot)
        {
            if (InsertBlock(slot.VariantId) is string blocked) return blocked;
            if (slot.ProjectionBlock != null) return slot.ProjectionBlock;
            if (slots.Any(other => other.Id == slot.Id || other.Pilot.Id == slot.Pilot.Id))
                return "This force already has the same unit or pilot ID.";
            if (slot.Officer == ArmyOfficer.Commander && slots.Any(other => other.Officer == ArmyOfficer.Commander))
                return "The receiving force already has a commander.";
            if (slot.Officer != ArmyOfficer.None &&
                slots.Count(other => other.Officer != ArmyOfficer.None) >= BattleTurn.OfficerSlots(slots.Count + 1))
                return "The receiving force has no officer slot available.";
            return null;
        }

        internal string TransferTo(ArmyDraft target, ArmySlot slot, int at)
        {
            int source = slots.IndexOf(slot);
            if (source < 0) return "Select a roster entry.";
            if (ReferenceEquals(target, this))
            {
                slots.RemoveAt(source);
                slots.Insert(Math.Clamp(at - (source < at ? 1 : 0), 0, slots.Count), slot);
                return null;
            }
            if (target.TransferBlock(slot) is string blocked) return blocked;
            string error = target.Prepare(slot.VariantId, slot.Skill, slot.Training.ToArray(), out var definition, slot.Munitions, slot.Artillery);
            if (error != null) return error;
            slots.RemoveAt(source);
            slot.GroupId = null;
            if (!ReferenceEquals(catalog, target.catalog))
                slot.Update(definition, slot.Munitions, slot.Artillery);
            target.slots.Insert(Math.Clamp(at, 0, target.slots.Count), slot);
            return null;
        }

        internal bool Restore(ArmySlot slot, int index)
        {
            if (slots.Count >= MaxUnits || slots.Any(other => other.Id == slot.Id || other.Pilot.Id == slot.Pilot.Id)) return false;
            if (slot.GroupId.HasValue && !groups.Exists(group => group.Id == slot.GroupId)) slot.GroupId = null;
            slots.Insert(Math.Clamp(index, 0, slots.Count), slot);
            return true;
        }

        internal string TryDuplicate(ArmySlot source, out ArmySlot slot)
        {
            slot = null;
            if (!slots.Contains(source)) return "Select a roster entry.";
            if (slots.Count >= MaxUnits) return "Deployment capacity reached.";
            string error = EntryBlock(source);
            if (error != null) return error;
            var pilot = new BattlePilot(Guid.NewGuid(), source.Pilot.Name,
                source.Pilot.Callsign, source.Skill, source.Training, source.Pilot.Portrait, source.Pilot.OriginFaction, source.Pilot.CultureId);
            slot = new ArmySlot(Guid.NewGuid(), source.VariantId, source.DisplayName, pilot) { GroupId = source.GroupId, ModelAsset = source.ModelAsset,
                PaintScheme = source.PaintScheme, PaintAsset = source.PaintAsset };
            slot.Update(source.Definition, source.Munitions, source.Artillery, source.ProjectionBlock);
            slots.Insert(slots.IndexOf(source) + 1, slot);
            return null;
        }

        internal string TryReplace(ArmySlot slot, string id) =>
            slots.Contains(slot) ? Change(slot, id, slot.Skill, slot.Training.ToArray()) : "Select a roster entry.";

        internal string TrySetSkill(ArmySlot slot, int skill) =>
            slots.Contains(slot) ? Change(slot, slot.VariantId, skill, slot.Training.ToArray()) : "Select a roster entry.";

        internal string ToggleSpa(ArmySlot slot, string name)
        {
            if (!slots.Contains(slot)) return "Select a roster entry.";
            var training = slot.Training.ToList();
            int existing = training.FindIndex(ability => ability.Code == name);
            if (existing >= 0) training.RemoveAt(existing);
            else training.Add(PilotRules.Tag(name));
            return Change(slot, slot.VariantId, slot.Skill, training.ToArray());
        }

        private string Change(ArmySlot slot, string id, int skill, AbilityTag[] abilities)
        {
            string error = Prepare(id, skill, abilities, out var definition, slot.Munitions, slot.Artillery);
            if (error == null)
            {
                slot.Update(definition, slot.Munitions, slot.Artillery);
                slot.Pilot = new BattlePilot(slot.Pilot.Id, slot.Pilot.Name, slot.Pilot.Callsign, skill, abilities, slot.Pilot.Portrait,
                    slot.Pilot.OriginFaction, slot.Pilot.CultureId);
            }
            return error;
        }

        internal string ApplyPilot(ArmySlot slot, BattlePilot pilot, ArmyOfficer officer,
            CommandAbility[] selectedCommands, ArmySetupRules rules)
        {
            string error = ValidatePilot(slot, pilot, officer, selectedCommands, rules, out var definition);
            if (error != null) return error;
            slot.Update(definition, slot.Munitions, slot.Artillery, definition == null ? slot.ProjectionBlock : null);
            slot.Pilot = pilot;
            SetOfficer(slot, officer);
            if (selectedCommands != null)
            {
                commands.Clear();
                commands.UnionWith(selectedCommands);
            }
            return null;
        }

        internal string ValidatePilot(ArmySlot slot, BattlePilot pilot, ArmyOfficer officer,
            CommandAbility[] selectedCommands, ArmySetupRules rules, out UnitDefinition definition)
        {
            definition = null;
            if (!slots.Contains(slot) || pilot == null || pilot.Id != slot.Pilot.Id) return "Select a pilot assignment.";
            var ears = PortraitCatalog.FindChoice(pilot.Portrait, PortraitCollection.AnimalEars);
            if (PortraitCollection.AnimalEarsIssue(ears.VariantId, pilot.FactionBorn) is { } portraitIssue) return portraitIssue;
            if (!rules.Pilots && pilot.Abilities.Count != 0) return "Special Pilot Abilities are disabled.";
            if (!Enum.IsDefined(typeof(ArmyOfficer), officer)) return "Select a valid officer role.";

            bool available = slot.Definition != null;
            if (!available && pilot.Abilities.Any(tag => !slot.Training.Any(saved => saved.Code == tag.Code)))
                return "New SPAs require an available unit profile.";
            if (available)
            {
                string error = Prepare(slot.VariantId, pilot.Skill, pilot.Abilities.ToArray(),
                    out definition, slot.Munitions, slot.Artillery);
                if (error != null) return error;
            }
            if (officer != ArmyOfficer.Commander &&
                pilot.Abilities.Any(tag => tag.Code == "Tactical Genius"))
                return "Tactical Genius requires the force commander.";
            if (officer == ArmyOfficer.Commander && slots.Any(other => other != slot &&
                other.Officer == ArmyOfficer.Commander && HasTacticalGenius(other)))
                return "Remove Tactical Genius from the current commander before reassigning command.";
            int officers = slots.Count(other => other != slot && other.Officer != ArmyOfficer.None &&
                !(officer == ArmyOfficer.Commander && other.Officer == ArmyOfficer.Commander));
            if (officer != ArmyOfficer.None && officers >= BattleTurn.OfficerSlots(slots.Count))
                return "Too many key officers for this force.";
            if (selectedCommands != null)
            {
                if (officer != ArmyOfficer.Commander) return "Select command abilities on the commander.";
                if (!rules.Commands && selectedCommands.Length != 0) return "Special Command Abilities are disabled.";
                int totalSkill = slots.Sum(other => other.Skill) - slot.Skill + pilot.Skill;
                int limit = BattleTurn.CommandSlots(totalSkill, slots.Count,
                    selectedCommands.Length == 1 ? selectedCommands[0] : null);
                if (selectedCommands.Length > limit || selectedCommands.Distinct().Count() != selectedCommands.Length ||
                    selectedCommands.Any(ability => !Enum.IsDefined(typeof(CommandAbility), ability) ||
                        ability == CommandAbility.RegionalSpecialization))
                    return $"Select up to {limit} compatible command abilities for this force.";
            }

            return null;
        }

        private string Prepare(string id, int skill, AbilityTag[] abilities, out UnitDefinition definition,
            SpecialMunitions munitions = SpecialMunitions.None, ArtilleryAmmo artillery = ArtilleryAmmo.Standard)
        {
            definition = null;
            string error = SelectionBlock(id);
            return error ?? Project(id, skill, abilities, munitions, artillery, out definition);
        }

        private string Project(string id, int skill, AbilityTag[] abilities, SpecialMunitions munitions,
            ArtilleryAmmo artillery, out UnitDefinition definition)
        {
            definition = null;
            if (skill is < 0 or > 7) return "Skill must be between 0 and 7.";
            if (catalog == null) return "Load the private schema v3 catalog.";
            if (id == LocalUnitDatabase.GenericInfantryId) return "Generic infantry needs a verified base PV.";
            if (!catalog.TryCreateDefinition(id, skill, out definition, out var error, applyCutoff: false, spa: abilities,
                munitions: munitions, artillery: artillery)) return error;
            var profile = definition.Profile;
            if (profile.Pv < 1)
            {
                definition = null;
                return "A positive printed PV is required.";
            }
            var training = profile.PilotTraining;
            if (training.ActiveAbilities.HasFlag(PilotAbility.JumpingJack) && definition.JumpMove == 0)
                return "Jumping Jack requires jump movement.";
            return training.Restriction ?? LoadoutBlock(definition, munitions, artillery);
        }

        internal string EntryBlock(ArmySlot slot) => SelectionBlock(slot.VariantId) ?? slot.ProjectionBlock;

        internal string SetLoadout(ArmySlot slot, SpecialMunitions munitions, ArtilleryAmmo artillery, ArmySetupRules rules)
        {
            if (!slots.Contains(slot)) return "Select a roster entry.";
            if (!rules.Ammunition && (munitions != SpecialMunitions.None || artillery != ArtilleryAmmo.Standard))
                return "Alternate ammunition is disabled in battle settings.";
            if (slot.Definition == null)
            {
                if (munitions != SpecialMunitions.None || artillery != ArtilleryAmmo.Standard)
                    return "The unit profile is unavailable.";
                slot.Update(null, munitions, artillery, slot.ProjectionBlock);
                return null;
            }
            string blocked = LoadoutBlock(slot.Definition, munitions, artillery);
            if (blocked != null) return blocked;
            blocked = Project(slot.VariantId, slot.Skill, slot.Training.ToArray(), munitions, artillery, out var definition);
            slot.Update(definition, munitions, artillery, blocked);
            return null;
        }

        internal static string LoadoutBlock(UnitDefinition definition, SpecialMunitions munitions, ArtilleryAmmo artillery)
        {
            if (!CombatGeometry.CanEquipAmmunition(definition.Profile, munitions))
                return $"The unit cannot equip {munitions} ammunition.";
            if (artillery != ArtilleryAmmo.Standard &&
                (definition.Profile.IsInfantry || !definition.Artillery.Any(gun => gun.SupportsAmmunition(artillery))))
                return $"The unit cannot equip {artillery} artillery ammunition.";
            return null;
        }

        private static bool HasTacticalGenius(ArmySlot slot) =>
            slot.Definition?.Profile.PilotTraining.ActiveAbilities.HasFlag(PilotAbility.TacticalGenius) == true;

        internal bool Remove(ArmySlot slot) => slots.Remove(slot);

        internal void Move(ArmySlot slot, int delta)
        {
            int from = slots.IndexOf(slot), target = from + delta;
            if (from < 0 || (uint)target >= slots.Count) return;
            (slots[from], slots[target]) = (slots[target], slots[from]);
        }

        internal void CycleOfficer(ArmySlot slot)
        {
            if (!slots.Contains(slot)) return;
            SetOfficer(slot, slot.Officer switch
            {
                ArmyOfficer.None => ArmyOfficer.Commander,
                ArmyOfficer.Commander => ArmyOfficer.Deputy,
                _ => ArmyOfficer.None
            });
        }

        private void SetOfficer(ArmySlot slot, ArmyOfficer officer)
        {
            if (officer == ArmyOfficer.Commander)
                foreach (var other in slots)
                    if (other != slot && other.Officer == ArmyOfficer.Commander) other.Officer = ArmyOfficer.None;
            slot.Officer = officer;
        }

        internal void ToggleCommand(CommandAbility ability)
        {
            if (!commands.Remove(ability)) commands.Add(ability);
        }

        internal bool ChangeSupport(BattlefieldSupport kind, bool increase, ArmySetupRules rules)
        {
            int index = (int)kind;
            if ((uint)index >= support.Length) return false;
            if (!increase)
            {
                if (support[index] == 0) return false;
                support[index]--;
                return true;
            }
            var profile = SupportRules.Profile(kind);
            if (SupplementalDatabase.Disabled(DatabaseOverrides.Kind.BattlefieldSupport, kind.ToString()) ||
                !rules.Support || profile.Target == SupportTarget.Minefield && !rules.Mines ||
                SpentBsp + profile.Cost > SupportBudget) return false;
            support[index]++;
            return true;
        }

        internal IEnumerable<string> Blocks(ArmySetupRules rules)
        {
            if (slots.Count == 0) yield return "Add at least one unit.";
            if (slots.Count > MaxUnits) yield return $"This battlefield supports at most {MaxUnits} units per side.";
            if (CapacityLimit is int capacity && UsedCapacity > capacity)
                yield return $"Capacity {ForceScaleDefinition.DisplayCapacity(UsedCapacity)} exceeds {ForceScaleDefinition.DisplayCapacity(capacity)}.";
            var board = MapOverride ?? ForceScaleDefinition.For(Scale)?.DefaultMap;
            if (board.HasValue && slots.Count > (int)board.Value * DeploymentRows)
                yield return $"The selected map supports at most {(int)board.Value * DeploymentRows} units per side.";
            if (RequiresPvBudget && !Budget.HasValue) yield return "Set a PV limit or disable PV enforcement.";
            if (CapacityRestriction == true && !CapacityLimit.HasValue) yield return "Set a weighted capacity or disable capacity enforcement.";
            long overage = PvOverage;
            if (!PvLimitWaived && overage > 0)
                yield return $"Over the PV limit by {overage}.";
            if (HistorySetupBlock() is string setup) yield return setup;
            foreach (var slot in slots)
            {
                string blocked = EntryBlock(slot);
                if (blocked != null) yield return slot.DisplayName + " · " + blocked;
            }

            bool genius = slots.Any(HasTacticalGenius);
            if (!rules.Ammunition && slots.Any(slot => slot.Munitions != SpecialMunitions.None || slot.Artillery != ArtilleryAmmo.Standard))
                yield return "Alternate ammunition is disabled in battle settings.";
            if (!rules.Pilots && slots.Any(slot => slot.Training.Count != 0)) yield return "Special Pilot Abilities are disabled in battle settings.";
            if (!rules.Commands && commands.Count > 0) yield return "Special Command Abilities are disabled in battle settings.";
            var commander = slots.FirstOrDefault(slot => slot.Officer == ArmyOfficer.Commander);
            int officers = slots.Count(slot => slot.Officer != ArmyOfficer.None);
            if (slots.Count(slot => slot.Officer == ArmyOfficer.Commander) > 1)
                yield return "Assign a single force commander.";
            if (officers > BattleTurn.OfficerSlots(slots.Count)) yield return "Too many key officers for this force.";
            if ((officers != 0 || commands.Count > 0 || genius) && commander == null) yield return "Designate a force commander.";
            if (genius && slots.Any(slot => slot != commander &&
                HasTacticalGenius(slot)))
                yield return "Tactical Genius must be assigned to the commander only.";
            if (commands.Contains(CommandAbility.RegionalSpecialization))
                yield return "Regional Specialization requires an authored region.";
            if (commands.Count > CommandLimit) yield return $"Average Skill allows {CommandLimit} selected command abilities.";
            if (!rules.Support && SupportBudget > 0) yield return "Battlefield Support is disabled in battle settings.";
            if (SpentBsp > SupportBudget) yield return "Reserved support exceeds the BSP budget.";
            foreach (BattlefieldSupport kind in Enum.GetValues(typeof(BattlefieldSupport)))
                if (support[(int)kind] > 0 && SupplementalDatabase.Disabled(DatabaseOverrides.Kind.BattlefieldSupport, kind.ToString()))
                    yield return $"{SupportRules.Profile(kind).Name} is disabled in the Database Editor.";
            if (!rules.Mines && support.Skip((int)BattlefieldSupport.LightMines).Any(count => count != 0))
                yield return "Minefield support is disabled in battle settings.";
        }

        internal string Advisor()
        {
            int trained = slots.Count(slot => slot.Training.Count != 0);
            if (trained > 1 && trained * 4 > slots.Count) return "SPA density exceeds the AS:CE p. 92 rule of thumb.";
            return null;
        }

        internal static string RosterPaintFor(ArmySlot slot) =>
            ResolvePaint(slot.Definition, slot.ModelAsset, slot.PaintAsset, slot.PaintScheme);

        internal static string ResolvePaint(UnitDefinition definition, string modelAsset, string paintAsset, string scheme)
        {
            if (definition == null || paintAsset == null && definition.VisualPaint == null) return null;
            string model = MechGameplayVisuals.AssetIdFor(definition,
                MechGameplayVisuals.RosterAsset(definition, modelAsset, paintAsset, scheme));
            if (paintAsset != null && paintAsset == model) return scheme;
            return modelAsset == null || model == MechGameplayVisuals.AssetIdFor(definition)
                ? definition.VisualPaint : null;
        }
        internal ArmyBattleForce Snapshot()
        {
            if (slots.Any(slot => EntryBlock(slot) != null))
                throw new InvalidOperationException("Resolve blocked roster entries before deploying.");
            return new ArmyBattleForce(slots.Select(slot => slot.Definition.WithVisual(slot.DisplayAsset,
                    RosterPaintFor(slot))).ToArray(),
                slots.Select(slot => slot.Pilot).ToArray(),
                slots.FindIndex(slot => slot.Officer == ArmyOfficer.Commander),
                Enumerable.Range(0, slots.Count).Where(index => slots[index].Officer == ArmyOfficer.Deputy).ToArray(),
                commands.OrderBy(ability => ability).ToArray(), SupportBudget, (int[])support.Clone(),
                groups.Select(group => new ForceGroup(group.Id, group.Label, group.Kind, group.Size, group.Role)).ToArray(),
                slots.Select(slot => slot.GroupId).ToArray());
        }
    }

    internal sealed class ArmyBattleForce
    {
        internal IReadOnlyList<UnitDefinition> Units { get; }
        internal IReadOnlyList<BattlePilot> Pilots { get; }
        internal int Commander { get; }
        internal IReadOnlyList<int> Deputies { get; }
        internal IReadOnlyList<CommandAbility> Commands { get; }
        internal int SupportBudget { get; }
        internal IReadOnlyList<int> Support { get; }
        internal IReadOnlyList<ForceGroup> Groups { get; }
        internal IReadOnlyList<Guid?> Membership { get; }
        [field: CheckpointOptional] internal CampaignBattleModifiers CampaignModifiers { get; set; }
        [field: CheckpointOptional] internal BattlefieldSupport? CampaignStrike { get; set; }
        [field: CheckpointOptional] internal int CampaignStrikeCount { get; set; }
        [field: CheckpointOptional] internal CampaignEdgeTrack CampaignEdge { get; set; }

        internal SimulationForce ForSimulation() =>
            new SimulationForce(Units, Pilots, Commander, Deputies, Commands, SupportBudget, Support,
                Membership.Select(id =>
                {
                    var group = id.HasValue ? Groups.FirstOrDefault(item => item.Id == id.Value) : null;
                    return group == null ? (MissionGroup?)null : new MissionGroup(group.Id, group.Role);
                }).ToArray(), CampaignModifiers, CampaignStrike, CampaignStrikeCount, CampaignEdge);

        internal ArmyBattleForce(UnitDefinition[] units, BattlePilot[] pilots, int commander, int[] deputies, CommandAbility[] commands,
            int supportBudget, int[] support, ForceGroup[] groups, Guid?[] membership)
        {
            Units = Array.AsReadOnly(units);
            Pilots = Array.AsReadOnly(pilots);
            Commander = commander;
            Deputies = Array.AsReadOnly(deputies);
            Commands = Array.AsReadOnly(commands);
            SupportBudget = supportBudget;
            Support = Array.AsReadOnly(support);
            Groups = Array.AsReadOnly(groups);
            Membership = Array.AsReadOnly(membership);
        }
    }

    internal sealed class ArmyBattleSetup
    {
        private readonly ArmyBattleForce[] forces;
        internal ArmyBattleForce Force(Team side) => forces[(int)side];
        internal int LargestForce => Math.Max(forces[0].Units.Count, forces[1].Units.Count);
        private readonly MapSize boardSize;
        internal MapSize BoardSize => Edited?.Size ?? boardSize;
        internal MapDocument Edited { get; set; }
        internal MissionDefinition Mission { get; }
        internal ArmyAutomation Automation { get; }
        internal ProceduralBoard Generated { get; set; }
        internal ScenarioFile Scenario { get; set; }
        internal TacticalMode Mode { get; set; }
        internal ArmyBuilderView.RuleState? Rules { get; set; }
        internal CampaignWeather? CampaignWeather { get; set; }

        internal ArmyBattleSetup(ArmyDraft allied, ArmyDraft enemy, MissionDefinition mission = null, ArmyAutomation automation = default)
        {
            forces = new[] { allied.Snapshot(), enemy.Snapshot() };
            Mission = mission;
            Automation = automation;
            boardSize = ResolveSize(allied, LargestForce);
        }

        internal ArmyBattleSetup(ArmyBattleForce allied, ArmyBattleForce enemy, MissionDefinition mission, MapSize size,
            ArmyAutomation automation = default)
        {
            forces = new[] { allied, enemy };
            Mission = mission;
            boardSize = size;
            Automation = automation;
        }

        internal static MapSize ResolveSize(ArmyDraft army, int largest) =>
            army.MapOverride ?? ForceScaleDefinition.For(army.Scale)?.DefaultMap ??
            (largest <= 16 * ArmyDraft.DeploymentRows ? MapSize.Small :
                largest <= 32 * ArmyDraft.DeploymentRows ? MapSize.Standard : MapSize.Large);

        internal static Hex DeploymentHex(BattlefieldMap map, Team side, int slot, int count) =>
            BattleDeployment.DeploymentHex(map, side, slot, count);
    }
}
