using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PilotEditorView
    {
        private sealed class PilotState
        {
            internal (string Name, string Callsign, string Origin, string Culture) Identity;
            internal (int Skill, ArmyOfficer Officer, bool PortraitEdited) Training;
            internal AbilityTag[] Abilities;
            internal CommandAbility[] Commands;
            internal PortraitLayerChoice[] Parts;

            internal static bool Same(PilotState a, PilotState b) => a.Identity == b.Identity &&
                a.Training == b.Training && a.Abilities.SequenceEqual(b.Abilities) &&
                a.Commands.SequenceEqual(b.Commands) && a.Parts.SequenceEqual(b.Parts);
        }

        private readonly EditorHistory<PilotState> pilotHistory = new(PilotState.Same);
        private bool restoringPilot;

        private PilotState CapturePilot() => new()
        {
            Identity = (name.text, callsign.text, origin.text, cultureId),
            Training = (selectedSkill, officer, portraitEdited),
            Abilities = abilities.ToArray(),
            Commands = commands.OrderBy(value => value).ToArray(),
            Parts = (PortraitLayerChoice[])parts.Clone()
        };

        private void TrackPilot(bool endText = false)
        {
            if (!restoringPilot && IsOpen && (endText || !EditorHistoryInput.Typing))
                pilotHistory.Record(CapturePilot());
        }

        internal void StepHistory(bool forward)
        {
            if (!IsOpen || EditorHistoryInput.Typing) return;
            pilotHistory.Step(forward, state =>
            {
                restoringPilot = true;
                try
                {
                    ClosePopup();
                    var text = state.Identity;
                    name.SetTextWithoutNotify(text.Name);
                    callsign.SetTextWithoutNotify(text.Callsign);
                    origin.SetTextWithoutNotify(text.Origin);
                    cultureId = text.Culture;
                    (selectedSkill, officer, portraitEdited) = state.Training;
                    parts = (PortraitLayerChoice[])state.Parts.Clone();
                    abilities.Clear();
                    abilities.AddRange(state.Abilities);
                    commands.Clear();
                    commands.UnionWith(state.Commands);
                    warning.text = "";
                    Refresh();
                    return true;
                }
                finally { restoringPilot = false; }
            });
        }
    }
}
