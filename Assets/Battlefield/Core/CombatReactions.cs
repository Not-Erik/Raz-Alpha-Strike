using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum CombatReactionKind { PointDefense, Rams, Lucky, Butterfly, WeaponSpecialist, CriticalButterfly, ArrowDefense,
        EdgeAttack, EdgeCritical, EdgeMotive, EdgeMarksman, EdgeMelee, EdgePatient, EdgeCoolant, EdgeSplitPatient, EdgeObserver,
        EdgeSpeedDemon, EdgeNimble, EdgeAssassin, EdgeJumpingJack, EdgeCautious, EdgeProtector, EdgeBulwark }

    public sealed class CombatReaction
    {
        public CombatReactionKind Kind { get; }
        public UnitState Unit { get; }
        public UnitState Attacker { get; }
        public UnitState Target { get; }
        public int Available { get; }
        public int Number { get; }
        public IReadOnlyList<AttackDice> Rolls { get; }
        public AttackPreview? Weapon { get; }
        public string CriticalRoll { get; }
        [field: CheckpointOptional] public int[] EligibleRolls { get; }
        [field: CheckpointOptional] public int EdgeCost { get; }
        [field: CheckpointOptional] public int AutomaticFacing { get; }

        public bool IsCampaignEdge => Kind >= CombatReactionKind.EdgeAttack;
        public bool IsMovementEdge => Kind is CombatReactionKind.EdgeSpeedDemon or CombatReactionKind.EdgeNimble;
        public bool IsFacingEdge => Kind == CombatReactionKind.EdgeCautious;
        public int AutomaticIndex => IsFacingEdge ? AutomaticFacing : EligibleRolls?[0] ?? 0;
        public int AutomaticEdgeChoice => Kind == CombatReactionKind.EdgeCoolant ? Available : IsMovementEdge ? EdgeCost :
            IsFacingEdge && AutomaticFacing == (int)Unit.Facing ? 0 : 1;

        internal CombatReaction(CombatReactionKind kind, UnitState unit, AttackDeclaration attack,
            int available = 1, AttackDice[] rolls = null, int? number = null, string criticalRoll = null, int[] eligibleRolls = null,
            int edgeCost = 1, int automaticFacing = 0)
        {
            Kind = kind;
            Unit = unit;
            Attacker = attack.Attacker;
            Target = attack.Target;
            Available = available;
            Number = number ?? attack.Physical?.Number ?? attack.Weapon.Number;
            Rolls = rolls == null ? Array.Empty<AttackDice>() : Array.AsReadOnly(rolls);
            Weapon = attack.Physical.HasValue || rolls == null && number.HasValue ? null : attack.Weapon;
            CriticalRoll = criticalRoll;
            EligibleRolls = eligibleRolls;
            EdgeCost = edgeCost;
            AutomaticFacing = automaticFacing;
        }
    }

    public sealed partial class BattleTurn
    {
        private enum ReactionStep { Prepare, Roll, Lucky, Butterfly, Specialist, Rams, Apply, EdgeAttack, EdgeMarksman, EdgeReroll,
            EdgeBeforeAssassin, EdgeBeforeJump }

        private sealed class CombatWork
        {
            internal sealed class Shot
            {
                internal AttackDeclaration Attack;
                internal AttackDice[] Dice;
                internal bool Intercepted, Rerolled, EdgeUsed;
            }

            internal readonly Team Side;
            internal readonly AttackDeclaration[] Batch;
            internal int Index, RamsIndex, ArtilleryIndex;
            internal bool Rerolled, Intercepted, ArtilleryResolved;
            [CheckpointOptional] internal bool EdgeUsed;
            internal ReactionStep Step;
            internal AttackDeclaration Attack;
            internal AttackDice[] Dice;
            internal ArtilleryOrder Arrow;
            internal SwarmWork Swarm;
            [CheckpointOptional] internal Shot FirstSplit, SecondSplit;
            [CheckpointOptional] internal bool SplitReviewed;
            [CheckpointOptional] internal int EdgeObserverIndex;
            [CheckpointOptional] internal AttackResult EdgePendingDamage;
            [CheckpointOptional] internal int EdgeDefenseIndex, EdgePreventedTarget, EdgePreventedSelf;
            [CheckpointOptional] internal bool EdgeReviewSelf;
            internal CombatWork(Team side, AttackDeclaration[] batch) { Side = side; Batch = batch; }
        }

        private CombatWork combatWork;
        public CombatReaction PendingCombatReaction { get; private set; }
        private readonly Dictionary<UnitState, int> pntSpent = new();
        private readonly Dictionary<UnitState, bool> ramsAlliedMode = new();
        private readonly Dictionary<UnitState, int> luckySpent = new(), butterflySpent = new();
        private readonly HashSet<UnitState> specialistSpent = new();
        private bool PointDefenseEnabled => roster.Map.HasRule(OptionalBattleRules.PointDefense);

        public int PointDefenseRemaining(UnitState unit) => PointDefenseEnabled && ElectronicRules.Online(unit)
            ? Math.Max(0, unit.Definition.Profile.RangeAbility("PNT", WeaponRange.Short).Points - pntSpent.GetValueOrDefault(unit))
            : 0;

        private static int ChargesRemaining(UnitState unit, PilotAbility ability, Dictionary<UnitState, int> used) =>
            unit?.HasSpa(ability) == true && !unit.IsDestroyed && unit.Carrier == null
                ? Math.Max(0, PilotRules.Charges(unit.Definition.Profile, ability) - used.GetValueOrDefault(unit)) : 0;

        private bool RequestReaction(CombatReactionKind kind, UnitState unit, CombatWork work, int available = 1)
        {
            PendingCombatReaction = new CombatReaction(kind, unit, work.Attack, available, work.Dice);
            return true;
        }

        private void ContinueCombatReactions()
        {
            var work = combatWork;
            if (RequestEdgeObserver(work)) return;
            while (work.Index < work.Batch.Length || work.Swarm != null)
            {
                if (RequestCriticalReview()) return;
                if (work.Swarm != null)
                {
                    if (ContinueSwarm(work)) return;
                    work.Swarm = null;
                    continue;
                }
                var attack = work.Attack;
                switch (work.Step)
                {
                    case ReactionStep.Prepare:
                        if (work.SecondSplit != null)
                        {
                            RestoreShot(work, work.SecondSplit);
                            work.SecondSplit = null;
                            break;
                        }
                        work.SplitReviewed = false;
                        attack = work.Attack = RefreshDeclaration(work.Batch[work.Index], work.Batch);
                        work.Batch[work.Index] = attack;
                        work.Dice = null;
                        work.Rerolled = work.Intercepted = work.EdgeUsed = false;
                        work.RamsIndex = -1;
                        work.Step = ReactionStep.EdgeBeforeAssassin;
                        if (attack.Target != null && !attack.Physical.HasValue && attack.Attacker.Definition.Profile is { } launcher &&
                            (launcher.HasRatedAbility("IF") || launcher.HasRatedAbility("LRM") || launcher.HasRatedAbility("SRM")) && PointDefenseRemaining(attack.Target) is var points && points > 0 &&
                            RequestReaction(CombatReactionKind.PointDefense, attack.Target, work, Math.Min(2, points))) return;
                        break;
                    case ReactionStep.EdgeBeforeAssassin:
                        work.Step = ReactionStep.EdgeBeforeJump;
                        if (!work.Intercepted && !attack.Physical.HasValue && attack.Target != null && attack.Weapon.RearBonus > 0 &&
                            !attack.Weapon.HeatOnly && !attack.Weapon.UsesMunitions && CanUseCampaignEdge(attack.Attacker, CampaignEdgeUse.Assassin))
                        {
                            PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeAssassin, attack.Attacker, attack,
                                CampaignEdgeRemaining(attack.Attacker), criticalRoll: "Increase weapon damage rating by one against this rear target.");
                            return;
                        }
                        break;
                    case ReactionStep.EdgeBeforeJump:
                        work.Step = ReactionStep.Roll;
                        if (!work.Intercepted && !attack.Physical.HasValue && attack.Weapon.Range == WeaponRange.Short &&
                            attack.Attacker.Movement == MovementMode.Jump && CombatGeometry.AttackerMovementModifier(attack.Attacker) == 2 &&
                            CanUseCampaignEdge(attack.Attacker, CampaignEdgeUse.JumpingJack))
                        {
                            PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeJumpingJack, attack.Attacker, attack,
                                CampaignEdgeRemaining(attack.Attacker), criticalRoll: "Reduce the jumping attack penalty from +2 to +1.");
                            return;
                        }
                        break;
                    case ReactionStep.Roll:
                        work.Step = work.Intercepted ? ReactionStep.Apply : ReactionStep.Lucky;
                        if (!work.Intercepted) work.Dice = AttackResolution.RollAttack(attack, Method, CombatD6);
                        break;
                    case ReactionStep.Lucky:
                        work.Step = ReactionStep.Butterfly;
                        if (work.Dice.Any(roll => !Successful(roll)) &&
                            ChargesRemaining(attack.Attacker, PilotAbility.Lucky, luckySpent) is var lucky && lucky > 0 &&
                            RequestReaction(CombatReactionKind.Lucky, attack.Attacker, work, lucky)) return;
                        break;
                    case ReactionStep.Butterfly:
                        work.Step = ReactionStep.Specialist;
                        if (!work.Rerolled && work.Dice.Any(Successful) &&
                            ChargesRemaining(attack.Target, PilotAbility.FloatLikeButterfly, butterflySpent) is var butterfly && butterfly > 0 &&
                            RequestReaction(CombatReactionKind.Butterfly, attack.Target, work, butterfly)) return;
                        break;
                    case ReactionStep.Specialist:
                        work.Step = ReactionStep.EdgeAttack;
                        if (!attack.Physical.HasValue && Method != AttackMethod.Standard &&
                            attack.Attacker.HasSpa(PilotAbility.WeaponSpecialist) && !specialistSpent.Contains(attack.Attacker) &&
                            work.Dice.Any(roll => !Successful(roll)) &&
                            RequestReaction(CombatReactionKind.WeaponSpecialist, attack.Attacker, work)) return;
                        break;
                    case ReactionStep.EdgeAttack:
                        work.Step = ReactionStep.EdgeMarksman;
                        if (RequestEdgeAttack(work, CombatReactionKind.EdgeAttack, CampaignEdgeUse.AttackBonus, roll =>
                            !roll.Hit && AttackResolution.WithEdge(attack, attack.Physical.HasValue ? AttackMethod.Standard : Method, roll, 1, false).Hit ||
                            !roll.FlakNearMiss && AttackResolution.WithEdge(attack, attack.Physical.HasValue ? AttackMethod.Standard : Method, roll, 1, false).FlakNearMiss)) return;
                        break;
                    case ReactionStep.EdgeMarksman:
                        work.Step = ReactionStep.EdgeReroll;
                        if (!attack.Physical.HasValue && RequestEdgeAttack(work, CombatReactionKind.EdgeMarksman, CampaignEdgeUse.Marksman,
                            roll => roll.Hit && roll.First + roll.Second == 11)) return;
                        break;
                    case ReactionStep.EdgeReroll:
                        work.Step = ReactionStep.Rams;
                        if (!work.Rerolled && (attack.Physical.HasValue ? RequestEdgeAttack(work, CombatReactionKind.EdgeMelee, CampaignEdgeUse.MeleeSpecialist,
                            roll => !Successful(roll)) : attack.Attacker.Movement == MovementMode.Standstill &&
                            work.Batch.Count(row => row.Attacker == attack.Attacker) == 1 && !work.Dice.Any(Successful) &&
                            RequestEdgeAttack(work, CombatReactionKind.EdgePatient, CampaignEdgeUse.Patient, roll => !Successful(roll)))) return;
                        break;
                    case ReactionStep.Rams:
                        if (StageSplitPatient(work)) return;
                        if (work.Step != ReactionStep.Rams) break;
                        attack = work.Attack;
                        if (PointDefenseEnabled && attack.Target != null && !attack.Physical.HasValue && work.Dice.Any(Successful) &&
                            WeaponDefense.EligibleMissiles(attack.Attacker, attack.Weapon.Mode) && RequestRams(work)) return;
                        work.Step = ReactionStep.Apply;
                        break;
                    case ReactionStep.Apply:
                        if (work.Intercepted)
                        {
                            if (StageSplitPatient(work)) return;
                            if (work.Step != ReactionStep.Apply) break;
                            attack = work.Attack;
                        }
                        if (work.Intercepted) Log($"{BattleDamage.Name(attack.Target)} intercepted {BattleDamage.Name(attack.Attacker)}'s attack.",
                            detail: "PNT removed the attack before rolling; no dice, damage, heat, or on-hit effects. Declared overheat is still generated.");
                        if (work.Intercepted) ApplyWeaponResult(attack, null, true);
                        else if (campaignEdge == null) ApplyWeaponResult(attack, work.Dice, false);
                        else
                        {
                            work.EdgePendingDamage ??= AttackResolution.Resolve(attack, Method, CombatD6, work.Dice);
                            if (RequestEdgeDefense(work)) return;
                            RecordResolvedAttack(work.EdgePendingDamage.WithCampaignPrevention(work.EdgePreventedTarget, work.EdgePreventedSelf));
                            work.EdgePendingDamage = null;
                            work.EdgeDefenseIndex = work.EdgePreventedTarget = work.EdgePreventedSelf = 0;
                            work.EdgeReviewSelf = false;
                        }
                        if (!work.Intercepted) work.Swarm = StartSwarm(attack, work.Dice);
                        work.Index++;
                        work.Step = ReactionStep.Prepare;
                        break;
                }
            }
            if (RequestCriticalReview() || RequestArrowDefense(work)) return;
            if (!work.ArtilleryResolved)
            {
                work.ArtilleryResolved = true;
                ResolveTerrainClearing(work.Side);
                ResolveArtillery(work.Side);
                ResolveBsp(work.Side);
                if (RequestCriticalReview()) return;
            }
            combatWork = null;
            HandOffCombat(work.Side, work.Batch);
        }

        private static bool Successful(AttackDice dice) => dice.Hit || dice.FlakNearMiss;

        private int EdgeDamageRemaining(CombatWork work, UnitState victim)
        {
            if (work.EdgeReviewSelf) return work.EdgePendingDamage.SelfDamage - work.EdgePreventedSelf;
            if (victim == null || victim.ExternalPassenger != null) return 0;
            var attack = work.Attack;
            var shielding = victim.BuildingPosition == BuildingPosition.Interior ? roster.Map.BuildingAt(victim.Position) :
                attack.Weapon.ShieldingWall is { } wall ? roster.Map.BuildingAt(wall) : null;
            int absorption = shielding is { Collapsed: false } ? BuildingAbsorption(shielding, victim, attack.Attacker, false) : 0;
            return Math.Max(0, work.EdgePendingDamage.TargetDamage - absorption - work.EdgePreventedTarget);
        }

        private bool RequestEdgeDefense(CombatWork work)
        {
            if (work.Attack.Target == null && !work.Attack.Physical.HasValue) return false;
            while (true)
            {
                var victim = work.EdgeReviewSelf ? work.Attack.Attacker : work.Attack.Target;
                int incoming = EdgeDamageRemaining(work, victim);
                if (incoming > 0 && roster.Owns(victim) && !victim.Lethal)
                {
                    while (work.EdgeDefenseIndex <= roster.AllUnits.Count)
                    {
                        int index = work.EdgeDefenseIndex++;
                        var protector = index == 0 ? victim : roster.AllUnits[index - 1];
                        bool bulwark = index == 0;
                        if (bulwark ? !work.Attack.Physical.HasValue || !CanUseCampaignEdge(victim, CampaignEdgeUse.Bulwark) :
                            protector == victim || protector.Team != victim.Team || !roster.Owns(protector) || protector.Lethal ||
                            protector.Definition.Profile.Size <= victim.Definition.Profile.Size ||
                            protector.Position.Distance(victim.Position) > 1 || !CanUseCampaignEdge(protector, CampaignEdgeUse.Protector)) continue;
                        PendingCombatReaction = new CombatReaction(
                            bulwark ? CombatReactionKind.EdgeBulwark : CombatReactionKind.EdgeProtector,
                            protector, new AttackDeclaration(null, victim), CampaignEdgeRemaining(protector),
                            criticalRoll: $"Prevent one of {incoming} incoming damage to {BattleDamage.Name(victim)}?");
                        return true;
                    }
                }
                if (work.EdgeReviewSelf) return false;
                work.EdgeReviewSelf = true;
                work.EdgeDefenseIndex = 0;
            }
        }

        private bool RespondEdgeDefense(CombatReaction prompt, CombatWork work, int choice)
        {
            if (choice != 0)
            {
                var victim = prompt.Target;
                bool bulwark = prompt.Kind == CombatReactionKind.EdgeBulwark;
                if (!UseCampaignEdge(prompt.Unit, bulwark ? CampaignEdgeUse.Bulwark : CampaignEdgeUse.Protector,
                    new CampaignEdgeFacts
                    {
                        Window = bulwark ? CampaignEdgeWindow.PhysicalDamage : CampaignEdgeWindow.FriendlyDamage,
                        FriendlySmaller = victim.Team == prompt.Unit.Team && victim.Definition.Profile.Size < prompt.Unit.Definition.Profile.Size,
                        DistanceHexes = victim.Position.Distance(prompt.Unit.Position), IncomingDamage = EdgeDamageRemaining(work, victim)
                    }, out var effect)) return false;
                if (work.EdgeReviewSelf) work.EdgePreventedSelf += effect.Prevention;
                else work.EdgePreventedTarget += effect.Prevention;
            }
            PendingCombatReaction = null;
            ContinueCombatReactions();
            return true;
        }

        private bool RequestEdgeObserver(CombatWork work)
        {
            if (campaignEdge == null) return false;
            while (work.EdgeObserverIndex < roster.AllUnits.Count)
            {
                var unit = roster.AllUnits[work.EdgeObserverIndex++];
                if (unit.Team != work.Side || !spotted.TryGetValue(unit, out var target) ||
                    !CanUseCampaignEdge(unit, CampaignEdgeUse.ForwardObserver) ||
                    !Array.Exists(work.Batch, shot => shot.Attacker == unit && !shot.Physical.HasValue) ||
                    !Array.Exists(work.Batch, shot => shot.Weapon.Spotter == unit)) continue;
                PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeObserver, unit, new AttackDeclaration(unit, target),
                    CampaignEdgeRemaining(unit), criticalRoll: "Remove the firing-spotter penalty for this unit and its supported attacks?");
                return true;
            }
            return false;
        }

        private static CombatWork.Shot CaptureShot(CombatWork work) => new()
        {
            Attack = work.Attack, Dice = work.Dice, Intercepted = work.Intercepted,
            Rerolled = work.Rerolled, EdgeUsed = work.EdgeUsed
        };

        private static void RestoreShot(CombatWork work, CombatWork.Shot shot)
        {
            (work.Attack, work.Dice, work.Intercepted, work.Rerolled, work.EdgeUsed) =
                (shot.Attack, shot.Dice, shot.Intercepted, shot.Rerolled, shot.EdgeUsed);
            work.RamsIndex = -1;
            work.Step = shot.Intercepted ? ReactionStep.Apply : ReactionStep.Rams;
        }

        // Split declarations are added consecutively. Resolve defenses and dice for both
        // targets before offering Patient, then apply damage in the original target order.
        private bool StageSplitPatient(CombatWork work)
        {
            if (work.SplitReviewed || work.SecondSplit != null) return false;
            if (work.FirstSplit == null)
            {
                var unit = work.Attack.Attacker;
                if (work.Index + 1 >= work.Batch.Length || work.Batch[work.Index + 1].Attacker != unit ||
                    unit.Movement != MovementMode.Standstill || !CanUseCampaignEdge(unit, CampaignEdgeUse.Patient))
                    return false;
                work.FirstSplit = CaptureShot(work);
                work.Index++;
                work.Step = ReactionStep.Prepare;
                return false;
            }
            var first = work.FirstSplit;
            var dice = (first.Dice ?? Array.Empty<AttackDice>()).Concat(work.Dice ?? Array.Empty<AttackDice>()).ToArray();
            if (!first.EdgeUsed && !work.EdgeUsed && !first.Rerolled && !work.Rerolled &&
                dice.Any(roll => !Successful(roll)) && CanUseCampaignEdge(work.Attack.Attacker, CampaignEdgeUse.Patient))
            {
                PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeSplitPatient, work.Attack.Attacker,
                    work.Attack, CampaignEdgeRemaining(work.Attack.Attacker), dice,
                    criticalRoll: $"Reroll all attacks against {BattleDamage.Name(first.Attack.Target)} and {BattleDamage.Name(work.Attack.Target)}?");
                return true;
            }
            FinishSplitReview(work);
            return false;
        }

        private static void FinishSplitReview(CombatWork work)
        {
            work.SecondSplit = CaptureShot(work);
            RestoreShot(work, work.FirstSplit);
            work.FirstSplit = null;
            work.SplitReviewed = true;
            work.Index--;
        }

        private bool RespondSplitPatient(CombatReaction prompt, CombatWork work, int choice)
        {
            if (choice != 0)
            {
                var roll = prompt.Rolls[0];
                if (!UseCampaignEdge(prompt.Unit, CampaignEdgeUse.Patient, new CampaignEdgeFacts
                {
                    Window = CampaignEdgeWindow.AttackAfterDice, Standstill = true, OriginalRoll = roll.First + roll.Second
                }, out _)) return false;
                var first = work.FirstSplit;
                if (!first.Intercepted)
                {
                    var replacement = AttackResolution.RollAttack(first.Attack, Method, CombatD6);
                    LogReroll(prompt, first.Dice, replacement);
                    first.Dice = replacement;
                }
                if (!work.Intercepted)
                {
                    var replacement = AttackResolution.RollAttack(work.Attack, Method, CombatD6);
                    LogReroll(prompt, work.Dice, replacement);
                    work.Dice = replacement;
                }
            }
            FinishSplitReview(work);
            PendingCombatReaction = null;
            ContinueCombatReactions();
            return true;
        }

        private bool RequestEdgeAttack(CombatWork work, CombatReactionKind kind, CampaignEdgeUse use, Func<AttackDice, bool> eligible)
        {
            var unit = work.Attack.Attacker;
            if (work.EdgeUsed || !CanUseCampaignEdge(unit, use)) return false;
            var indices = Enumerable.Range(0, work.Dice.Length).Where(index => eligible(work.Dice[index])).ToArray();
            if (indices.Length == 0) return false;
            PendingCombatReaction = new CombatReaction(kind, unit, work.Attack, CampaignEdgeRemaining(unit), work.Dice, eligibleRolls: indices);
            return true;
        }

        private bool RequestRams(CombatWork work)
        {
            var target = work.Attack.Target;
            while (work.RamsIndex < roster.AllUnits.Count)
            {
                var provider = work.RamsIndex < 0 ? target : roster.AllUnits[work.RamsIndex];
                if (work.RamsIndex++ >= 0 && provider == target) continue;
                bool allied = provider != target;
                if (provider.Team != target.Team || !provider.CanAttack ||
                    !provider.Definition.Profile.HasAbility("RAMS") ||
                    ramsAlliedMode.TryGetValue(provider, out bool reserved) && reserved != allied) continue;
                if (allied ? provider.Position.Distance(target.Position) > 1 ||
                    Math.Abs(provider.LevelOn(roster.Map[provider.Position]) - target.LevelOn(roster.Map[target.Position])) > 1 :
                    provider.Definition.Profile.HasFacing &&
                    !CombatGeometry.InArc(provider.Position, provider.Facing, work.Attack.Attacker.Position) &&
                    !provider.Definition.Profile.HasTurretAbility("RAMS")) continue;
                return RequestReaction(CombatReactionKind.Rams, provider, work);
            }
            return false;
        }

        public bool RespondToCombatReaction(int choice, int rollIndex = 0)
        {
            var prompt = PendingCombatReaction;
            if (prompt?.Kind == CombatReactionKind.EdgeCoolant) return RespondCoolant(prompt, choice);
            if (prompt?.IsMovementEdge == true) return RespondMovementEdge(prompt, choice);
            if (prompt?.IsFacingEdge == true) return RespondCautious(prompt, choice, rollIndex);
            var work = combatWork;
            if (prompt == null || work == null || choice < 0 || choice > prompt.Available ||
                (prompt.Kind != CombatReactionKind.PointDefense && prompt.Kind != CombatReactionKind.ArrowDefense && choice > 1)) return false;
            if (prompt.IsCampaignEdge && prompt.EligibleRolls != null && choice != 0 && !prompt.EligibleRolls.Contains(rollIndex)) return false;
            if (prompt.Kind == CombatReactionKind.EdgeSplitPatient) return RespondSplitPatient(prompt, work, choice);
            if (prompt.Kind is CombatReactionKind.EdgeProtector or CombatReactionKind.EdgeBulwark) return RespondEdgeDefense(prompt, work, choice);
            if (prompt.Kind == CombatReactionKind.EdgeObserver)
            {
                if (choice != 0)
                {
                    if (!UseCampaignEdge(prompt.Unit, CampaignEdgeUse.ForwardObserver,
                        new CampaignEdgeFacts { Window = CampaignEdgeWindow.Spotting }, out _)) return false;
                    edgeObservers ??= new HashSet<UnitState>();
                    edgeObservers.Add(prompt.Unit);
                }
                PendingCombatReaction = null;
                ContinueCombatReactions();
                return true;
            }
            if (prompt.Kind == CombatReactionKind.PointDefense && work.Swarm != null)
                work.Swarm.Defense.Add(prompt.Unit, choice);
            if (choice == 0)
                Log(null, detail: $"{BattleDamage.Name(prompt.Unit)} declined {prompt.Kind}.");
            else
            {
                var attack = work.Attack;
                switch (prompt.Kind)
                {
                    case CombatReactionKind.PointDefense:
                        SpendPointDefense(prompt.Unit, choice);
                        if (choice == 2 || attack.Weapon.RawMaximumDamage == 0 ||
                            attack.Weapon.MagneticPulse && (Method == AttackMethod.Standard || attack.Weapon.Allocation.SpecialAmmunition == attack.Weapon.RollCount(Method)))
                            work.Intercepted = true;
                        else work.Attack = WithWeapon(attack, attack.Weapon.WithPointDefense());
                        break;
                    case CombatReactionKind.ArrowDefense:
                        SpendPointDefense(prompt.Unit, choice);
                        work.Arrow.Defense = choice;
                        break;
                    case CombatReactionKind.Rams:
                        bool allied = prompt.Unit != attack.Target;
                        ramsAlliedMode[prompt.Unit] = allied;
                        work.Attack = WithWeapon(attack, attack.Weapon.WithPointDefense(allied));
                        if (work.Swarm == null) work.Step = ReactionStep.Apply;
                        else work.Swarm.RamsApplied = true;
                        Log($"{BattleDamage.Name(prompt.Unit)} uses RAMS to protect {BattleDamage.Name(attack.Target)}.");
                        break;
                    case CombatReactionKind.Lucky:
                    case CombatReactionKind.Butterfly:
                        var spent = prompt.Kind == CombatReactionKind.Lucky ? luckySpent : butterflySpent;
                        spent[prompt.Unit] = spent.GetValueOrDefault(prompt.Unit) + 1;
                        var original = work.Dice;
                        work.Dice = AttackResolution.RollAttack(attack, Method, CombatD6);
                        work.Rerolled = true;
                        LogReroll(prompt, original, work.Dice);
                        break;
                    case CombatReactionKind.WeaponSpecialist:
                        if ((uint)rollIndex >= work.Dice.Length || Successful(work.Dice[rollIndex])) return false;
                        var old = work.Dice[rollIndex];
                        work.Dice[rollIndex] = AttackResolution.RollPoint(attack, Method, rollIndex, work.Dice.Length, CombatD6,
                            Method == AttackMethod.DualFactor ? old.First : null);
                        specialistSpent.Add(prompt.Unit);
                        LogReroll(prompt, new[] { old }, new[] { work.Dice[rollIndex] });
                        break;
                    case CombatReactionKind.CriticalButterfly:
                        butterflySpent[prompt.Unit] = butterflySpent.GetValueOrDefault(prompt.Unit) + 1;
                        damage.RerollCriticalReview();
                        break;
                    case CombatReactionKind.EdgeAssassin:
                    case CombatReactionKind.EdgeJumpingJack:
                        bool assassin = prompt.Kind == CombatReactionKind.EdgeAssassin;
                        if (!UseCampaignEdge(prompt.Unit, assassin ? CampaignEdgeUse.Assassin : CampaignEdgeUse.JumpingJack,
                            new CampaignEdgeFacts
                            {
                                Window = CampaignEdgeWindow.WeaponBeforeDice, RearTarget = attack.Weapon.RearBonus > 0,
                                Jumped = prompt.Unit.Movement == MovementMode.Jump, ShortRange = attack.Weapon.Range == WeaponRange.Short
                            }, out var beforeDice)) return false;
                        work.Attack = WithWeapon(attack, attack.Weapon.WithCampaignEdge(beforeDice));
                        break;
                    case CombatReactionKind.EdgeAttack:
                    case CombatReactionKind.EdgeMarksman:
                    case CombatReactionKind.EdgeMelee:
                    case CombatReactionKind.EdgePatient:
                        var selected = work.Dice[rollIndex];
                        var use = prompt.Kind switch
                        {
                            CombatReactionKind.EdgeMarksman => CampaignEdgeUse.Marksman,
                            CombatReactionKind.EdgeMelee => CampaignEdgeUse.MeleeSpecialist,
                            CombatReactionKind.EdgePatient => CampaignEdgeUse.Patient,
                            _ => CampaignEdgeUse.AttackBonus
                        };
                        if (!UseCampaignEdge(prompt.Unit, use, new CampaignEdgeFacts
                        {
                            Window = attack.Physical.HasValue ? CampaignEdgeWindow.PhysicalAfterDice : CampaignEdgeWindow.AttackAfterDice,
                            OriginalRoll = selected.First + selected.Second, Hit = selected.Hit, WeaponAttack = !attack.Physical.HasValue,
                            Standstill = prompt.Unit.Movement == MovementMode.Standstill
                        }, out var effect)) return false;
                        work.EdgeUsed = true;
                        if (effect.Reroll)
                        {
                            var previous = work.Dice;
                            work.Dice = AttackResolution.RollAttack(attack, Method, CombatD6);
                            work.Rerolled = true;
                            LogReroll(prompt, previous, work.Dice);
                        }
                        else work.Dice[rollIndex] = AttackResolution.WithEdge(attack, attack.Physical.HasValue ? AttackMethod.Standard : Method,
                            selected, effect.AttackBonus, effect.NewCritical);
                        break;
                    case CombatReactionKind.EdgeCritical:
                    case CombatReactionKind.EdgeMotive:
                        bool motive = prompt.Kind == CombatReactionKind.EdgeMotive;
                        if (!UseCampaignEdge(prompt.Unit, motive ? CampaignEdgeUse.MotiveReroll : CampaignEdgeUse.CriticalReroll,
                            new CampaignEdgeFacts { Window = motive ? CampaignEdgeWindow.MotiveAfterDice : CampaignEdgeWindow.CriticalAfterDice,
                                OriginalRoll = damage.ReviewNaturalRoll }, out _)) return false;
                        damage.RerollCriticalReview();
                        break;
                }
            }
            if (prompt.Kind == CombatReactionKind.EdgeCritical && choice == 0 &&
                ChargesRemaining(prompt.Unit, PilotAbility.FloatLikeButterfly, butterflySpent) is var butterfly && butterfly > 0)
            {
                PendingCombatReaction = new CombatReaction(CombatReactionKind.CriticalButterfly, prompt.Unit,
                    new AttackDeclaration(null, prompt.Unit), butterfly, criticalRoll: prompt.CriticalRoll);
                return true;
            }
            if (prompt.Kind is CombatReactionKind.CriticalButterfly or CombatReactionKind.EdgeCritical or CombatReactionKind.EdgeMotive)
                damage.AdvanceCriticalReview();
            PendingCombatReaction = null;
            ContinueCombatReactions();
            return true;
        }

        private bool RequestCriticalReview()
        {
            while (damage.TryCriticalReview(out var unit, out var summary))
            {
                int charge = ChargesRemaining(unit, PilotAbility.FloatLikeButterfly, butterflySpent);
                bool motive = damage.ReviewMotive;
                var edge = motive ? CampaignEdgeUse.MotiveReroll : CampaignEdgeUse.CriticalReroll;
                if (CanUseCampaignEdge(unit, edge))
                {
                    PendingCombatReaction = new CombatReaction(motive ? CombatReactionKind.EdgeMotive : CombatReactionKind.EdgeCritical,
                        unit, new AttackDeclaration(null, unit), CampaignEdgeRemaining(unit), criticalRoll: summary);
                    return true;
                }
                if (!motive && charge > 0)
                {
                    PendingCombatReaction = new CombatReaction(CombatReactionKind.CriticalButterfly, unit,
                        new AttackDeclaration(null, unit), charge, criticalRoll: summary);
                    return true;
                }
                damage.AdvanceCriticalReview();
            }
            return false;
        }

        private bool RequestArrowDefense(CombatWork work)
        {
            if (work.ArtilleryResolved) return false;
            while (work.ArtilleryIndex < artillery.Count)
            {
                var order = artillery[work.ArtilleryIndex++];
                if (order.Attacker.Team != work.Side || order.Arrival != Number || !order.Shot.Profile.SupportsHoming) continue;
                var target = order.Shot.Homing ? order.GuidedTarget ??
                    roster.Units.FirstOrDefault(candidate => EligiblePaint(order, candidate)) : order.DirectTarget;
                int points = PointDefenseRemaining(target);
                if (points <= 0) continue;
                work.Arrow = order;
                PendingCombatReaction = new CombatReaction(CombatReactionKind.ArrowDefense, target, new AttackDeclaration(order.Attacker, target),
                    Math.Min(2, points), number: order.Shot.Number);
                return true;
            }
            return false;
        }

        private void SpendPointDefense(UnitState unit, int points)
        {
            pntSpent[unit] = pntSpent.GetValueOrDefault(unit) + points;
            Log($"{BattleDamage.Name(unit)} commits {points} PNT.",
                detail: $"Spent {pntSpent[unit]} points this turn. {PointDefenseRemaining(unit)} points remain.");
        }

        private static AttackDeclaration WithWeapon(AttackDeclaration attack, AttackPreview weapon) =>
            new(attack.Attacker, attack.Target, attack.Building, attack.Physical, weapon, attack.Overheat);

        private void LogReroll(CombatReaction prompt, AttackDice[] original, AttackDice[] result)
        {
            static string Describe(AttackDice[] dice) => string.Join(", ", dice.Select(roll =>
                $"{roll.First}+{roll.Second} vs {roll.TargetNumber} ({(Successful(roll) ? "success" : "failure")})"));
            Log($"{BattleDamage.Name(prompt.Unit)} uses {prompt.Kind}.",
                detail: $"Original {Describe(original)}. Replacement {Describe(result)}. Replacement stands.");
        }
    }
}
