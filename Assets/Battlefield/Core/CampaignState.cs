using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum CampaignCareer { Mercenary, Military }
    public enum CampaignActivityKind { Repair, Recovery, MarketRefresh, ContractProgress, HistoricalEvent }
    public enum CampaignEventKind { MonthOpened, Cash, ActivityCompleted, TravelDeparted, TravelArrived, Effect, Roll }

    // Month keys are YYYYMM. Days enter only when querying the read-only strategic atlas.
    public static class CampaignCalendar
    {
        public static bool Valid(int month) => month / 100 is >= 1 and <= 9999 && month % 100 is >= 1 and <= 12;
        public static int FirstDay(int month) => Valid(month) ? month * 100 + 1 : throw new ArgumentOutOfRangeException(nameof(month));

        public static int Add(int month, int months)
        {
            if (!Valid(month)) throw new ArgumentOutOfRangeException(nameof(month));
            var date = new DateTime(month / 100, month % 100, 1).AddMonths(months);
            return date.Year * 100 + date.Month;
        }
    }

    public struct CampaignPilot
    {
        public Guid Id;
        public string Name, Callsign, FactionBornId, AllegianceFactionId, Appearance;
        public int Skill;
    }

    public struct CampaignUnit
    {
        public Guid Id;
        public Guid? PilotId;
        public string VariantId, ModelId, PaintSchemeId, PaintAssetId;
    }

    public struct CampaignFactionStanding
    {
        public string FactionId;
        public int Reputation;
    }

    public struct CampaignMonthlyEntry
    {
        public string Id, Label, RelatedId;
        public int FirstMonth;
        public int? LastMonth;
        public long Amount;
    }

    public struct CampaignActivity
    {
        public string Id, Label, RelatedId;
        public CampaignActivityKind Kind;
        public int DueMonth, RepeatMonths;
    }

    public struct CampaignPendingAction
    {
        public string Id, Label, RelatedId;
    }

    public struct CampaignTravel
    {
        public string[] Route;
        public int DepartureMonth, ArrivalMonth, ContractScale;
        public long Cost;
    }

    public struct CampaignExtension
    {
        public string Id, Payload;
        public int Version;
    }

    public struct CampaignEvent
    {
        public string Id, Label, RelatedId;
        public int Month;
        public CampaignEventKind Kind;
        public long Amount;
        public int? Roll;
    }

    /// <summary>Portable campaign snapshot. IDs reference external content without embedding the catalog.</summary>
    public sealed class CampaignState
    {
        public Guid Id;
        public long Revision, Treasury;
        public int Month, Scale = 1, GeneralReputation = 1;
        public uint RandomState;
        public CampaignCareer Career;
        public string CompanyName, AllegianceFactionId, LocationSystemId;
        public Guid? CommanderId;
        public CampaignTravel? Travel;
        public CampaignPilot[] Pilots = Array.Empty<CampaignPilot>();
        public CampaignUnit[] Units = Array.Empty<CampaignUnit>();
        public CampaignFactionStanding[] FactionReputation = Array.Empty<CampaignFactionStanding>();
        public CampaignMonthlyEntry[] MonthlyEntries = Array.Empty<CampaignMonthlyEntry>();
        public CampaignActivity[] Activities = Array.Empty<CampaignActivity>();
        public CampaignPendingAction[] PendingActions = Array.Empty<CampaignPendingAction>();
        public CampaignEvent[] History = Array.Empty<CampaignEvent>();
        // Later systems own their record schema. The calendar preserves each versioned payload verbatim.
        public CampaignExtension[] Extensions = Array.Empty<CampaignExtension>();

        public CampaignState Copy()
        {
            var copy = (CampaignState)MemberwiseClone();
            if (Travel is CampaignTravel travel)
            {
                travel.Route = (string[])travel.Route.Clone();
                copy.Travel = travel;
            }
            copy.Pilots = (CampaignPilot[])Pilots.Clone();
            copy.Units = (CampaignUnit[])Units.Clone();
            copy.FactionReputation = (CampaignFactionStanding[])FactionReputation.Clone();
            copy.MonthlyEntries = (CampaignMonthlyEntry[])MonthlyEntries.Clone();
            copy.Activities = (CampaignActivity[])Activities.Clone();
            copy.PendingActions = (CampaignPendingAction[])PendingActions.Clone();
            copy.History = (CampaignEvent[])History.Clone();
            copy.Extensions = (CampaignExtension[])Extensions.Clone();
            return copy;
        }

        public void Validate()
        {
            if (Id == Guid.Empty || Revision < 0 || Treasury < 0 || RandomState == 0 || !CampaignCalendar.Valid(Month) ||
                Scale is < 1 or > 3 || !Enum.IsDefined(typeof(CampaignCareer), Career) ||
                string.IsNullOrWhiteSpace(CompanyName) || string.IsNullOrWhiteSpace(LocationSystemId))
                throw new ArgumentException("Invalid campaign identity, calendar, treasury or seed.");
            var pilots = OwnedIds(Pilots, row => row.Id, "pilot");
            OwnedIds(Units, row => row.Id, "unit");
            var assignments = new HashSet<Guid>();
            if (CommanderId is Guid commander && !pilots.Contains(commander) ||
                Pilots.Any(row => string.IsNullOrWhiteSpace(row.Name) || row.Skill is < 0 or > 7) ||
                Units.Any(row => string.IsNullOrWhiteSpace(row.VariantId) ||
                    row.PilotId is Guid pilot && (!pilots.Contains(pilot) || !assignments.Add(pilot))))
                throw new ArgumentException("Invalid pilot, commander or unit assignment.");
            Keys(FactionReputation, row => row.FactionId);
            Keys(MonthlyEntries, row => row.Id);
            Keys(Activities, row => row.Id);
            Keys(PendingActions, row => row.Id);
            Keys(History, row => row.Id);
            Keys(Extensions, row => row.Id);
            if (MonthlyEntries.Any(row => string.IsNullOrWhiteSpace(row.Label) || row.Amount == 0 ||
                    !CampaignCalendar.Valid(row.FirstMonth) || row.LastMonth is int end &&
                    (!CampaignCalendar.Valid(end) || end < row.FirstMonth)) ||
                Activities.Any(row => string.IsNullOrWhiteSpace(row.Label) || !CampaignCalendar.Valid(row.DueMonth) ||
                    row.DueMonth <= Month || row.RepeatMonths < 0 || !Enum.IsDefined(typeof(CampaignActivityKind), row.Kind)) ||
                PendingActions.Any(row => string.IsNullOrWhiteSpace(row.Label)) ||
                Extensions.Any(row => row.Version <= 0 || row.Payload == null))
                throw new ArgumentException("Invalid campaign obligations, activities or extension data.");

            int last = 0;
            foreach (var item in History)
            {
                if (!CampaignCalendar.Valid(item.Month) || item.Month < last || item.Month > Month ||
                    string.IsNullOrWhiteSpace(item.Label) || !Enum.IsDefined(typeof(CampaignEventKind), item.Kind))
                    throw new ArgumentException("Invalid or out-of-order campaign history.");
                last = item.Month;
            }
            if (Travel is CampaignTravel travel) ValidateTravel(travel);
        }

        private void ValidateTravel(CampaignTravel travel)
        {
            if (travel.Route == null || travel.Route.Length < 5 || travel.Route[0] != LocationSystemId ||
                travel.Route.Any(string.IsNullOrWhiteSpace) ||
                travel.Route.Distinct(StringComparer.Ordinal).Count() != travel.Route.Length ||
                !CampaignCalendar.Valid(travel.DepartureMonth) || travel.DepartureMonth > Month ||
                !CampaignCalendar.Valid(travel.ArrivalMonth) || travel.ArrivalMonth <= Month ||
                travel.ContractScale is < 1 or > 3)
                throw new ArgumentException("Invalid pending campaign travel.");
            var quote = StrategicTransportation.Quote(travel.Route.Length - 1, travel.ContractScale, 0);
            if (travel.ArrivalMonth != CampaignCalendar.Add(travel.DepartureMonth, quote.DraconisMonths) ||
                travel.Cost != quote.Gross * CampaignCalendarEngine.CbillsPerSupportPoint)
                throw new ArgumentException("Pending campaign travel does not match its booked schedule or cost.");
        }

        private static HashSet<Guid> OwnedIds<T>(T[] rows, Func<T, Guid> key, string name)
        {
            if (rows == null) throw new ArgumentException($"Missing campaign {name} roster.");
            var ids = new HashSet<Guid>();
            foreach (var row in rows)
                if (key(row) == Guid.Empty || !ids.Add(key(row)))
                    throw new ArgumentException($"Invalid or duplicate campaign {name} ID.");
            return ids;
        }

        private static void Keys<T>(T[] rows, Func<T, string> key)
        {
            if (rows == null) throw new ArgumentException("Missing campaign records.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
                if (string.IsNullOrWhiteSpace(key(row)) || !ids.Add(key(row)))
                    throw new ArgumentException("Invalid or duplicate campaign record ID.");
        }
    }
}
