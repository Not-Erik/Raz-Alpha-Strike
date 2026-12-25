using TMPro;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class TacticalHudTests
    {
        [UnityTest]
        public IEnumerator RightTapNavigatesBackAndDragOnlyRotates()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var plan = view.Movement.Plan;
            var origin = plan.Unit.Position;
            Assert.That(plan.LockWaypoint(origin.Neighbor(HexDirection.North)), Is.True);
            Assert.That(GameObject.Find("Movement actions"), Is.Null);
            var board = new Vector2(Screen.width * 0.70f, Screen.height * 0.55f);
            var drag = new Vector2(32, 10);
            Assert.That(view.ReadRightGesture(board, Vector2.zero, true, true, false, false, true, 1, out var rotation), Is.True);
            Assert.That(rotation, Is.EqualTo(Vector2.zero));
            view.ReadRightGesture(board + drag, drag, false, true, false, false, true, 1.1f, out rotation);
            Assert.That(rotation, Is.EqualTo(drag));
            view.ReadRightGesture(board, -drag, false, false, true, false, true, 1.2f, out rotation);
            Assert.That(rotation, Is.EqualTo(Vector2.zero));
            Assert.That(plan.WaypointCount, Is.EqualTo(1), "A drag returning to its origin must never undo.");

            Click("Menu");
            view.ReadRightGesture(board, Vector2.zero, true, true, false, true, true, 2, out _);
            view.ReadRightGesture(board, Vector2.zero, false, false, true, true, true, 2.1f, out _);
            Assert.That(GameObject.Find("Close drawer"), Is.Null);
            Assert.That(plan.WaypointCount, Is.EqualTo(1));

            view.ReadRightGesture(board, Vector2.zero, true, true, false, false, true, 3, out _);
            view.ReadRightGesture(board, Vector2.zero, false, false, true, false, true, 3.1f, out _);
            Assert.That(plan.WaypointCount, Is.Zero);
            Assert.That(plan.Unit.Position, Is.EqualTo(origin));
        }

        [UnityTest]
        public IEnumerator FreshHudUsesOneHundredPercentWithThePreviousDefaultDimensions()
        {
            const string legacy = "AlphaStrike.TacticalUiScale", key = "AlphaStrike.HudScale";
            float? previousLegacy = SavedFloat(legacy), previous = SavedFloat(key);
            PlayerData.DeleteKey(legacy);
            PlayerData.DeleteKey(key);
            try
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                var hud = GameObject.Find("Battlefield HUD");
                Assert.That(hud.GetComponent<CanvasScaler>().scaleFactor, Is.EqualTo(ExpectedHudScale(0.8f)).Within(0.001f));
                Assert.That(hud.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Click("Toggle combat log");
                Assert.That(TextAt("Recent combat log text"), Does.Contain(HudIcons.Mark(HudIcon.Initiative)));
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                var labels = hud.GetComponentsInChildren<TMP_Text>(true);
                Assert.That(labels, Is.Not.Empty);
                foreach (var label in labels)
                {
                    Assert.That(label.font, Is.SameAs(TMP_Settings.defaultFontAsset));
                    Assert.That(label.fontWeight, Is.EqualTo(FontWeight.Regular));
                    Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal));
                    Assert.That(label.transform.localScale, Is.EqualTo(Vector3.one));
                }
                var font = TMP_Settings.defaultFontAsset;
                Assert.That(font.faceInfo.familyName, Is.EqualTo("Roboto"));
                Assert.That(font.faceInfo.styleName, Is.EqualTo("Regular"));
                Assert.That(font.atlasTexture.width, Is.EqualTo(2048));
                Assert.That(font.atlasTexture.height, Is.EqualTo(2048));
                Assert.That(font.atlasPadding, Is.EqualTo(9));
                Assert.That(GameObject.Find("Increase UI scale").GetComponentInChildren<TMP_Text>().text, Does.EndWith("100%"));
            }
            finally
            {
                RestoreFloat(legacy, previousLegacy);
                RestoreFloat(key, previous);
            }
        }

        [UnityTest]
        public IEnumerator LegacyHudPreferenceKeepsItsDimensionsAndMigratesOnlyOnce()
        {
            const string legacy = "AlphaStrike.TacticalUiScale", key = "AlphaStrike.HudScale";
            float? previousLegacy = SavedFloat(legacy), previous = SavedFloat(key);
            PlayerData.SetFloat(legacy, 1.2f);
            PlayerData.DeleteKey(key);
            try
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                Assert.That(GameObject.Find("Battlefield HUD").GetComponent<CanvasScaler>().scaleFactor,
                    Is.EqualTo(ExpectedHudScale(1.2f)).Within(0.001f));
                Assert.That(PlayerData.GetFloat(key), Is.EqualTo(1.5f).Within(0.001f));
                PlayerData.SetFloat(legacy, 0.8f);
                yield return SceneManager.LoadSceneAsync("Battlefield");
                Assert.That(GameObject.Find("Battlefield HUD").GetComponent<CanvasScaler>().scaleFactor,
                    Is.EqualTo(ExpectedHudScale(1.2f)).Within(0.001f));
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Click("Increase UI scale");
                Click("Increase UI scale");
                Assert.That(PlayerData.GetFloat(key), Is.EqualTo(1.625f).Within(0.001f));
                Assert.That(GameObject.Find("Battlefield HUD").GetComponent<CanvasScaler>().scaleFactor,
                    Is.EqualTo(ExpectedHudScale(1.3f)).Within(0.001f));
            }
            finally
            {
                RestoreFloat(legacy, previousLegacy);
                RestoreFloat(key, previous);
            }
        }

        private static float ExpectedHudScale(float legacyScale) =>
            Mathf.Max(0.4f, Mathf.Min(Screen.width / 1280f, Screen.height / 720f) * legacyScale);

        private static float? SavedFloat(string key) => PlayerData.HasKey(key) ? PlayerData.GetFloat(key) : null;

        private static void RestoreFloat(string key, float? value)
        {
            if (value.HasValue) PlayerData.SetFloat(key, value.Value);
            else PlayerData.DeleteKey(key);
        }

        [UnityTest]
        public IEnumerator RosterSelectionInfoAndLogBindToTheActualUnit()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Assert.That(GameObject.Find("Terrain inspector"), Is.Null);
            Assert.That(GameObject.Find("Roster"), Is.Null);
            Assert.That(GameObject.Find("Log"), Is.Null);
            Click("Menu");
            Click("Objectives");
            Assert.That(TextAt("Entry"), Does.Contain("No objectives"));
            Click("Close drawer");
            Click("Menu");
            Click("Roster");
            Click("Focus Allied");
            Assert.That(Camera.main.orthographicSize, Is.EqualTo(3));
            var selectedCard = (RectTransform)GameObject.Find("Selected unit").transform;
            Assert.That(selectedCard.rect.width, Is.LessThanOrEqualTo(257));
            Assert.That(selectedCard.rect.height, Is.EqualTo(TacticalUnitCard.Height));
            Assert.That(GameObject.Find("Unit identity").GetComponentInChildren<TMP_Text>().text, Is.EqualTo("Atlas"));
            var pilot = GameObject.Find("Pilot name").GetComponent<TMP_Text>();
            Assert.That(pilot.text, Is.EqualTo("Vale"));
            Assert.That(pilot.fontStyle, Is.EqualTo(FontStyles.Normal));
            Assert.That(pilot.fontSize, Is.EqualTo(GameObject.Find("Unit statistics").GetComponent<TMP_Text>().fontSize));
            Assert.That((Color32)GameObject.Find("Pilot portrait").GetComponent<Image>().color,
                Is.EqualTo(new Color32(0x20, 0x20, 0x24, 255)));
            Assert.That(GameObject.Find("Information"), Is.Null);
            Assert.That(GameObject.Find("SPA"), Is.Null);
            Assert.That(TextAt("Unit statistics"), Does.Contain($"{HudIcons.Mark(HudIcon.Movement)} 6{TacticalUnitCard.MovementSymbol}j"));
            Assert.That(TextAt("Unit damage statistics"), Does.Contain(HudIcons.Mark(HudIcon.Damage)));
            Assert.That(TextAt("Armor counter"), Does.Contain("4/4"));
            Assert.That(TextAt("Structure counter"), Does.Contain("4/4"));
            Assert.That(GameObject.Find("IF1"), Is.Not.Null);
            Assert.That(TextAt("Heat counter"), Is.EqualTo("0/4"));
            yield return null;
            Canvas.ForceUpdateCanvases();
            var identity = GameObject.Find("Unit identity");
            var portrait = (RectTransform)GameObject.Find("Pilot portrait").transform;
            var heading = (RectTransform)identity.transform;
            var stats = (RectTransform)GameObject.Find("Unit statistics").transform;
            Assert.That(portrait.rect.width, Is.EqualTo(portrait.rect.height));
            Assert.That(portrait.anchoredPosition.y, Is.EqualTo(heading.anchoredPosition.y));
            Assert.That(selectedCard.rect.width - portrait.anchoredPosition.x - portrait.rect.width,
                Is.EqualTo(-portrait.anchoredPosition.y).Within(0.01f));
            Assert.That(portrait.rect.height, Is.GreaterThan(heading.rect.height + pilot.rectTransform.rect.height + stats.rect.height));
            var art = (RectTransform)GameObject.Find("Composited portrait").transform;
            Assert.That(art.rect.width, Is.EqualTo(art.rect.height).Within(.01f));
            Assert.That(art.rect.height, Is.EqualTo(portrait.rect.height).Within(.01f));
            var cardPortrait = art.GetComponent<PilotPortraitImage>();
            Assert.That(stats.TransformPoint(new Vector2(stats.rect.xMax, 0)).x,
                Is.LessThanOrEqualTo(portrait.TransformPoint(new Vector2(portrait.rect.xMin, 0)).x));
            AssertUiHit(identity);
            VerifyNameHover(identity);
            AssertUiHit(GameObject.Find("Engine"));
            Click("Unit identity");
            var detailsPortrait = Object.FindObjectsByType<PilotPortraitImage>()
                .Single(image => image != cardPortrait);
            Assert.That(detailsPortrait.uvRect, Is.EqualTo(cardPortrait.uvRect));
            Assert.That(detailsPortrait.texture, Is.SameAs(cardPortrait.texture));
            Assert.That(TextAt("Entry"), Does.Contain($"{HudIcons.Mark(HudIcon.Score)} 36").And.Contain($"{HudIcons.Mark(HudIcon.Size)} 4").And.Contain("Allied")
                .And.Contain("Prototype values").And.Contain("Indirect Fire").And.Contain($"{HudIcons.Mark(HudIcon.Movement)} 6⬡/6j"));
            Click("Close drawer");

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var noJumpRoster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            Assert.That(noJumpRoster.TryPlace(new UnitDefinition("no-jump", "No jump", 12, piece.State.Definition.Profile),
                Team.Allied, piece.State.Position, piece.State.Facing, out var noJump), Is.True);
            view.Hud.ShowUnit(noJump);
            view.Hud.RefreshActions();
            Assert.That(GameObject.Find("Action Jump"), Is.Null);
            Assert.That(GameObject.Find("Action Dfa"), Is.Null);
            Assert.That(view.Hud.PressAction(6), Is.False);
            Assert.That(GameObject.Find("Battle actions"), Is.Null);
            Assert.That(GameObject.Find("Action Charge"), Is.Null);
            view.Hud.ShowUnit(piece.State);
            var start = piece.State.Position;
            var next = start.Neighbor(HexDirection.SouthWest);
            var movement = view.Movement;

            // Test the pointer block and control size on a real HUD button.
            var menu = (RectTransform)GameObject.Find("Menu").transform;
            Canvas.ForceUpdateCanvases();
            var menuCenter = RectTransformUtility.WorldToScreenPoint(null, menu.TransformPoint(menu.rect.center));
            Assert.That(view.Hud.Contains(menuCenter), Is.True);
            float uiScale = menu.GetComponentInParent<Canvas>().scaleFactor;
            Assert.That(menu.rect.width * uiScale, Is.GreaterThanOrEqualTo(48 * PrototypeHud.ButtonScale - 0.01f));
            Assert.That(menu.rect.height, Is.EqualTo(menu.rect.width).Within(0.01f));
            Assert.That(movement.Press(next, menuCenter, 1, view.Hud.Contains(menuCenter)), Is.False);
            Click("Menu");
            Click("Log");
            Assert.That(TextAt("Entry"), Does.Contain("initiative"));
            Click("Close drawer");
            movement.Press(next, Vector2.zero, 1, false);
            movement.Press(next, Vector2.zero, 1, false);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(next));
            Click("Menu");
            Click("Log");
            var (column, row) = next.ToOffset();
            Assert.That(Object.FindObjectsByType<TMP_Text>().Any(text =>
                text.name == "Entry" && text.text.Contains($"({column},{row})") && text.text.Contains("SouthWest")), Is.True);
            view.Hud.ShowUnit(null);
            Assert.That(GameObject.Find("Selected unit"), Is.Null);
        }

        [UnityTest]
        public IEnumerator BottomRightControlsStayFixedWhenLogExpandsAndResetForNewBattles()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var turn = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            Assert.That(turn.text, Is.EqualTo("Turn 1 / Movement · Allied"));
            Assert.That(GameObject.Find("Tactical top bar"), Is.Null);
            var status = GameObject.Find("Battle status").GetComponent<RectTransform>();
            Assert.That(GameObject.Find("Phase column"), Is.Null);
            Assert.That(GameObject.Find("Menu").GetComponent<RectTransform>().anchorMax, Is.EqualTo(Vector2.one));
            var pass = GameObject.Find("Phase action").GetComponent<Button>();
            var phaseRect = pass.GetComponent<RectTransform>();
            Assert.That(status.anchoredPosition.y, Is.EqualTo(phaseRect.anchoredPosition.y));
            Assert.That(status.rect.height, Is.EqualTo(phaseRect.rect.height).Within(0.01f));
            Assert.That(phaseRect.rect.height, Is.EqualTo(phaseRect.rect.width).Within(0.01f));
            Vector2 statusOrigin = status.anchoredPosition, phaseOrigin = phaseRect.anchoredPosition;
            var phaseIcon = pass.GetComponentInChildren<HudIconGraphic>();
            Assert.That(phaseIcon.Icon, Is.EqualTo(HudIcon.Movement));
            Assert.That(GameObject.Find("Recent combat log"), Is.Null);
            var logHint = GameObject.Find("Toggle combat log").GetComponent<HudHint>();
            logHint.OnPointerEnter(new PointerEventData(EventSystem.current));
            Assert.That(TextAt("Explanation"), Is.EqualTo("Expand combat log"));
            Click("Toggle combat log");
            Assert.That(TextAt("Explanation"), Is.EqualTo("Collapse combat log"));
            logHint.OnPointerExit(new PointerEventData(EventSystem.current));
            Canvas.ForceUpdateCanvases();
            var log = GameObject.Find("Recent combat log").GetComponent<RectTransform>();
            var logText = log.GetComponentInChildren<TMP_Text>();
            Assert.That(logText.text, Does.Contain("initiative").And.Not.Contain("<size="));
            Assert.That(logText.enableAutoSizing, Is.False);
            Assert.That(logText.fontSize, Is.EqualTo(12.75f));
            Assert.That(logText.alignment, Is.EqualTo(TextAlignmentOptions.TopLeft));
            var corners = new Vector3[4];
            log.GetWorldCorners(corners);
            float logBottom = corners[0].y;
            status.GetWorldCorners(corners);
            Assert.That(logBottom, Is.GreaterThan(corners[1].y));
            Assert.That(status.anchoredPosition, Is.EqualTo(statusOrigin));
            Assert.That(phaseRect.anchoredPosition, Is.EqualTo(phaseOrigin));
            Assert.That(logText.preferredHeight, Is.LessThanOrEqualTo(logText.rectTransform.rect.height));
            float sheetHeight = GameObject.Find("Selected unit").GetComponent<RectTransform>().rect.height;
            Assert.That(log.rect.height + status.rect.height + 4, Is.EqualTo(sheetHeight).Within(0.01f));
            float expandedHeight = log.rect.height;
            for (int i = 0; i < 30; i++) view.Hud.RecordEvent($"Added test entry {i}");
            Assert.That(log.rect.height, Is.EqualTo(expandedHeight));

            while (turn.text.Contains("Movement"))
                Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(pass.interactable, Is.True);
            Assert.That(phaseIcon.Icon, Is.EqualTo(HudIcon.Combat));
            Assert.That(GameObject.Find("Toggle special actions").GetComponent<Button>().interactable, Is.False);
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Small");
            Click("Small");
            Assert.That(GameObject.Find("Recent combat log"), Is.Null);
        }

        [UnityTest]
        public IEnumerator OptionalRulesMenuSnapshotsTogglesForTheNewBattle()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(GameObject.Find("Digging in").GetComponentInChildren<TMP_Text>().text, Does.EndWith("on"));
            Click("Digging in");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Optional rules scenario");
            Click("Optional rules scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var infantry = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Position.Equals(Hex.FromOffset(4, 6)));
            view.SelectUnit(infantry, 1);
            view.Hud.RefreshActions();
            Assert.That(GameObject.Find("Action DigIn"), Is.Null);
            Assert.That(GameObject.Find("Action HitTheDeck"), Is.Not.Null);
            Assert.That(GameObject.Find("Action HullDown"), Is.Not.Null);
            Assert.That(view.ExecuteAction(BattleAction.HitTheDeck), Is.True);
            Assert.That(infantry.State.HitTheDeck, Is.True);
        }

        [UnityTest]
        public IEnumerator UnitCardReservesThreeScrollableAbilityRowsAndLogMatchesAcrossUnitTypes()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            Click("Toggle combat log");
            var log = (RectTransform)GameObject.Find("Recent combat log").transform;
            var status = (RectTransform)GameObject.Find("Battle status").transform;
            var card = (RectTransform)GameObject.Find("Selected unit").transform;
            var abilities = card.Find("Ability tags").GetComponent<ScrollRect>();
            float expectedHeight = card.rect.height;
            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            var infantry = new UnitProfile("I", UnitKind.ConventionalInfantry, true, 0, 4, 1, 1,
                "1", "0", "0", 0, 0, 3, motive: GroundMotive.Foot);
            roster.TryPlace(new UnitDefinition("infantry-test", "Infantry", 4, infantry), Team.Allied,
                Hex.FromOffset(1, 1), HexDirection.North, out var empty);
            var tags = Enumerable.Range(1, 24).Select(i => new AbilityTag($"TEST-{i:00}", "Overflow fixture")).ToArray();
            var mech = new UnitProfile("M", UnitKind.BattleMech, true, 0, 4, 2, 2,
                "3", "2", "1", 2, 40, 20, tags);
            roster.TryPlace(new UnitDefinition("mech-test", "BattleMech", 8, mech), Team.Allied,
                Hex.FromOffset(2, 2), HexDirection.North, out var full, pilotName: "Fixture pilot");
            var corners = new Vector3[4];
            foreach (var unit in new[] { empty, full })
            {
                view.Hud.ShowUnit(unit);
                Canvas.ForceUpdateCanvases();
                Assert.That(card.rect.height, Is.EqualTo(expectedHeight));
                Assert.That(abilities.viewport.rect.height, Is.EqualTo(3 * 23 * PrototypeHud.ButtonScale + 4).Within(0.01f));
                card.GetWorldCorners(corners);
                float bottom = corners[0].y, top = corners[1].y;
                status.GetWorldCorners(corners);
                Assert.That(corners[0].y, Is.EqualTo(bottom).Within(0.01f));
                log.GetWorldCorners(corners);
                Assert.That(corners[1].y, Is.EqualTo(top).Within(0.01f));
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(abilities.content.rect.height, Is.GreaterThan(abilities.viewport.rect.height));
            var cursor = RectTransformUtility.WorldToScreenPoint(null,
                abilities.viewport.TransformPoint(abilities.viewport.rect.center));
            Assert.That(view.Hud.Contains(cursor), Is.True);
            Assert.That(view.ReadCameraWheel(cursor, -120, view.Hud.Contains(cursor)), Is.Zero);
            var wheel = new PointerEventData(EventSystem.current) { position = cursor, scrollDelta = Vector2.down };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(wheel, hits);
            Assert.That(hits.Count, Is.GreaterThan(0));
            Assert.That(ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, wheel, ExecuteEvents.scrollHandler),
                Is.EqualTo(abilities.gameObject));
            Assert.That(abilities.content.anchoredPosition.y, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator CombatLogWheelKeepsCameraStillAndHistoryStableUntilReturningToBottom()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            for (int entry = 0; entry < 25; entry++) view.Hud.RecordEvent($"New entry {entry}");
            Click("Toggle combat log");
            var recent = (RectTransform)GameObject.Find("Recent combat log").transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, recent.TransformPoint(recent.rect.center));
            var recentText = recent.GetComponentInChildren<TMP_Text>();
            Assert.That(recentText.text, Does.EndWith("New entry 24"));
            Assert.That(view.Hud.Contains(point), Is.False);
            Assert.That(view.ReadCameraWheel(point, 120, view.Hud.Contains(point)), Is.Zero);
            Assert.That(recentText.text, Does.EndWith("New entry 23"));
            string history = recentText.text;
            view.Hud.RecordEvent("New entry 25");
            Assert.That(recentText.text, Is.EqualTo(history));
            view.ReadCameraWheel(point, -120, false);
            view.ReadCameraWheel(point, -120, false);
            view.Hud.RecordEvent("New entry 26");
            Assert.That(recentText.text, Does.EndWith("New entry 26"));
            Assert.That(view.ReadCameraWheel(new Vector2(Screen.width * 0.5f, Screen.height * 0.55f), 120, false),
                Is.EqualTo(3));

            Click("Menu");
            Click("Log");
            Canvas.ForceUpdateCanvases();
            var scroll = GameObject.Find("Drawer scroll").GetComponent<ScrollRect>();
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0).Within(0.01));
            var drawerPoint = RectTransformUtility.WorldToScreenPoint(null, scroll.viewport.TransformPoint(scroll.viewport.rect.center));
            Assert.That(view.Hud.Contains(drawerPoint), Is.True);
            Assert.That(view.ReadCameraWheel(drawerPoint, 120, true), Is.Zero);
            scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, 3) });
            float offset = scroll.content.anchoredPosition.y;
            Assert.That(scroll.verticalNormalizedPosition, Is.GreaterThan(0));
            view.Hud.RecordEvent("New entry 27");
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset).Within(0.01));
            scroll.verticalNormalizedPosition = 0;
            view.Hud.RecordEvent("New entry 28");
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0).Within(0.01));
        }

        [TestCase(1.2f)]
        [TestCase(1.8f)]
        public void UnitStatRowsRenderWhenCanvasScaleChanges(float scale)
        {
            var root = new GameObject("Stat row canvas", typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.pixelPerfect = true;
                canvas.scaleFactor = 1.5f;
                var card = new TacticalUnitCard(root.transform, () => { }, _ => { }, _ => { });
                var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
                var profile = new UnitProfile("UI fixture", UnitKind.BattleMech, true, 50, 4, 4, 2,
                    "4", "3", "2", 2, 4, 4);
                var definition = new UnitDefinition("stat-fixture", "Atlas", 12, profile, jumpMove: 12);
                Assert.That(roster.TryPlace(definition, Team.Allied, new Hex(3, 3), HexDirection.North, out var unit), Is.True);
                card.Bind(unit);
                card.Layout(257, 48);
                canvas.scaleFactor = scale;
                Canvas.ForceUpdateCanvases();

                var content = card.Root.Find("Unit stats scroll/Viewport/Content");
                foreach (var name in new[] { "Unit statistics", "Unit damage statistics" })
                {
                    var label = content.Find(name).GetComponent<TMP_Text>();
                    var renderer = label.canvasRenderer;
                    Assert.That(renderer.cull, Is.False, name);
                    Assert.That(renderer.GetMesh()?.vertexCount ?? 0, Is.GreaterThan(0), name);
                    Assert.That(label.textInfo.characterInfo.Take(label.textInfo.characterCount)
                        .Any(glyph => glyph.elementType == TMP_TextElementType.Sprite && glyph.isVisible), Is.True, name);
                    Assert.That(label.textInfo.lineCount, Is.EqualTo(1), name);
                    Assert.That(label.rectTransform.rect.height, Is.EqualTo(15).Within(0.01f), name);
                }
                var movement = content.Find("Unit statistics").GetComponent<TMP_Text>();
                Assert.That(movement.textInfo.characterInfo.Take(movement.textInfo.characterCount)
                    .Any(glyph => glyph.textElement is TMP_SpriteCharacter { unicode: 0x2B21 } && glyph.isVisible), Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void EffectiveCardStatsColorOnlyChangedValuesAndKeepMinimalDamageNotation()
        {
            var root = new GameObject("Critical stats fixture", typeof(Canvas));
            try
            {
                var card = new TacticalUnitCard(root.transform, () => { }, _ => { }, _ => { });
                var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
                var profile = new UnitProfile("UI fixture", UnitKind.BattleMech, true, 0, 4, 2, 2,
                    "3", "1", "0", 2, 4, 4);
                var unit = new UnitDefinition("fixture", "Fixture", 12, profile, jumpMove: 10);
                var hit = new UnitReadout(profile, 4, 4, movement: 1, weapon: 1, fireControl: 1);
                roster.TryPlace(unit, Team.Allied, new Hex(3, 3), HexDirection.North, out var state, hit);
                card.Bind(state);
                card.Layout(250, 48);
                var statsRoot = card.Root.Find("Unit stats scroll/Viewport/Content");
                string Stat(string name) => statsRoot.Find(name).GetComponent<TMP_Text>().text;
                Assert.That(Stat("Unit damage statistics"),
                    Does.Contain($"{HudIcons.Mark(HudIcon.Damage)} <color=#F08080>2</color>/<color=#F08080>0*</color>/0  {HudIcons.Mark(HudIcon.Overheat)} 2"));
                Assert.That(Stat("Unit damage statistics"), Does.Contain($"{HudIcons.Mark(HudIcon.Critical)} <color=#F08080>+2</color>"));
                Assert.That(Stat("Unit statistics"), Does.Contain($"{HudIcons.Mark(HudIcon.Tmm)} <color=#F08080>1</color>"));
                Assert.That(Stat("Unit statistics"), Does.Contain($"{HudIcons.Mark(HudIcon.Movement)} <color=#F08080>3</color>{TacticalUnitCard.MovementSymbol}/<color=#F08080>{2.5:0.#}</color>j"));
                Assert.That(profile.MediumDamage, Is.EqualTo("1"));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [UnityTest]
        public IEnumerator LargeDamagedSnapshotWrapsHealthAndShowsShutdownAndCriticalCounts()
        {
            var obj = new GameObject("Readout test", typeof(Canvas));
            var card = new TacticalUnitCard(obj.transform, () => { }, _ => { }, _ => { });
            var tags = new[] { new AbilityTag("JMPW1", "Weak jump jets"), new AbilityTag("TEST-LONG", "Wrap fixture"),
                new AbilityTag("TEST-LONGER", "Wrap fixture") };
            foreach (int capacity in new[] { 20, 40, 96 })
            {
                var profile = new UnitProfile("UI fixture", UnitKind.BattleMech, true, 50, 4, 4, 2,
                    "5", "3", "1", 1, capacity, capacity + 12, tags, tags);
                var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
                var snapshot = new UnitReadout(profile, capacity - 3, capacity - 5, HeatStage.Shutdown,
                    engine: 1, fireControl: 7);
                roster.TryPlace(new UnitDefinition("fixture", "Fixture", 12, profile, jumpMove: 12), Team.Allied,
                    new Hex(0, 0), HexDirection.North, out var unit, snapshot);
                card.Bind(unit);
                card.Layout(280, 48);
                var armor = obj.transform.Find("Selected unit/Unit stats scroll/Viewport/Content/Armor segments")
                    .GetComponent<SegmentTrack>();
                Assert.That(armor.Capacity, Is.EqualTo(capacity));
                Assert.That(armor.Current, Is.EqualTo(capacity - 3));
                Assert.That(armor.RowCount, Is.EqualTo(capacity == 20 ? 1 : capacity == 40 ? 2 : 3));
                var body = armor.transform.parent;
                var heatIcon = body.Find("Heat label/Icon").GetComponent<HudIconGraphic>();
                Assert.That(heatIcon.Icon, Is.EqualTo(HudIcon.Heat));
                Assert.That(heatIcon.GetComponent<HudHint>().Explanation, Does.Contain("shutdown"));
                Assert.That(body.Find("Heat counter").GetComponent<TMP_Text>().text, Is.EqualTo("4/4"));
                var heat = body.Find("Heat segments").GetComponent<SegmentTrack>();
                Assert.That(heat.Capacity, Is.EqualTo(4));
                Assert.That(heat.Current, Is.EqualTo(4));
                Assert.That(heat.SegmentColor(0), Is.Not.EqualTo(heat.SegmentColor(3)));
                var engineButton = body.Find("Engine").GetComponent<Button>();
                Assert.That(engineButton.targetGraphic.color, Is.EqualTo(HudWidgets.Graphite));
                Assert.That(engineButton.transition, Is.EqualTo(Selectable.Transition.None));
                Assert.That(body.Find("Engine/Icon").GetComponent<RectTransform>().rect.width, Is.EqualTo(16));
                var engine = body.Find("Engine").GetComponentInChildren<TMP_Text>();
                var control = body.Find("FireControl").GetComponentInChildren<TMP_Text>();
                Assert.That(engine.text, Is.EqualTo("1/2"));
                Assert.That(control.text, Is.EqualTo("7/—"));
                Assert.That(engine.color, Is.EqualTo(HudWidgets.Damage));
                Assert.That(body.Find("Weapon").GetComponentInChildren<TMP_Text>().color, Is.EqualTo(HudWidgets.Secondary));
                var tagContent = card.Root.Find("Ability tags/Viewport/Content");
                Assert.That(tagContent.Find("JMPW1").GetComponentInChildren<TMP_Text>().text, Is.EqualTo("JMPW1"));
                Assert.That(tagContent.Cast<RectTransform>().Where(r => r.gameObject.activeSelf && r.GetComponent<Button>() != null)
                    .Select(r => r.anchoredPosition.y).Distinct().Count(), Is.GreaterThan(1));
            }
            var gauge = card.Root.Find("Unit stats scroll/Viewport/Content/Heat segments").GetComponent<SegmentTrack>();
            var palette = new Color32[] { new(240, 164, 68, 255), new(236, 120, 59, 255), new(223, 84, 55, 255), new(200, 50, 57, 255) };
            gauge.Bind(4, 0, palette[0], palette);
            Color32 empty = gauge.SegmentColor(0);
            gauge.Bind(4, 1, palette[0], palette);
            Assert.That(gauge.SegmentColor(0), Is.EqualTo(palette[0]));
            Assert.That(gauge.SegmentColor(0), Is.Not.EqualTo(empty));
            Object.Destroy(obj);
            yield return null;
        }

        private static void VerifyNameHover(GameObject identity)
        {
            var label = identity.GetComponentInChildren<TMP_Text>();
            var hover = identity.GetComponent<UnitNameHover>();
            var underline = label.transform.Find("Unit name underline");
            Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal));
            Assert.That(underline.gameObject.activeSelf, Is.False);
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                hover.OnPointerEnter(new PointerEventData(EventSystem.current));
                Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal));
                var data = new ExtendedPointerEventData(EventSystem.current) { device = mouse };
                hover.OnPointerEnter(data);
                Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal));
                Assert.That(underline.gameObject.activeSelf, Is.True);
                Assert.That(((RectTransform)underline).rect.width, Is.GreaterThan(0));
                hover.OnPointerExit(data);
                Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal));
                Assert.That(underline.gameObject.activeSelf, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        private static void AssertUiHit(GameObject target)
        {
            var rect = (RectTransform)target.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.Count, Is.GreaterThan(0));
            Assert.That(hits[0].gameObject, Is.EqualTo(target));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static string TextAt(string name) => GameObject.Find(name).GetComponent<TMP_Text>().text;
    }
}
