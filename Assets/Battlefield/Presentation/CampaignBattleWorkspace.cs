using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignBattleWorkspace
    {
        private readonly CampaignFileStore campaign;
        private readonly BattleSaveStore files;
        internal readonly Guid Company;
        internal readonly string Track;
        internal readonly uint Seed;
        internal readonly Guid[] Deployment;
        internal readonly StrategicAtlas Atlas;

        internal CampaignBattleWorkspace(CampaignFileStore campaign, CampaignState state, ContractTrack track, StrategicAtlas atlas,
            string checkpointFolder = null)
        {
            (this.campaign, Company, Track, Seed, Deployment, Atlas) =
                (campaign, state.Id, track.Id, (uint)track.Seed, (Guid[])track.Deployment.Clone(), atlas);
            files = new BattleSaveStore(checkpointFolder ?? Path.Combine(Application.persistentDataPath, "CampaignBattles", Company.ToString("N")));
        }

        internal CampaignFileStore Campaign => campaign;
        internal CampaignState State() => campaign.Load(Company);
        internal bool HasCheckpoint => files.Revision(Track) != null;

        internal void EnsureCurrent()
        {
            var current = CampaignContracts.Next(CampaignContracts.Current(State()));
            if (current?.Id != Track || current.Seed != Seed || current.Deployment == null ||
                !current.Deployment.SequenceEqual(Deployment)) throw new InvalidOperationException("This campaign track has already been settled or changed.");
        }

        internal JObject Load()
        {
            EnsureCurrent();
            if (!HasCheckpoint) return null;
            var entry = files.Load(Track);
            if ((string)entry["campaign"] != Company.ToString("N") || (string)entry["track"] != Track ||
                (uint?)entry["campaignSeed"] != Seed) throw new InvalidDataException("The tactical save belongs to a different campaign track.");
            return entry;
        }

        internal CampaignBattleReport ReadResult() => Result(Load());

        internal CampaignBattleReport Result(JObject entry)
        {
            var result = entry?["campaignResult"]?.ToObject<CampaignBattleReport>();
            if (result == null) return null;
            if (result.Track != Track || result.Seed != Seed || result.Roster == null || result.Salvage == null || result.Scoring == null ||
                !result.Roster.Select(row => row.Unit).SequenceEqual(Deployment) || result.Conclusion == BattleConclusion.Ongoing)
                throw new InvalidDataException("The campaign result does not match the prepared track.");
            return result;
        }

        internal void Checkpoint(JObject entry)
        {
            EnsureCurrent();
            string revision = files.Revision(Track);
            if (revision != null && files.Load(Track)["campaignResult"] != null)
                throw new InvalidOperationException("This battle already has a finalized result.");
            entry["campaign"] = Company.ToString("N");
            entry["track"] = Track;
            entry["campaignSeed"] = Seed;
            files.Save(Track, entry, revision);
        }

        internal CampaignBattleReport Complete(BattleTurn turn, ArmyBattleForce allied)
        {
            var result = Result(Load());
            if (result != null) return result;
            result = CampaignBattleReport.Capture(turn, Track, Seed, Deployment, allied);
            Checkpoint(new JObject { ["campaignResult"] = JObject.FromObject(result) });
            return result;
        }
    }
}
