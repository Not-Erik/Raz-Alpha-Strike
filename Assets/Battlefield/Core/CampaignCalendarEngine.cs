using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public interface ICampaignMonthlyRule
    {
        string Id { get; }
        void Project(CampaignMonthContext month);
    }

    public interface ICampaignTravelFunding : ICampaignMonthlyRule
    {
        void ProjectFare(CampaignMonthContext transaction, long cost, string destinationId);
    }

    // Financial details belong only to the projection. No new postings or persisted fields.
    public readonly struct CampaignMaintenance
    {
        public readonly int EquipmentCount, PilotCount, Percent;
        public readonly long EquipmentEpv, PilotEpv, EquipmentCost, PilotCost;
        public long Cost => checked((EquipmentCost + PilotCost) * Percent) / 100;

        public CampaignMaintenance(int equipment, int pilots, long equipmentEpv, long pilotEpv,
            long equipmentCost, long pilotCost, int percent)
        {
            (EquipmentCount, PilotCount, EquipmentEpv, PilotEpv) = (equipment, pilots, equipmentEpv, pilotEpv);
            (EquipmentCost, PilotCost, Percent) = (equipmentCost, pilotCost, percent);
        }
    }

    public sealed class CampaignTransition
    {
        internal CampaignState Result { get; }
        public Guid CampaignId => Result.Id;
        public long ExpectedRevision { get; }
        public int FromMonth { get; }
        public int ToMonth => Result.Month;
        public long StartingBalance { get; }
        public long Income { get; }
        public long Expenses { get; }
        public CampaignMaintenance? Maintenance { get; }
        public long MaintenancePaid { get; }
        public long InstallmentDue { get; }
        public long InstallmentPaid { get; }
        public long ProjectedBalance => Result.Treasury;
        public string ProjectedLocation => Result.LocationSystemId;
        public CampaignTravel? ProjectedTravel
        {
            get
            {
                if (Result.Travel is not CampaignTravel travel) return null;
                travel.Route = (string[])travel.Route.Clone();
                return travel;
            }
        }
        public IReadOnlyList<CampaignEvent> Events { get; }
        public IReadOnlyList<string> Blockers { get; }
        public bool CanConfirm => Blockers.Count == 0;
        public CampaignState Snapshot() => Result.Copy();

        internal CampaignTransition(CampaignState original, CampaignState result, CampaignMonthContext context)
        {
            (ExpectedRevision, FromMonth, StartingBalance, Result) =
                (original.Revision, original.Month, original.Treasury, result.Copy());
            Income = context.Income;
            Expenses = context.Expenses;
            Maintenance = context.Maintenance;
            MaintenancePaid = context.MaintenancePaid;
            InstallmentDue = context.InstallmentDue;
            InstallmentPaid = context.InstallmentPaid;
            Events = Array.AsReadOnly(context.Events.ToArray());
            Blockers = Array.AsReadOnly(context.Blockers.ToArray());
        }
    }

    /// <summary>Projection-only effects. Modules should keep all persistent changes in this context.</summary>
    public sealed class CampaignMonthContext
    {
        private readonly CampaignState projected;
        private readonly HashSet<(string Scope, string Key)> used = new();
        private string scope = "";
        internal readonly List<CampaignEvent> Events = new();
        internal readonly List<string> Blockers = new();
        internal long Income { get; private set; }
        internal long Expenses { get; private set; }
        public int Month => projected.Month;
        public long ProjectedBalance => projected.Treasury;
        public long ProjectedIncome => Income;
        public CampaignMaintenance? Maintenance { get; set; }
        public long MaintenancePaid { get; set; }
        public long InstallmentDue { get; set; }
        public long InstallmentPaid { get; set; }
        public IReadOnlyList<CampaignActivity> Completed { get; }

        internal CampaignMonthContext(CampaignState projected, CampaignActivity[] completed)
        {
            this.projected = projected;
            Completed = Array.AsReadOnly(completed);
        }

        public CampaignState Snapshot() => projected.Copy();

        internal void Apply(ICampaignMonthlyRule rule)
        {
            scope = rule.Id;
            rule.Project(this);
        }

        public void ApplyModule(ICampaignMonthlyRule rule)
        {
            string previous = scope;
            try { Apply(rule); }
            finally { scope = previous; }
        }

        internal void ApplyFare(ICampaignTravelFunding funding, long cost, string destinationId)
        {
            scope = funding.Id;
            funding.ProjectFare(this, cost, destinationId);
            scope = "";
        }

        public void Post(string key, string label, long amount, string relatedId = null)
        {
            if (amount == 0) throw new ArgumentOutOfRangeException(nameof(amount));
            Add(key, label, CampaignEventKind.Cash, relatedId, amount);
            checked
            {
                if (amount > 0) Income += amount;
                else Expenses -= amount;
                projected.Treasury += amount;
            }
        }

        public void Record(string key, string label, string relatedId = null) =>
            Add(key, label, CampaignEventKind.Effect, relatedId);

        public int Roll(string key, string label, int sides)
        {
            if (sides < 2) throw new ArgumentOutOfRangeException(nameof(sides));
            uint value = projected.RandomState;
            uint range = (uint)sides;
            uint bound = uint.MaxValue - uint.MaxValue % range;
            do
            {
                value ^= value << 13;
                value ^= value >> 17;
                value ^= value << 5;
            } while (value > bound);
            int roll = (int)((value - 1) % range) + 1;
            Add(key, label, CampaignEventKind.Roll, roll: roll);
            projected.RandomState = value;
            return roll;
        }

        public void RequireResolution(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A campaign blocker needs a reason.");
            if (!Blockers.Contains(reason)) Blockers.Add(reason);
        }

        public void SetScale(int scale) => projected.Scale = scale is >= 1 and <= 3 ? scale :
            throw new ArgumentOutOfRangeException(nameof(scale));

        public void SetCareer(CampaignCareer career, string faction)
        {
            if (!Enum.IsDefined(typeof(CampaignCareer), career) || string.IsNullOrWhiteSpace(faction))
                throw new ArgumentException("A career requires an eligible affiliation.");
            projected.Career = career;
            projected.AllegianceFactionId = faction;
        }

        public void SetRoster(CampaignUnit[] units, CampaignPilot[] pilots)
        {
            projected.Units = (CampaignUnit[])units.Clone();
            projected.Pilots = (CampaignPilot[])pilots.Clone();
        }

        public void ChangeReputation(int general, string factionId = null, int faction = 0)
        {
            projected.GeneralReputation = checked(projected.GeneralReputation + general);
            if (factionId == null || faction == 0) return;
            int previous = projected.FactionReputation.FirstOrDefault(row => row.FactionId == factionId).Reputation;
            projected.FactionReputation = projected.FactionReputation.Where(row => row.FactionId != factionId)
                .Append(new CampaignFactionStanding { FactionId = factionId, Reputation = checked(previous + faction) })
                .OrderBy(row => row.FactionId, StringComparer.Ordinal).ToArray();
        }

        public void ScheduleActivity(CampaignActivity activity)
        {
            if (string.IsNullOrWhiteSpace(activity.Id) || !CampaignCalendar.Valid(activity.DueMonth) || activity.DueMonth <= Month ||
                projected.Activities.Any(row => row.Id == activity.Id)) throw new ArgumentException("Invalid or duplicate campaign activity.");
            projected.Activities = projected.Activities.Append(activity).ToArray();
        }

        public void ResolveAction(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A campaign action needs its stable ID.");
            projected.PendingActions = projected.PendingActions.Where(action => action.Id != id).ToArray();
        }

        public void QueueAction(CampaignPendingAction action)
        {
            if (string.IsNullOrWhiteSpace(action.Id) || string.IsNullOrWhiteSpace(action.Label) ||
                projected.PendingActions.Any(row => row.Id == action.Id))
                throw new ArgumentException("Missing or duplicate pending action.");
            projected.PendingActions = projected.PendingActions.Append(action).ToArray();
        }

        public void SetExtension(string schemaKey, int version, string payload)
        {
            if (string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(schemaKey) ||
                schemaKey.Contains("/") || version < 1 || payload == null)
                throw new ArgumentException("Invalid monthly extension record.");
            string id = $"{scope}/{schemaKey}";
            var row = new CampaignExtension { Id = id, Version = version, Payload = payload };
            projected.Extensions = projected.Extensions.Where(item => item.Id != id).Append(row)
                .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        }

        internal void Add(string key, string label, CampaignEventKind kind, string related = null, long amount = 0, int? roll = null)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(label) || !used.Add((scope, key)))
                throw new ArgumentException($"Missing or duplicate monthly effect '{scope}/{key}'.");
            Events.Add(new CampaignEvent
            {
                Id = FormattableString.Invariant($"{projected.Revision}/{Events.Count}"),
                Month = Month, Kind = kind, Label = label, RelatedId = related, Amount = amount, Roll = roll
            });
        }
    }

    public sealed class CampaignCalendarEngine
    {
        public const long CbillsPerSupportPoint = 10_000;
        private readonly ICampaignMonthlyRule[] rules;
        private readonly ICampaignTravelFunding funding;

        public CampaignCalendarEngine(IEnumerable<ICampaignMonthlyRule> rules = null, ICampaignTravelFunding funding = null)
        {
            this.rules = (rules ?? Array.Empty<ICampaignMonthlyRule>()).ToArray();
            this.funding = funding;
            if (this.rules.Any(rule => rule == null || string.IsNullOrWhiteSpace(rule.Id) || rule.Id.Contains("/")) ||
                this.rules.Select(rule => rule.Id).Distinct(StringComparer.Ordinal).Count() != this.rules.Length)
                throw new ArgumentException("Campaign rule IDs must be unique and must not contain '/'.", nameof(rules));
            Array.Sort(this.rules, (a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        public CampaignTransition PreviewAdvance(CampaignState state)
        {
            var next = Begin(state);
            next.Month = CampaignCalendar.Add(state.Month, 1);
            var due = state.Activities.Where(row => row.DueMonth == next.Month)
                .OrderBy(row => row.Id, StringComparer.Ordinal).ToArray();
            var context = new CampaignMonthContext(next, due);
            BlockPending(state, context);
            context.Add("open", "Month opened", CampaignEventKind.MonthOpened);
            foreach (var item in state.MonthlyEntries.OrderBy(row => row.Id, StringComparer.Ordinal))
                if (item.FirstMonth <= next.Month && (!item.LastMonth.HasValue || item.LastMonth >= next.Month))
                    context.Post("monthly/" + item.Id, item.Label, item.Amount, item.RelatedId);
            next.Activities = state.Activities.Where(row => row.DueMonth != next.Month)
                .Concat(due.Where(row => row.RepeatMonths > 0).Select(Repeat))
                .OrderBy(row => row.Id, StringComparer.Ordinal).ToArray();
            foreach (var activity in due)
                context.Add("activity/" + activity.Id, activity.Label, CampaignEventKind.ActivityCompleted, activity.RelatedId);
            if (next.Travel is CampaignTravel travel && travel.ArrivalMonth == next.Month)
                Arrive(next, travel.Route[^1], context);
            foreach (var rule in rules) context.Apply(rule);
            return Finish(state, next, context);
        }

        public CampaignTransition PreviewAction(CampaignState state, ICampaignMonthlyRule action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            var next = Begin(state);
            var context = new CampaignMonthContext(next, Array.Empty<CampaignActivity>());
            context.Apply(action);
            return Finish(state, next, context);
        }

        public CampaignTransition PreviewTravel(CampaignState state, StrategicJumpGraph graph, string destinationId, int contractScale)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (contractScale is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(contractScale));
            var next = Begin(state);
            var context = new CampaignMonthContext(next, Array.Empty<CampaignActivity>());
            BlockPending(state, context);
            if (state.Travel.HasValue) context.RequireResolution("Finish the scheduled trip before changing destination.");
            else
            {
                int date = CampaignCalendar.FirstDay(state.Month);
                var route = graph.Find(state.LocationSystemId, destinationId, system => system.Connector ||
                    system.Ownership(date).State != StrategicOwnership.Undiscovered);
                if (route == null || route.Nodes[0].Connector || route.Nodes[^1].Connector ||
                    route.Legs.Any(distance => distance <= 0 || distance > StrategicJumpGraph.StandardRange))
                    context.RequireResolution("No 30-LY route between the selected named systems at this date.");
                else if (route.Jumps == 0) context.RequireResolution("The company is already at the destination.");
                else
                {
                    var quote = StrategicTransportation.Quote(route.Jumps, contractScale, 0);
                    long cost = quote.Gross * CbillsPerSupportPoint;
                    if (funding == null) context.Post("transport", "Transportation", -cost, destinationId);
                    else context.ApplyFare(funding, cost, destinationId);
                    context.Add("departure", "Trip booked", CampaignEventKind.TravelDeparted, destinationId);
                    if (quote.DraconisMonths == 0) Arrive(next, destinationId, context);
                    else next.Travel = new CampaignTravel
                    {
                        Route = route.Nodes.Select(node => node.Id).ToArray(), Cost = cost, ContractScale = contractScale,
                        DepartureMonth = state.Month,
                        ArrivalMonth = CampaignCalendar.Add(state.Month, quote.DraconisMonths)
                    };
                }
            }
            return Finish(state, next, context);
        }

        private static CampaignState Begin(CampaignState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.Validate();
            var next = state.Copy();
            next.Revision = checked(state.Revision + 1);
            return next;
        }

        private static CampaignActivity Repeat(CampaignActivity activity)
        {
            activity.DueMonth = CampaignCalendar.Add(activity.DueMonth, activity.RepeatMonths);
            return activity;
        }

        private static void BlockPending(CampaignState state, CampaignMonthContext context)
        {
            foreach (var action in state.PendingActions.OrderBy(row => row.Id, StringComparer.Ordinal))
                context.RequireResolution($"Pending: {action.Label} [{action.Id}]");
        }

        private static void Arrive(CampaignState next, string destination, CampaignMonthContext context)
        {
            next.LocationSystemId = destination;
            next.Travel = null;
            context.Add("arrival", "Arrived at destination", CampaignEventKind.TravelArrived, destination);
        }

        private static CampaignTransition Finish(CampaignState original, CampaignState next, CampaignMonthContext context)
        {
            if (next.Treasury < 0) context.RequireResolution("Projected expenses exceed available funds.");
            next.History = next.History.Concat(context.Events).ToArray();
            if (context.Blockers.Count == 0) next.Validate();
            return new CampaignTransition(original, next, context);
        }
    }

    public interface ICampaignRepository
    {
        CampaignState Load(Guid id);
        bool TryCommit(long expectedRevision, CampaignState state);
    }

    public sealed class CampaignSession
    {
        private readonly ICampaignRepository repository;
        private readonly CampaignCalendarEngine calendar;
        private readonly object gate = new();
        private volatile CampaignState state;

        public CampaignSession(ICampaignRepository repository, Guid id, CampaignCalendarEngine calendar = null)
        {
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            this.calendar = calendar ?? new CampaignCalendarEngine();
            state = repository.Load(id);
        }

        public CampaignState Snapshot() => state.Copy();
        public CampaignTransition PreviewAdvance() => calendar.PreviewAdvance(state);
        public CampaignTransition PreviewAction(ICampaignMonthlyRule action) => calendar.PreviewAction(state, action);
        public CampaignTransition PreviewTravel(StrategicJumpGraph graph, string destinationId, int contractScale) =>
            calendar.PreviewTravel(state, graph, destinationId, contractScale);

        public void Reload()
        {
            lock (gate) state = repository.Load(state.Id);
        }

        public bool Confirm(CampaignTransition preview)
        {
            lock (gate)
            {
                if (preview == null || !preview.CanConfirm || preview.CampaignId != state.Id ||
                    preview.FromMonth != state.Month || preview.ExpectedRevision != state.Revision ||
                    !repository.TryCommit(state.Revision, preview.Result.Copy())) return false;
                state = preview.Result.Copy();
                return true;
            }
        }
    }
}
