using System;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicNavigationTests
    {
        [Test]
        public void RoutingUsesPhysicalRangeAndKeepsConnectorsAtTheirOriginalCoordinates()
        {
            var graph = new StrategicJumpGraph(new[] {
                Node("start",0,0), Node("one",30,0,true), Node("end",60,0),
                Node("coincident",30,0,true), Node("isolated",90.0000001,0) });
            Assert.That(graph.NodeCount, Is.EqualTo(5));
            Assert.That(graph.EdgeCount, Is.EqualTo(4));
            var route = graph.Find("start", "end");
            Assert.That(route.Jumps, Is.EqualTo(2));
            Assert.That(route.Nodes[1].Id, Is.EqualTo("coincident"));
            Assert.That(route.Distance, Is.EqualTo(60));
            Assert.That(route.Legs, Is.EqualTo(new[] { 30d, 30d }));
            Assert.That(graph.Connected(), Is.False);
            Assert.That(graph.Find("start", "isolated"), Is.Null);
            Assert.That(graph.Find("start", "end", world => !world.Connector), Is.Null);
            Assert.That(graph.Find("start", "start").Jumps, Is.Zero);
        }

        [Test]
        public void HopsPrecedeDistanceAndDistanceBreaksTiesDeterministically()
        {
            var graph = new StrategicJumpGraph(new[] {
                Node("start",0,0), Node("end", 50,0), Node("long",25,10), Node("short",25,4),
                Node("straight1",16,0), Node("straight2",34,0) });
            var route = graph.Find("start", "end");
            Assert.That(route.Jumps, Is.EqualTo(2));
            Assert.That(route.Nodes[1].Id, Is.EqualTo("short"));
            Assert.That(route.Distance, Is.EqualTo(2 * Math.Sqrt(641)).Within(1e-9));
        }

        [TestCase(0, 0, 0, 0, 0)]
        [TestCase(1, 200, 1, 0, 7)]
        [TestCase(4, 500, 1, 1, 28)]
        [TestCase(5, 600, 2, 1, 35)]
        public void QuotesPreserveScaleCoverageAndEachTravelConvention(int jumps, int gross, int h, int d, int days)
        {
            var quote = StrategicTransportation.Quote(jumps, 2, 30);
            Assert.That(quote, Is.EqualTo((gross, gross * .3m, gross * .7m, h, d, days)));
            Assert.That(StrategicTransportation.Quote(jumps, 3, 0, simplified: true).Gross, Is.EqualTo(jumps == 0 ? 0 : 900));
        }

        [Test]
        public void CampaignStartLockIsIndependentOfBrowsableDates()
        {
            var policy = new StrategicHistoryPolicy();
            Assert.That(policy.CanStart(30611231), Is.True);
            Assert.That(policy.CanStart(30620101), Is.False);
            Assert.That(StrategicDate.Valid(31521231), Is.True);
            policy.LatestCampaignStart = 31521231;
            Assert.That(policy.CanStart(31521231), Is.True);
        }

        private static StrategicSystem Node(string name, double x, double y, bool connector = false) =>
            new() { Id = name, Name = name, X = x, Y = y, Connector = connector };
    }
}
