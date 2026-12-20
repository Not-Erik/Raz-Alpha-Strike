using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private void EditScenarioDetails()
        {
            string id = mapEditor.Current?.Id ?? "";
            if (FindScenarioUnit(id) is { } unit) { ScenarioUnitDetails(unit); return; }
            if (FindScenarioSite(id) is { } site) { ScenarioSiteDetails(site); return; }
            if (FindScenarioZone(id) is { } zone)
            {
                mapEditor.Choose("Zone details", new[] { ("remove", "Remove zone") }, _ =>
                    EditScenario(() => scenarioFile.Zones.Remove(zone)));
                return;
            }
            if (id.StartsWith("forces:", StringComparison.Ordinal)) { EditScenarioForces(); return; }
            if (id.StartsWith("objective:", StringComparison.Ordinal))
            {
                var objective = scenarioFile.Objectives?.Find(item => item.Id == id.Substring(10));
                if (objective != null) EditObjective(objective);
                return;
            }
            switch (id)
            {
                case "rules": EditScenarioRules(); return;
                case "auto": ScenarioAutoPlacement(); return;
                case "objective-list": ChooseScenarioObjectives(); return;
                default: EditScenarioSettings(); return;
            }
        }

        private void EditScenarioSettings()
        {
            var file = scenarioFile;
            mapEditor.Choose("Scenario settings", new[] {
                ("database", "Open Database Editor"),
                ("template", $"Template · {MissionTemplates.Title(file.Template)}"), ("attacker", $"Attacker · {file.Attacker}"),
                ("year", $"Year · {file.Year}"), ("scale", $"Scale · {file.Scale}"),
                ("historical", Flag("Historical availability", file.Historical)), ("victory", $"Victory · {file.Victory}"),
                ("turns", $"Turn limit · {(file.Turns == 0 ? "Template" : file.Turns.ToString())}"),
                ("seed", $"Layout seed · {file.LayoutSeed}"), ("battle-seed", $"Battle seed · {file.BattleSeed}"),
                ("allied-ai", Flag("BLUFOR AI", file.AlliedAi)), ("enemy-ai", Flag("REDFOR AI", file.EnemyAi)),
                ("allied-level", $"BLUFOR difficulty · {file.AlliedDifficulty}"),
                ("enemy-level", $"REDFOR difficulty · {file.EnemyDifficulty}"),
                ("allied-home", $"BLUFOR home edge · {file.AlliedHome?.ToString() ?? "Template"}"),
                ("enemy-home", $"REDFOR home edge · {file.EnemyHome?.ToString() ?? "Template"}"), ("rules", "Optional rules"),
                ("objectives", "Configure objectives"), ("armies", "Edit both forces in Army Builder")
            }, key =>
            {
                switch (key)
                {
                    case "template": mapEditor.Choose("Mission template", MissionTemplates.All.Select(kind => (kind.ToString(), MissionTemplates.Title(kind))),
                        value => EditScenario(() => file.Template = Enum.Parse<MissionKind>(value))); break;
                    case "attacker": ChooseEnum<Team>("Attacking force", side => EditScenario(() => file.Attacker = side)); break;
                    case "year": AskInt("Battle year", file.Year, 1, 9999, n => EditScenario(() => file.Year = n)); break;
                    case "scale":
                        if (file.TacticalMode == TacticalMode.Sandbox) mapEditor.Status("Sandbox uses Custom scale.");
                        else ChooseEnum<ForceScale>("Battle scale", scale => EditScenario(() => file.Scale = scale));
                        break;
                    case "victory": ChooseEnum<ScenarioVictory>("Victory conditions", rule => EditScenario(() => file.Victory = rule)); break;
                    case "historical": EditScenario(() => file.Historical = !file.Historical); EditScenarioSettings(); break;
                    case "turns": AskInt("Turn limit (0 uses template)", file.Turns, 0, 50, n => EditScenario(() => file.Turns = n)); break;
                    case "seed": AskInt("Layout seed", file.LayoutSeed, int.MinValue, int.MaxValue, n => EditScenario(() => file.LayoutSeed = n)); break;
                    case "battle-seed": mapEditor.Ask("Battle RNG seed", file.BattleSeed.ToString(), text =>
                    {
                        if (!uint.TryParse(text, out uint n)) throw new InvalidDataException("Enter an unsigned 32-bit seed.");
                        EditScenario(() => file.BattleSeed = n);
                    }); break;
                    case "allied-ai": EditScenario(() => file.AlliedAi = !file.AlliedAi); EditScenarioSettings(); break;
                    case "enemy-ai": EditScenario(() => file.EnemyAi = !file.EnemyAi); EditScenarioSettings(); break;
                    case "allied-level": ChooseEnum<AiDifficulty>("BLUFOR difficulty", level => EditScenario(() => file.AlliedDifficulty = level)); break;
                    case "enemy-level": ChooseEnum<AiDifficulty>("REDFOR difficulty", level => EditScenario(() => file.EnemyDifficulty = level)); break;
                    case "allied-home":
                    case "enemy-home":
                        mapEditor.Choose("Home edge", new[] { ("", "Template") }.Concat(Enum.GetNames(typeof(HomeEdge)).Select(name => (name, name))),
                            value => EditScenario(() =>
                            {
                                HomeEdge? edge = value.Length == 0 ? null : Enum.Parse<HomeEdge>(value);
                                if (key == "allied-home") file.AlliedHome = edge;
                                else file.EnemyHome = edge;
                            })); break;
                    case "rules": EditScenarioRules(); break;
                    case "objectives": ChooseScenarioObjectives(); break;
                    case "armies": EditScenarioForces(); break;
                    case "database": EditScenarioDatabase(); break;
                }
            });
        }

        private void EditScenarioRules()
        {
            var file = scenarioFile;
            var controls = new[] { ("method", $"Attack method · {file.AttackMethod}"),
                ("ammunition", Flag("Alternate ammunition", file.Ammunition)), ("pilots", Flag("Pilot abilities", file.PilotAbilities)),
                ("bsp", Flag("Battlefield support", file.BattlefieldSupport)), ("environment", Flag("Environmental rules", file.Environment)),
                ("fire", Flag("Fire and smoke", file.Fire)) };
            var flags = Enum.GetValues(typeof(OptionalBattleRules)).Cast<OptionalBattleRules>()
                .Where(flag => flag is not (OptionalBattleRules.All or OptionalBattleRules.None));
            mapEditor.Choose("Scenario optional rules", controls.Concat(flags.Select(flag => (flag.ToString(), Flag(flag.ToString(), file.Rules.HasFlag(flag))))), key =>
            {
                if (key == "method") { ChooseEnum<AttackMethod>("Attack method", method => EditScenario(() => file.AttackMethod = method)); return; }
                EditScenario(() =>
                {
                    switch (key)
                    {
                        case "ammunition": file.Ammunition = !file.Ammunition; break;
                        case "pilots": file.PilotAbilities = !file.PilotAbilities; break;
                        case "bsp": file.BattlefieldSupport = !file.BattlefieldSupport; break;
                        case "environment": file.Environment = !file.Environment; break;
                        case "fire": file.Fire = !file.Fire; break;
                        default: file.Rules ^= Enum.Parse<OptionalBattleRules>(key); break;
                    }
                });
                EditScenarioRules();
            });
        }

        private void ScenarioUnitDetails(ArmyFileUnit unit)
        {
            var start = scenarioFile.Units.Find(item => item.Id == unit.Id) ?? new ScenarioUnitFile();
            mapEditor.Choose(unit.Label, new[]
            {
                ("position", $"Position · {At(start.Cell)} (restore automatic)"),
                ("arrival", $"Arrival turn · {start.Turn?.ToString() ?? "Template"}"),
                ("facing", $"Facing · {start.Facing?.ToString() ?? "Automatic"}"),
                ("armor", $"Starting armor damage · {start.ArmorDamage}"),
                ("structure", $"Starting structure damage · {start.StructureDamage}"),
                ("heat", $"Starting heat · {start.Heat}"), ("command", $"Commander · {(unit.Officer == ArmyOfficer.Commander ? "Yes" : "Assign")}")
            }, key =>
            {
                switch (key)
                {
                    case "position": Change(item => item.Cell = null); break;
                    case "arrival": AskInt("Arrival (0 starts on map, −1 uses template)", start.Turn ?? -1, -1, 50,
                        n => Change(item => item.Turn = n < 0 ? null : n)); break;
                    case "facing": ChooseEnum<HexDirection>("Facing", direction => Change(item => item.Facing = direction)); break;
                    case "armor": AskInt("Armor damage", start.ArmorDamage, 0, 100, n => Change(item => item.ArmorDamage = n)); break;
                    case "structure": AskInt("Structure damage", start.StructureDamage, 0, 100, n => Change(item => item.StructureDamage = n)); break;
                    case "heat": ChooseEnum<HeatStage>("Starting heat", heat => Change(item => item.Heat = heat)); break;
                    case "command":
                        EditScenario(() =>
                        {
                            var force = scenarioFile.Forces.First(item => item?.Units.Contains(unit) == true);
                            foreach (var member in force.Units)
                                if (member.Officer == ArmyOfficer.Commander) member.Officer = ArmyOfficer.None;
                            unit.Officer = ArmyOfficer.Commander;
                        }); break;
                }
            });
            void Change(Action<ScenarioUnitFile> apply) => EditScenario(() => apply(UnitStart(unit.Id)));
        }

        private void ScenarioSiteDetails(ScenarioSiteFile site) =>
            mapEditor.Choose(site.Name, new[] { ("name", "Rename"), ("visibility", Flag("Hidden until scanned", site.Hidden)),
                ("remove", "Remove scene marker") }, key =>
            {
                if (key == "name") mapEditor.Ask("Objective site name", site.Name, name =>
                    EditScenario(() => site.Name = ArmyFile.CheckedName(name)));
                else if (key == "visibility") EditScenario(() => site.Hidden = !site.Hidden);
                else EditScenario(() => scenarioFile.Sites.Remove(site));
            });

        private void ScenarioAutoPlacement() =>
            mapEditor.Choose("Automatic placement", new[] { ("auto", "Use template deployment and extraction"),
                ("sites", "Place editable copies of template sites"), ("reset", "Use automatic template sites") }, key =>
            {
                if (key == "auto")
                {
                    EditScenario(() =>
                    {
                        scenarioFile.Zones.Clear();
                        foreach (var unit in scenarioFile.Units) { unit.Cell = null; unit.Turn = null; unit.Facing = null; }
                    });
                    return;
                }
                if (key == "reset") { EditScenario(() => scenarioFile.Sites = null); return; }
                ScenarioError(() =>
                {
                    var doc = editorHistory.Document;
                    var template = MissionTemplates.Create(scenarioFile.Template, scenarioFile.Attacker, scenarioFile.Scale, scenarioFile.LayoutSeed);
                    doc.Create(template, null, out var sites);
                    EditScenario(() => scenarioFile.Sites = sites.Select(site => new ScenarioSiteFile
                    {
                        Id = site.Id, Name = site.Name, Cell = doc.Index(site.Hex), Cargo = site.Components, Hidden = site.Hidden,
                        Height = site.Structure?.Height ?? 0, Construction = site.Structure?.Cf ?? 6
                    }).ToList());
                });
            });

        private void ChooseScenarioObjectives()
        {
            var options = new[] { ("template", "Use template objectives"), ("copy", "Edit a copy of template objectives"),
                ("new", "Add custom objective") }.Concat((scenarioFile.Objectives ?? Enumerable.Empty<ScenarioObjectiveFile>())
                    .Select(item => (item.Id, $"{item.Side} · {item.Name}")));
            mapEditor.Choose("Mission objectives", options, key =>
            {
                if (key == "template") { EditScenario(() => scenarioFile.Objectives = null); return; }
                if (key == "copy")
                {
                    var template = MissionTemplates.Create(scenarioFile.Template, scenarioFile.Attacker, scenarioFile.Scale, scenarioFile.LayoutSeed);
                    EditScenario(() => scenarioFile.Objectives = template.Objectives.Select(ScenarioObjectiveFile.From).ToList());
                    ChooseScenarioObjectives();
                    return;
                }
                if (key == "new")
                {
                    var rule = new ScenarioObjectiveFile { Side = scenarioFile.Attacker, Site = "centerLine" };
                    EditScenario(() => (scenarioFile.Objectives ??= new List<ScenarioObjectiveFile>()).Add(rule));
                    EditObjective(rule);
                    return;
                }
                EditObjective(scenarioFile.Objectives.First(item => item.Id == key));
            });
        }

        private void EditObjective(ScenarioObjectiveFile item)
        {
            mapEditor.Choose(item.Name, new[]
            {
                ("name", $"Name · {item.Name}"), ("side", $"Side · {item.Side}"), ("kind", $"Type · {item.Kind}"),
                ("measure", $"Measure · {item.Measure}"), ("required", $"Quantity or percentage · {item.Required}"),
                ("points", $"Victory points · {item.Vp}"), ("unit", $"Eligible unit type · {item.UnitType?.ToString() ?? "Any"}"),
                ("roster", $"Eligible roster entries · {(item.EligiblePilots?.Length > 0 ? item.EligiblePilots.Length.ToString() : "Any")}"),
                ("site", $"Site or zone · {item.Site ?? "None"}"), ("radius", $"Radius · {item.Radius} hexes"),
                ("first", $"First turn · {item.First}"), ("deadline", $"Deadline · {(item.Deadline == 0 ? "Mission limit" : item.Deadline.ToString())}"),
                ("streak", $"Consecutive turns · {item.Consecutive}"), ("fixed", Flag("Score at deadline", item.AtDeadline)),
                ("hidden", Flag("Hidden until scanned", item.Hidden)), ("repeat", Flag("Repeatable scoring", item.Repeatable)),
                ("depends", "Requires completed objective"), ("alternative", "Linked objective for denial or alternative"),
                ("remove", "Remove objective")
            }, key =>
            {
                switch (key)
                {
                    case "name": mapEditor.Ask("Objective name", item.Name, name => Change(() => item.Name = ArmyFile.CheckedName(name))); break;
                    case "side": ChooseEnum<Team>("Objective side", side => Change(() => item.Side = side)); break;
                    case "kind": ChooseEnum<ObjectiveKind>("Objective type", kind => Change(() => item.Kind = kind)); break;
                    case "measure": ChooseEnum<ObjectiveMeasure>("Objective measure", measure => Change(() => item.Measure = measure)); break;
                    case "required": AskInt("Quantity or percentage", item.Required, 1, 100000, n => Change(() => item.Required = n)); break;
                    case "points": AskInt("Victory points", item.Vp, 0, 10000, n => Change(() => item.Vp = n)); break;
                    case "radius": AskInt("Radius in hexes", item.Radius, 0, 48, n => Change(() => item.Radius = n)); break;
                    case "first": AskInt("First turn", item.First, 1, 50, n => Change(() => item.First = n)); break;
                    case "deadline": AskInt("Deadline (0 uses mission limit)", item.Deadline, 0, 50, n => Change(() => item.Deadline = n)); break;
                    case "streak": AskInt("Consecutive turns", item.Consecutive, 1, 50, n => Change(() => item.Consecutive = n)); break;
                    case "fixed": Change(() => item.AtDeadline = !item.AtDeadline); break;
                    case "hidden": Change(() => item.Hidden = !item.Hidden); break;
                    case "repeat": Change(() => item.Repeatable = !item.Repeatable); break;
                    case "unit": mapEditor.Choose("Eligible unit type", new[] { ("", "Any") }
                        .Concat(Enum.GetNames(typeof(UnitKind)).Select(name => (name, name))),
                        value => Change(() => item.UnitType = value.Length == 0 ? null : Enum.Parse<UnitKind>(value))); break;
                    case "roster": PickRoster(); break;
                    case "site":
                        mapEditor.Choose("Objective site", new[] { ("", "None"), ("centerLine", "Center line"),
                            ("ownHalf", "Own half"), ("enemyHalf", "Opposing half"), ("farEdge", "Opposing home edge"),
                            ("cargo", "Cargo sites"), ("sites", "Structure sites"), ("outposts", "Outposts") }.Concat(SiteOptions()),
                            value => Change(() => item.Site = value.Length == 0 ? null : value)); break;
                    case "depends": ChooseLink(true); break;
                    case "alternative": ChooseLink(false); break;
                    case "remove": EditScenario(() => scenarioFile.Objectives.Remove(item)); break;
                }
            });

            IEnumerable<(string, string)> SiteOptions()
            {
                if (scenarioFile.Sites != null) return scenarioFile.Sites.Select(site => (site.Id, site.Name));
                var document = editorHistory.Document;
                document.Create(MissionTemplates.Create(scenarioFile.Template, scenarioFile.Attacker, scenarioFile.Scale, scenarioFile.LayoutSeed),
                    null, out var sites);
                return sites.Select(site => (site.Id, site.Name));
            }

            void ChooseLink(bool dependency) =>
                mapEditor.Choose(dependency ? "Objective dependency" : "Linked objective", new[] { ("", "None") }
                    .Concat(scenarioFile.Objectives.Where(rule => rule != item &&
                        (rule.Side == item.Side) == (dependency || item.Kind != ObjectiveKind.Deny))
                        .Select(rule => (rule.Id, rule.Name))), value => Change(() =>
                        {
                            if (dependency) item.Dependency = value.Length == 0 ? null : value;
                            else item.Alternative = value.Length == 0 ? null : value;
                        }));

            void PickRoster()
            {
                bool opponents = item.Kind is ObjectiveKind.Eliminate or ObjectiveKind.Damage or ObjectiveKind.Scan or ObjectiveKind.CaptureUnit or ObjectiveKind.Commander ||
                    item.Kind == ObjectiveKind.Engage && item.Site == "targets";
                var side = opponents ? (item.Side == Team.Allied ? Team.Enemy : Team.Allied) : item.Side;
                var eligible = item.EligiblePilots ?? Array.Empty<Guid>();
                var choices = scenarioFile.Forces[(int)side]?.Units ?? Array.Empty<ArmyFileUnit>();
                mapEditor.Choose("Eligible roster entries", new[] { ("", "Any roster entry") }.Concat(choices.Select(unit =>
                    (unit.Pilot.Id.ToString(), $"{(eligible.Contains(unit.Pilot.Id) ? "Remove" : "Include")} · {unit.Label} · {unit.Pilot.Name}"))),
                    value =>
                    {
                        EditScenario(() => item.EligiblePilots = value.Length == 0 ? Array.Empty<Guid>() :
                            eligible.Contains(Guid.Parse(value)) ? eligible.Where(id => id != Guid.Parse(value)).ToArray() :
                            eligible.Append(Guid.Parse(value)).ToArray());
                        if (value.Length > 0) PickRoster(); else EditObjective(item);
                    });
            }

            void Change(Action edit) { EditScenario(edit); EditObjective(item); }
        }

        private static string Flag(string name, bool enabled) => $"{name} · {(enabled ? "On" : "Off")}";
    }
}
