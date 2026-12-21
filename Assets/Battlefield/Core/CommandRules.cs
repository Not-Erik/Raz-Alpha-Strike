using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum CommandAbility
    {
        EspritDeCorps, AntiMechTraining, HighlanderBurial, Siege, InfantryDragoons, FastWithdrawal,
        CombinedArms, SmallUnitActions, TacticalAdjustments, RegionalSpecialization, Berserkers
    }

    public sealed partial class BattleTurn
    {
        private sealed class ForceCommand
        {
            internal UnitState Commander;
            internal UnitState[] Officers;
            internal HashSet<CommandAbility> Abilities;
            internal bool PreferredRegion, Berserk;
            internal int LastBerserkOffer, LastGeniusUse = -1;
        }

        private readonly ForceCommand[] commands = new ForceCommand[2];

        public static int CommandSlots(int totalSkill, int unitCount, CommandAbility? specialization = null)
        {
            if (unitCount <= 0) return 0;
            int average = (int)Math.Round((double)totalSkill / unitCount, MidpointRounding.AwayFromZero);
            return average <= 1 ? 3 : average <= 3 ? 2 : average == 4 ||
                specialization is CommandAbility.CombinedArms or CommandAbility.SmallUnitActions ? 1 : 0;
        }

        public static int OfficerSlots(int unitCount) => unitCount <= 0 ? 0 : (unitCount - 1) / 6 + 1;

        public bool ConfigureCommand(Team team, UnitState commander, IReadOnlyList<UnitState> deputies,
            IReadOnlyList<CommandAbility> abilities, bool preferredRegion = false)
        {
            if ((uint)team > 1 || Number != 1 || Phase != TurnPhase.Initiative ||
                commander == null || commander.Team != team || commander.Definition.Profile == null || !roster.Owns(commander) || commander.IsDestroyed ||
                abilities == null || abilities.Count > 0 && !roster.Map.HasRule(OptionalBattleRules.SpecialCommand)) return false;
            var force = roster.AllUnits.Where(unit => unit.Team == team && unit.Definition.Profile != null).ToArray();
            int limit = CommandSlots(force.Sum(unit => unit.Definition.Profile.Skill), force.Length,
                abilities.Count == 1 ? abilities[0] : null);
            if (abilities.Count > limit || abilities.Distinct().Count() != abilities.Count ||
                abilities.Any(ability => !Enum.IsDefined(typeof(CommandAbility), ability))) return false;
            var officers = (deputies ?? Array.Empty<UnitState>()).Prepend(commander).ToArray();
            if (officers.Length > OfficerSlots(force.Length) || officers.Distinct().Count() != officers.Length ||
                officers.Any(officer => !force.Contains(officer) || officer.IsDestroyed)) return false;
            commands[(int)team] = new ForceCommand
            {
                Commander = commander, Officers = officers, Abilities = new HashSet<CommandAbility>(abilities),
                PreferredRegion = preferredRegion
            };
            return true;
        }

        internal bool HasCommand(Team side, CommandAbility ability) => commands[(int)side] is { } command &&
            command.Abilities.Contains(ability) && command.Officers.Any(IsPresent);

        internal void ConfigureMissionCommand(Team side, UnitState commander, IEnumerable<UnitState> deputies,
            IReadOnlyList<CommandAbility> abilities, int totalSkill, int forceCount)
        {
            if (Mission == null || commander != Mission.Commander(side)) return;
            var officers = deputies.Prepend(commander).Take(OfficerSlots(forceCount)).ToArray();
            if (commands[(int)side] is { } existing) { existing.Officers = officers; return; }
            var valid = roster.Map.HasRule(OptionalBattleRules.SpecialCommand)
                ? abilities.Take(CommandSlots(totalSkill, forceCount, abilities.Count == 1 ? abilities[0] : null))
                : Enumerable.Empty<CommandAbility>();
            commands[(int)side] = new ForceCommand { Commander = commander, Officers = officers, Abilities = new HashSet<CommandAbility>(valid) };
        }

        private bool IsPresent(UnitState unit) => unit != null && !unit.IsDestroyed && !unit.Withdrawn && roster.AllUnits.Contains(unit);

        internal bool IsBerserk(Team side) => HasCommand(side, CommandAbility.Berserkers) && commands[(int)side].Berserk;

        private Team? geniusPrompt;
        public bool TacticalGeniusPending => geniusPrompt.HasValue;

        private bool OfferTacticalGenius(Team loser)
        {
            if (commands[(int)loser] is not { } command || !IsPresent(command.Commander) ||
                !command.Commander.CanAttack || !command.Commander.HasSpa(PilotAbility.TacticalGenius) ||
                Number - command.LastGeniusUse < 2 || Number > 3 && HasCommand(Opposite(loser), CommandAbility.TacticalAdjustments))
                return false;
            geniusPrompt = loser;
            return true;
        }

        private void ResolveTacticalGenius(Team side, bool spend)
        {
            geniusPrompt = null;
            if (spend)
            {
                commands[(int)side].LastGeniusUse = Number;
                int old = side == Team.Allied ? AlliedRoll : EnemyRoll;
                int first = D6(), second = D6();
                var modifier = CommandInitiative(side);
                int result = first + second + modifier.Total;
                if (side == Team.Allied) AlliedRoll = result; else EnemyRoll = result;
                Log($"{side} Tactical Genius: {old} → {result}.",
                    detail: $"Replacement {first}+{second} ({modifier.Detail}) = {result}. The replacement stands.");
                if (AlliedRoll == EnemyRoll) RollInitiativeDice();
            }
            FinishInitiative();
        }

        public Team? PendingCommandChoice
        {
            get
            {
                if (Phase != TurnPhase.Initiative || SupportSetupTeam.HasValue) return null;
                if (geniusPrompt.HasValue) return geniusPrompt;
                for (int i = 0; i < commands.Length; i++)
                {
                    var side = (Team)i;
                    if (HasCommand(side, CommandAbility.Berserkers) && commands[i] is { Berserk: false } command &&
                        command.LastBerserkOffer != Number) return side;
                }
                return null;
            }
        }

        public bool RespondToCommandChoice(bool berserk)
        {
            if (PendingCommandChoice is not { } side) return false;
            if (geniusPrompt == side)
            {
                ResolveTacticalGenius(side, berserk);
                return true;
            }
            var command = commands[(int)side];
            command.LastBerserkOffer = Number;
            command.Berserk = berserk;
            Log($"{side} {(berserk ? "goes berserk" : "passes Berserkers")}.",
                detail: berserk ? "Berserkers: −1 attack TN and −1 target movement modifier, minimum 0." : null);
            if (!PendingCommandChoice.HasValue) RollInitiative();
            return true;
        }

        private (int Total, string Detail) CommandInitiative(Team side)
        {
            int bonus = CampaignInitiativeBonus(side), penalty = 0;
            var terms = new List<string>();
            if (bonus > 0) terms.Add($"contract orders +{bonus}");
            bool commanderLost = Mission != null ? Mission.Commander(side)?.IsDestroyed == true :
                commands[(int)side] is { } command && !IsPresent(command.Commander);
            if (commanderLost)
            {
                penalty -= 2;
                terms.Add("senior commander lost −2");
            }
            if (HasCommand(side, CommandAbility.RegionalSpecialization) && commands[(int)side].PreferredRegion)
            {
                bonus++;
                terms.Add("Regional Specialization +1");
            }
            if (HasCommand(side, CommandAbility.CombinedArms))
            {
                var live = roster.AllUnits.Where(unit => unit.Team == side && IsPresent(unit)).ToArray();
                if (live.Any(unit => unit.Definition.Profile?.IsMech == true) &&
                    live.Any(unit => unit.Definition.Profile?.IsVehicle == true) &&
                    live.Any(unit => unit.Definition.Profile?.IsInfantry == true))
                {
                    bonus++;
                    terms.Add("Combined Arms +1");
                }
            }
            if (HasCommand(side, CommandAbility.SmallUnitActions))
            {
                int count = roster.AllUnits.Count(unit => unit.Team == side && IsPresent(unit));
                int change = count < 12 ? 2 : count < 24 ? 1 : -1;
                if (change > 0) bonus += change;
                else penalty += change;
                terms.Add($"Small Unit Actions {change:+0;-0}");
            }
            if (Number > 3 && bonus > 0 && HasCommand(Opposite(side), CommandAbility.TacticalAdjustments))
            {
                terms.Add($"opposing Tactical Adjustments −{bonus}");
                bonus = 0;
            }
            return (bonus + penalty, string.Join(", ", terms));
        }
    }
}
