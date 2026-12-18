using System;
using System.IO;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class LocalUnitDatabaseTests
    {
        [Test]
        public void CatalogProfilesKeepVariantIdentityAndShareModels()
        {
            const string rows =
                "{\"id\":\"unit-a\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3061,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-A\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":33,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":5,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"0*\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":14,\"primary\":true},{\"mode\":\"j\",\"inches\":6}]," +
                "\"simulationAbilities\":[\"JMPW1\",\"ART-AIS2\",\"FAKE\"],\"unsupportedAbilities\":[\"FAKE\"]}";
            string source = "[" + rows + "," + rows.Replace("unit-a", "unit-b") + "]";
            var database = Read(source);
            Assert.That(database.TryCreateDefinition("unit-a", 5, out var unit, out var reason), Is.True, reason);
            Assert.That(unit.Id, Is.EqualTo("unit-a"));
            Assert.That(unit.DisplayName, Is.EqualTo("Synthetic SYN-A"));
            Assert.That(unit.Profile.Skill, Is.EqualTo(5));
            Assert.That(unit.Profile.Pv, Is.EqualTo(33));
            Assert.That(unit.Profile.IsPrototype, Is.False);
            Assert.That(unit.Profile.MediumDamage, Is.EqualTo("0*"));
            Assert.That(unit.GroundMove, Is.EqualTo(14));
            Assert.That(unit.JumpMove, Is.EqualTo(6));
            Assert.That(unit.Artillery[0].Code, Is.EqualTo("ART-AIS"));
            Assert.That(unit.Artillery[0].Shots, Is.EqualTo(2));
            Assert.That(unit.Profile.HasAbility("FAKE"), Is.True);
            Assert.That(database.UnsupportedAbilitiesFor("unit-a"), Is.EqualTo(new[] { "FAKE" }));
            Assert.That(database.ModelReferenceIdFor("unit-b"), Is.EqualTo(database.ModelReferenceIdFor("unit-a")));
            Assert.That(database.ModelAssetKeyFor("unit-a"), Is.EqualTo("test-model"));
            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            Assert.That(roster.TryPlace(unit, Team.Allied, Hex.FromOffset(0, 0), HexDirection.North, out var state), Is.True);
            Assert.That(state.Readout.Armor, Is.EqualTo(5));
            Assert.That(state.Readout.Structure, Is.EqualTo(3));
        }

        [TestCase("BattleArmor", "BA", "j", "", UnitKind.BattleArmor, 6, 6, 0)]
        [TestCase("BattleArmor", "BA", "s", "UMU", UnitKind.BattleArmor, 0, 0, 6)]
        [TestCase("Vtol", "SV", "v", "", UnitKind.SupportVehicle, 6, 0, 0)]
        [TestCase("Vtol", "CV", "v", "", UnitKind.Vtol, 6, 0, 0)]
        public void MovementProjectionUsesPrintedModeAndPreservesSupportVtolType(string type, string cardType,
            string mode, string ability, UnitKind kind, int ground, int jump, int swim)
        {
            var database = Read("[{\"id\":\"unit\",\"chassisId\":\"chassis\",\"unitClass\":\"" + type + "\"," +
                "\"introductionYear\":3060,\"metadata\":{\"chassis\":\"Synthetic\"}," +
                "\"card\":{\"TP\":\"" + cardType + "\",\"PV\":2,\"SZ\":1,\"Str\":1," +
                "\"dmg\":{\"dmgS\":\"0\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"" + mode + "\",\"inches\":6,\"primary\":true}]," +
                "\"simulationAbilities\":[" + (ability.Length == 0 ? "" : "\"" + ability + "\"") + "]}]", type);
            Assert.That(database.TryCreateDefinition("unit", 4, out var unit, out var reason), Is.True, reason);
            Assert.That(unit.DisplayName, Is.EqualTo("Synthetic"));
            Assert.That(unit.Profile.Kind, Is.EqualTo(kind));
            Assert.That(unit.Profile.IsVtol, Is.EqualTo(mode == "v"));
            Assert.That(unit.GroundMove, Is.EqualTo(ground));
            Assert.That(unit.JumpMove, Is.EqualTo(jump));
            Assert.That(unit.SwimMove, Is.EqualTo(swim));
        }

        [Test]
        public void BlockedVariantsRemainIndexedAndGenericInfantryUsesAnExplicitPrototype()
        {
            var database = Read("[{\"id\":\"blocked\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":2800,\"metadata\":{},\"implementationBlock\":\"Unsupported movement mode\"}]");
            Assert.That(database.VariantIds, Does.Contain("blocked"));
            Assert.That(database.TryCreateDefinition("blocked", 4, out _, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("Unsupported movement mode"));
            Assert.That(database.TryCreateDefinition("missing", 4, out _, out _), Is.False);
            Assert.That(database.TryCreateDefinition(LocalUnitDatabase.GenericInfantryId, 3, out var infantry, out _), Is.True);
            Assert.That(infantry.Profile.Kind, Is.EqualTo(UnitKind.ConventionalInfantry));
            Assert.That(infantry.Profile.IsPrototype, Is.True);
            Assert.That(infantry.Profile.Skill, Is.EqualTo(3));
        }

        [Test]
        public void EraAndClassPolicyCanChangeWithoutReimport()
        {
            const string rows =
                "[{\"id\":\"future\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3062,\"metadata\":{\"chassis\":\"Synthetic\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":2,\"SZ\":1,\"Str\":1," +
                "\"dmg\":{\"dmgS\":\"0\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":6,\"primary\":true}],\"simulationAbilities\":[]}]";
            var stock = Read(rows);
            Assert.That(stock.VariantIds, Does.Contain("future"));
            Assert.That(stock.GetEligibility("future").ImplementationBlock, Is.Null);
            Assert.That(stock.GetEligibility("future").EraBlock, Is.EqualTo("Past configured introduction year"));
            Assert.That(stock.TryCreateDefinition("future", 4, out _, out _), Is.False);

            var custom = Read(rows, policy: new UnitUnlockPolicy(3062, new[] { "BattleMech" }, true));
            Assert.That(custom.TryCreateDefinition("future", 4, out _, out var reason), Is.True, reason);

            var restricted = Read(rows, policy: new UnitUnlockPolicy(3062, Array.Empty<string>(), false));
            Assert.That(restricted.GetEligibility("future").EraBlock, Is.Null);
            Assert.That(restricted.GetEligibility("future").PolicyBlock, Is.EqualTo("Unit class disabled by policy"));
            Assert.That(restricted.TryCreateDefinition("future", 4, out _, out _), Is.False);
            Assert.That(restricted.TryCreateDefinition(LocalUnitDatabase.GenericInfantryId, 4, out _, out _), Is.False);
        }

        [TestCase("AerospaceFighter", "AF")]
        [TestCase("ConventionalInfantry", "CI")]
        [TestCase("Naval", "CV")]
        public void UnsupportedCatalogTypesCannotBeUnlockedByPolicy(string type, string cardType)
        {
            var database = Read("[{\"id\":\"future\",\"chassisId\":\"chassis\",\"unitClass\":\"" + type + "\"," +
                "\"introductionYear\":3100,\"metadata\":{},\"card\":{\"TP\":\"" + cardType + "\"}}]", type,
                policy: new UnitUnlockPolicy(3150, new[] { type }, true));
            Assert.That(database.VariantIds, Does.Contain("future"));
            Assert.That(database.GetEligibility("future").EraBlock, Is.Null);
            Assert.That(database.GetEligibility("future").PolicyBlock, Is.Null);
            Assert.That(database.GetEligibility("future").ImplementationBlock, Is.EqualTo("Unsupported unit type"));
            Assert.That(database.TryCreateDefinition("future", 4, out _, out _), Is.False);
        }

        [Test]
        public void UnknownIntroductionYearRemainsIndexedAndLockedByEra()
        {
            var database = Read("[{\"id\":\"undated\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":null,\"metadata\":{},\"card\":{\"TP\":\"BM\"}}]");
            Assert.That(database.VariantIds, Does.Contain("undated"));
            Assert.That(database.GetEligibility("undated").EraBlock, Is.EqualTo("Missing or invalid introduction year"));
            Assert.That(database.TryCreateDefinition("undated", 4, out _, out _), Is.False);
        }

        [Test]
        public void InvalidSchemaAndDuplicateIdsAreRejected()
        {
            const string row = "{\"id\":\"duplicate\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"metadata\":{\"year\":3050}}";
            Assert.Throws<InvalidDataException>(() => Read("[]", schema: 1));
            Assert.Throws<InvalidDataException>(() => Read("[" + row + "," + row + "]"));
        }

        private static LocalUnitDatabase Read(string rows, string classification = "BattleMech", int schema = LocalUnitDatabase.SchemaVersion,
            UnitUnlockPolicy policy = null)
        {
            string file = Path.Combine(Path.GetTempPath(), "AlphaStrike-CatalogTest-" + Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(file, "{\"schemaVersion\":" + schema + "," +
                    "\"modelReferences\":[{\"id\":\"model\",\"assetKey\":\"test-model\"}]," +
                    "\"chassis\":[{\"id\":\"chassis\",\"name\":\"Synthetic\",\"unitClass\":\"" + classification +
                    "\",\"modelReferenceId\":\"model\"}],\"variants\":" + rows + "}");
                return LocalUnitDatabase.Load(file, policy);
            }
            finally { File.Delete(file); }
        }
    }
}
