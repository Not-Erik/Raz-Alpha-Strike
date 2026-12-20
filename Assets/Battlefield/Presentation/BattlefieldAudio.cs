using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private TacticalAudio tacticalAudio;
        private BattleTurn audioTurn;
        private int playedBattleSetups;
        private readonly Dictionary<UnitState, (UnitReadout Readout, ElectronicMode Mode, UnitState Carrier, int Cargo)> audioUnits = new();
        private readonly Dictionary<BattlefieldStructure, int> audioStructures = new();
        private readonly Dictionary<string, ObjectiveStatus> audioObjectives = new();
        private float audioNextUpdate;
        private TurnPhase audioPhase;
        private BattleConclusion audioConclusion;

        private void ConfigureTacticalAudio()
        {
            tacticalAudio = TacticalAudio.Create(transform);
            if (tacticalAudio == null) return;
            tacticalAudio.Settings = () => settings;
            tacticalAudio.MenuSoundtrack = () => editingPreview || hud.UsesMenuSoundtrack ||
                playedBattleSetups <= 1 && audioTurn is { Number: 1, Phase: TurnPhase.Movement, CombatResults: { Count: 0 } } ||
                audioTurn == null || audioTurn.Conclusion != BattleConclusion.Ongoing;
            tacticalAudio.SuspendSoundtrack = () => headlessTask != null ||
                visualAutomation?.Status == AutomatedBattleStatus.Paused;
            tacticalAudio.Accelerating = () => headlessTask != null || visualAutomation?.Status == AutomatedBattleStatus.Paused ||
                animation.Speed is PlaybackSpeed.Double or PlaybackSpeed.Quadruple;
            animation.Audio = tacticalAudio;
        }

        private void AttachBattleAudio()
        {
            if (tacticalAudio == null || editingPreview) return;
            audioTurn = units.Turn;
            playedBattleSetups++;
            audioPhase = audioTurn.Phase;
            audioConclusion = audioTurn.Conclusion;
            foreach (var building in map.Buildings) audioStructures[building] = building.Cf;
            foreach (var bridge in map.Bridges) audioStructures[bridge] = bridge.Cf;
            audioTurn.AttackResolved += PlayAttackAudio;
            audioTurn.ArtilleryLaunched += PlayArtilleryAudio;
            audioTurn.ArtilleryImpact += PlayArtilleryImpactAudio;
            audioTurn.DamageAllocated += PlayDamageAudio;
            audioTurn.UnitDestroyed += PlayDestructionAudio;
            audioTurn.BuildingChanged += PlayStructureAudio;
            audioTurn.BridgeChanged += PlayStructureAudio;
            if (audioTurn.Mission is { } mission) mission.ScanStarted += PlayScanAudio;
            RefreshAudioState(false);
        }

        private void DetachBattleAudio()
        {
            if (audioTurn != null)
            {
                audioTurn.AttackResolved -= PlayAttackAudio;
                audioTurn.ArtilleryLaunched -= PlayArtilleryAudio;
                audioTurn.ArtilleryImpact -= PlayArtilleryImpactAudio;
                audioTurn.DamageAllocated -= PlayDamageAudio;
                audioTurn.UnitDestroyed -= PlayDestructionAudio;
                audioTurn.BuildingChanged -= PlayStructureAudio;
                audioTurn.BridgeChanged -= PlayStructureAudio;
                if (audioTurn.Mission is { } mission) mission.ScanStarted -= PlayScanAudio;
                audioTurn = null;
            }
            tacticalAudio?.StopEffects();
            audioUnits.Clear();
            audioStructures.Clear();
            audioObjectives.Clear();
        }

        private Vector3 AudioPoint(Hex point) => transform.TransformPoint(MovementOverlay.Position(map, point, ElevationStep));
        private Vector3 AudioPoint(UnitState unit) => units.Find(unit)?.FocusPoint ?? AudioPoint(unit.Position);

        private void PlayAttackAudio(AttackResult result) =>
            tacticalAudio.Play(TacticalAudio.AttackCue(result.Declaration), AudioPoint(result.Declaration.Attacker));
        private void PlayArtilleryAudio(UnitState unit, Hex point, bool missile) => tacticalAudio.Play(
            missile ? "sfx.combat.fire.artillery_rocket" : "sfx.combat.fire.artillery_cannon", AudioPoint(unit));
        private void PlayArtilleryImpactAudio(Hex point, int radius) =>
            tacticalAudio.Play("sfx.combat.destruction.explosion", AudioPoint(point), .72f);
        private void PlayDestructionAudio(UnitState unit) =>
            tacticalAudio.Play("sfx.combat.destruction.explosion", AudioPoint(unit));
        private void PlayScanAudio(UnitState unit)
        {
            if (unit.Team != AiSide) tacticalAudio.Play("sfx.mechanical.scan", AudioPoint(unit));
        }
        private void PlayStructureAudio(BattlefieldStructure structure)
        {
            if (audioStructures.TryGetValue(structure, out int previous) && previous > structure.Cf)
                tacticalAudio.Play(structure.Collapsed ? "sfx.combat.destruction.building_collapse" : "sfx.combat.hit.building",
                    AudioPoint(structure.Footprint[0]));
            audioStructures[structure] = structure.Cf;
        }

        private void PlayDamageAudio(UnitState unit, int armor, int structure)
        {
            var position = AudioPoint(unit);
            if (unit.Definition.Profile?.Kind == UnitKind.ConventionalInfantry)
            {
                tacticalAudio.Play("sfx.combat.hit.biological", position);
                return;
            }
            if (armor > 0) tacticalAudio.Play("sfx.combat.hit.armor", position);
            if (structure > 0) tacticalAudio.Play("sfx.combat.hit.structure", position);
        }

        private void LateUpdate()
        {
            if (audioTurn == null || Time.unscaledTime < audioNextUpdate) return;
            audioNextUpdate = Time.unscaledTime + .14f;
            RefreshAudioState(true);
        }

        private void RefreshAudioState(bool play)
        {
            if (play && audioTurn.Phase != audioPhase && headlessTask == null)
                tacticalAudio.Play("sfx.mission.phase_change");
            audioPhase = audioTurn.Phase;
            if (play && audioTurn.Conclusion != audioConclusion && headlessTask == null)
                tacticalAudio.Play(audioTurn.Conclusion == BattleConclusion.Draw ? "sfx.ui.notification" :
                    (audioTurn.Conclusion == BattleConclusion.AlliedVictory) == (AiSide == Team.Enemy)
                        ? "sfx.mission.victory" : "sfx.mission.defeat");
            audioConclusion = audioTurn.Conclusion;
            foreach (var unit in audioTurn.CheckpointUnits)
            {
                var readout = unit.Readout;
                var mode = unit.ElectronicMode;
                var carrier = unit.Carrier;
                int cargo = audioTurn.Mission?.CargoOn(unit) ?? 0;
                if (play && !unit.IsDestroyed && audioUnits.TryGetValue(unit, out var previous))
                {
                    var position = AudioPoint(unit);
                    var old = previous.Readout;
                    if (readout.Heat != old.Heat)
                    {
                        if (readout.Heat == HeatStage.Shutdown) tacticalAudio.Play("sfx.mechanical.shutdown", position);
                        else if (old.Heat == HeatStage.Shutdown) tacticalAudio.Play("sfx.mechanical.startup", position);
                        else if (readout.Heat > old.Heat) tacticalAudio.Play("sfx.mechanical.overheating", position);
                    }
                    if (readout.Received(CriticalKind.Engine) > old.Received(CriticalKind.Engine) ||
                        readout.Received(CriticalKind.FireControl) > old.Received(CriticalKind.FireControl) ||
                        readout.Received(CriticalKind.Movement) > old.Received(CriticalKind.Movement) ||
                        readout.Received(CriticalKind.Weapon) > old.Received(CriticalKind.Weapon))
                        tacticalAudio.Play("sfx.mechanical.critical_hit", position);
                    if (mode != previous.Mode) tacticalAudio.Play("sfx.mechanical.ecm_eccm", position);
                    if (carrier != previous.Carrier || cargo != previous.Cargo) tacticalAudio.Play("sfx.mechanical.cargo", position);
                }
                audioUnits[unit] = (readout, mode, carrier, cargo);
            }
            if (audioTurn.Mission is not { } mission) return;
            foreach (var objective in mission.VisibleObjectives(AiSide == Team.Enemy ? Team.Allied : Team.Enemy))
            {
                if (play && headlessTask == null && audioObjectives.TryGetValue(objective.Id, out var old) &&
                    old != objective.Status && objective.Status != ObjectiveStatus.Pending)
                    tacticalAudio.Play(objective.Status == ObjectiveStatus.Complete ? "sfx.mission.objective_completed" : "sfx.mission.objective_failed");
                audioObjectives[objective.Id] = objective.Status;
            }
        }
    }
}
