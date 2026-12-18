using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum HudIcon
    {
        Armor, Structure, Heat, Overheat, Damage, Movement, Skill, Tmm, Tag, Probe, Ecm, Eccm, Split,
        Dice, Hit, Miss, Range, Woods, Cover, Water, Target, Size, Score, Transport, Altitude, Hold, Artillery,
        Homing, Narc, Guide, Combat, End, Skip, Critical, Confirm, Plus, Minus, Initiative, Count
    }

    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class HudIconGraphic : MaskableGraphic
    {
        private HudIcon icon;
        internal HudIcon Icon
        {
            get => icon;
            set { if (icon != value) { icon = value; SetVerticesDirty(); } }
        }

        internal static HudIconGraphic Create(Transform parent, HudIcon icon, float size = 22)
        {
            var rect = HudWidgets.Rect(parent, "Icon");
            HudWidgets.Anchor(rect, 0.5f, 0.5f);
            rect.sizeDelta = Vector2.one * size;
            var graphic = rect.gameObject.AddComponent<HudIconGraphic>();
            graphic.Icon = icon;
            graphic.raycastTarget = false;
            graphic.color = Color.white;
            return graphic;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            HudIcons.Draw(mesh, Icon, rectTransform.rect.center, Mathf.Min(rectTransform.rect.width, rectTransform.rect.height),
                UIVertex.simpleVert, color);
        }
    }

    internal static class HudIcons
    {
        internal const char Start = '\uE000';

        private static readonly Vector2[] DamageOutline =
        {
            new(-.96f, .29f), new(-.52f, .43f), new(-.62f, .79f), new(-.17f, .61f),
            new(.06f, .96f), new(.27f, .58f), new(.72f, .73f), new(.55f, .24f),
            new(.96f, .02f), new(.57f, -.22f), new(.78f, -.62f), new(.28f, -.49f),
            new(.10f, -.93f), new(-.19f, -.53f), new(-.59f, -.77f), new(-.51f, -.34f),
            new(-.91f, -.25f), new(-.64f, .04f)
        };

        private static readonly Vector2[] DropOutline =
        {
            new(0, .93f), new(.20f, .62f), new(.45f, .28f), new(.56f, .01f),
            new(.53f, -.27f), new(.40f, -.51f), new(.22f, -.66f), new(0, -.72f),
            new(-.22f, -.66f), new(-.40f, -.51f), new(-.53f, -.27f), new(-.56f, .01f),
            new(-.45f, .28f), new(-.20f, .62f)
        };

        private static readonly Vector2[] InitiativePip =
        {
            new(0, .17f), new(.12f, .12f), new(.17f, 0), new(.12f, -.12f),
            new(0, -.17f), new(-.12f, -.12f), new(-.17f, 0), new(-.12f, .12f)
        };
        private static readonly Vector2[] SkillOutline = CreateSkillOutline();

        private static Vector2[] CreateSkillOutline()
        {
            var outline = new Vector2[10];
            for (int i = 0; i < outline.Length; i++)
            {
                float angle = Mathf.PI * (0.5f - i / 5f);
                float radius = i % 2 == 0 ? .94f : .43f;
                outline[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            return outline;
        }
        internal static string Mark(HudIcon icon) => ((char)(Start + (int)icon)).ToString();

        internal static string Name(HudIcon icon) => icon switch
        {
            HudIcon.Tmm => "Target movement modifier (TMM)",
            HudIcon.Tag => "Target acquisition gear (TAG)",
            HudIcon.Ecm => "Electronic countermeasures (ECM)",
            HudIcon.Eccm => "Counter-countermeasures (ECCM)",
            HudIcon.Split => "Angel ECM split mode",
            HudIcon.Probe => "Active probe scan",
            HudIcon.Damage => "Damage (short / medium / long on unit sheets)",
            HudIcon.Movement => "Movement allowance (MV)",
            HudIcon.Skill => "Skill (SK)",
            HudIcon.Score => "Point value (PV)",
            HudIcon.Overheat => "Overheat (OV)",
            HudIcon.Range => "Range or range modifier",
            HudIcon.Target => "Target or target modifier",
            HudIcon.Dice => "Dice or target number (TN)",
            HudIcon.Initiative => "Initiative roll",
            HudIcon.Critical => "Critical checks or penalties",
            HudIcon.Combat => "Combat action or attacker modifier",
            HudIcon.Homing => "Arrow IV homing",
            HudIcon.Guide => "Guide an arriving Arrow IV round",
            HudIcon.Narc => "Narc beacon",
            _ => icon.ToString()
        };

        internal static void Hint(Graphic graphic, string explanation, Action<string> show)
        {
            graphic.raycastTarget = true;
            var hint = graphic.gameObject.AddComponent<HudHint>();
            hint.Explanation = explanation;
            hint.Show = show;
        }

        internal static void Draw(VertexHelper mesh, HudIcon icon, Vector2 center, float size, UIVertex vertex, Color color)
        {
            const float edge = 0.11f;
            void Line(float x, float y, float x2, float y2, float weight = 1)
            {
                Vector2 a = center + new Vector2(x, y) * size / 2;
                Vector2 b = center + new Vector2(x2, y2) * size / 2;
                Vector2 direction = (b - a).normalized;
                Vector2 normal = new Vector2(-direction.y, direction.x) * (edge * weight * size / 2);
                int index = mesh.currentVertCount;
                vertex.color = color;
                vertex.position = a - normal; mesh.AddVert(vertex);
                vertex.position = a + normal; mesh.AddVert(vertex);
                vertex.position = b + normal; mesh.AddVert(vertex);
                vertex.position = b - normal; mesh.AddVert(vertex);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
            void Ring(float radius, float x = 0, float y = 0)
            {
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6, b = (i + 1) * Mathf.PI / 6;
                    Line(x + radius * Mathf.Cos(a), y + radius * Mathf.Sin(a), x + radius * Mathf.Cos(b), y + radius * Mathf.Sin(b));
                }
            }
            void Fill(ReadOnlySpan<Vector2> outline, Vector2 interior = default)
            {
                int first = mesh.currentVertCount;
                vertex.color = color;
                vertex.position = center + interior * (size / 2);
                mesh.AddVert(vertex);
                for (int i = 0; i < outline.Length; i++)
                {
                    vertex.position = center + outline[i] * (size / 2);
                    mesh.AddVert(vertex);
                    mesh.AddTriangle(first, first + i + 1, first + (i + 1) % outline.Length + 1);
                }
            }

            void Sword(float direction)
            {
                Vector2 Point(float along, float across) => new(direction * (along - across), along + across);
                Span<Vector2> blade = stackalloc Vector2[5]
                {
                    Point(-.29f, -.11f), Point(.57f, -.11f), Point(.87f, 0),
                    Point(.57f, .11f), Point(-.29f, .11f)
                };
                Fill(blade, Point(.1f, 0));
                var guardStart = Point(-.33f, -.27f);
                var guardEnd = Point(-.33f, .27f);
                Line(guardStart.x, guardStart.y, guardEnd.x, guardEnd.y);
                Line(-.29f * direction, -.29f, -.69f * direction, -.69f);
                var pommelStart = Point(-.73f, -.10f);
                var pommelEnd = Point(-.73f, .10f);
                Line(pommelStart.x, pommelStart.y, pommelEnd.x, pommelEnd.y);
            }
            void CornerBrackets(float verticalInset = .39f)
            {
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    Line(.76f * x, verticalInset * y, .76f * x, .76f * y);
                    Line(.76f * x, .76f * y, .39f * x, .76f * y);
                }
            }

            switch (icon)
            {
                case HudIcon.Armor:
                    Line(-.67f,.64f,0,.85f); Line(0,.85f,.67f,.64f); Line(.67f,.64f,.55f,-.4f);
                    Line(.55f,-.4f,0,-.84f); Line(0,-.84f,-.55f,-.4f); Line(-.55f,-.4f,-.67f,.64f); break;
                case HudIcon.Structure:
                    Line(-.72f,-.7f,.27f,.3f); Line(-.52f,-.86f,.45f,.16f);
                    Line(.27f,.3f,.24f,.63f); Line(.24f,.63f,.61f,.85f); Line(.61f,.85f,.53f,.47f);
                    Line(.53f,.47f,.89f,.54f); Line(.89f,.54f,.68f,.19f); Line(.68f,.19f,.45f,.16f); break;
                case HudIcon.Heat:
                    Ring(.28f,0,-.56f); Line(-.16f,-.35f,-.16f,.74f); Line(.16f,-.35f,.16f,.74f);
                    Line(-.16f,.74f,.16f,.74f); Line(0,-.57f,0,.21f); break;
                case HudIcon.Overheat:
                    Line(0,-.83f,-.61f,-.49f); Line(-.61f,-.49f,-.57f,.1f); Line(-.57f,.1f,-.18f,-.11f);
                    Line(-.18f,-.11f,.16f,.88f); Line(.16f,.88f,.62f,.21f); Line(.62f,.21f,.62f,-.41f); Line(.62f,-.41f,0,-.83f); break;
                case HudIcon.Damage:
                    Fill(DamageOutline); break;
                case HudIcon.Movement:
                    Line(-.32f,.65f,.35f,0); Line(.35f,0,-.32f,-.65f); break;
                case HudIcon.Skill:
                    Fill(SkillOutline); break;
                case HudIcon.Combat:
                    Sword(1); Sword(-1); break;
                case HudIcon.Tmm:
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Line(0,0,.8f * sign,0); Line(.8f * sign,0,.52f * sign,.27f); Line(.8f * sign,0,.52f * sign,-.27f);
                        Line(0,0,0,.8f * sign); Line(0,.8f * sign,.27f,.52f * sign); Line(0,.8f * sign,-.27f,.52f * sign);
                    }
                    break;
                case HudIcon.Tag:
                    CornerBrackets(.37f);
                    Line(-.52f,0,.52f,0); break;
                case HudIcon.Cover:
                    Line(-.81f,.64f,.81f,.64f); Line(-.81f,-.64f,.81f,-.64f);
                    Line(-.81f,-.64f,-.81f,.64f); Line(.81f,-.64f,.81f,.64f);
                    Line(-.81f,.21f,.81f,.21f); Line(-.81f,-.21f,.81f,-.21f);
                    Line(0,.21f,0,.64f); Line(-.41f,-.21f,-.41f,.21f);
                    Line(.41f,-.21f,.41f,.21f); Line(0,-.64f,0,-.21f); break;
                case HudIcon.Probe:
                    Ring(.85f); Ring(.45f); Line(0,0,.62f,.56f); break;
                case HudIcon.Ecm:
                case HudIcon.Eccm:
                case HudIcon.Split:
                    Ring(.18f,0,.48f); Line(-.42f,-.83f,0,.24f); Line(0,.24f,.42f,-.83f); Line(-.23f,-.44f,.23f,-.44f);
                    Line(-.62f,.73f,-.71f,.42f); Line(-.71f,.42f,-.56f,.12f);
                    Line(.62f,.73f,.71f,.42f); Line(.71f,.42f,.56f,.12f);
                    if (icon is HudIcon.Eccm or HudIcon.Split) Line(-.82f,-.68f,.83f,.83f);
                    if (icon == HudIcon.Split) Line(-.83f,.83f,.82f,-.68f);
                    break;
                case HudIcon.Dice:
                case HudIcon.Initiative:
                    Line(-.68f,-.68f,.68f,-.68f); Line(.68f,-.68f,.68f,.68f); Line(.68f,.68f,-.68f,.68f); Line(-.68f,.68f,-.68f,-.68f);
                    if (icon == HudIcon.Initiative) Fill(InitiativePip);
                    else
                    {
                        Ring(.09f); Ring(.09f,-.34f,-.34f); Ring(.09f,.34f,.34f);
                    }
                    break;
                case HudIcon.Hit:
                    Ring(.8f);
                    Line(-.45f,-.03f,-.13f,-.33f); Line(-.13f,-.33f,.5f,.41f); break;
                case HudIcon.Confirm:
                    Line(-.6f,-.03f,-.19f,-.43f); Line(-.19f,-.43f,.68f,.52f); break;
                case HudIcon.Miss:
                    Line(-.58f,-.58f,.58f,.58f); Line(-.58f,.58f,.58f,-.58f); break;
                case HudIcon.Range:
                    Line(-.85f,0,.85f,0);
                    Line(-.85f,0,-.49f,.36f); Line(-.85f,0,-.49f,-.36f);
                    Line(.85f,0,.49f,.36f); Line(.85f,0,.49f,-.36f); break;
                case HudIcon.Woods:
                    Line(-.62f,-.3f,0,.82f); Line(0,.82f,.62f,-.3f); Line(.62f,-.3f,-.62f,-.3f); Line(0,-.3f,0,-.85f); break;
                case HudIcon.Water:
                    Fill(DropOutline); break;
                case HudIcon.Target:
                    CornerBrackets();
                    Line(-.43f,0,.43f,0,1.45f); Line(0,-.43f,0,.43f,1.45f); break;
                case HudIcon.Size:
                    Line(-.68f,-.66f,.69f,-.66f); Line(-.68f,-.66f,-.68f,.66f); Line(-.68f,.66f,.69f,.66f); Line(.69f,.66f,.69f,-.66f); break;
                case HudIcon.Score:
                    Ring(.76f); Line(0,-.44f,0,.44f); Line(-.33f,.18f,.33f,.18f); Line(-.33f,-.18f,.33f,-.18f); break;
                case HudIcon.Transport:
                    Line(-.72f,.45f,.72f,.45f); Line(-.72f,.45f,-.72f,-.29f); Line(-.72f,-.29f,.72f,-.29f);
                    Line(.72f,-.29f,.72f,.45f); Ring(.15f,-.47f,-.49f); Ring(.15f,.47f,-.49f); break;
                case HudIcon.Altitude:
                    Line(0,-.62f,0,.75f); Line(0,.75f,-.44f,.33f); Line(0,.75f,.44f,.33f); Line(-.61f,-.73f,.61f,-.73f); break;
                case HudIcon.Hold:
                    Line(-.28f,-.63f,-.28f,.63f); Line(.28f,-.63f,.28f,.63f); break;
                case HudIcon.Artillery:
                case HudIcon.Homing:
                case HudIcon.Narc:
                case HudIcon.Guide:
                    Line(-.67f,-.62f,.56f,.61f); Line(-.4f,-.76f,.78f,.41f); Line(.56f,.61f,.78f,.41f);
                    if (icon == HudIcon.Artillery) Line(-.86f,-.77f,.56f,-.77f);
                    if (icon == HudIcon.Homing) Line(.19f,.42f,.19f,.81f);
                    if (icon == HudIcon.Narc) Ring(.18f,-.62f,.38f);
                    if (icon == HudIcon.Guide) Ring(.24f,.43f,-.42f);
                    break;
                case HudIcon.End:
                    Line(-.61f,-.84f,-.61f,.75f); Line(-.61f,.75f,.65f,.75f);
                    Line(.65f,.75f,.38f,.35f); Line(.38f,.35f,.65f,0); Line(.65f,0,-.61f,0); break;
                case HudIcon.Skip:
                    Line(-.66f,-.67f,-.66f,.67f); Line(-.66f,.67f,.23f,0); Line(.23f,0,-.66f,-.67f); Line(.61f,-.67f,.61f,.67f); break;
                case HudIcon.Plus:
                    Line(0,-.58f,0,.58f);
                    goto case HudIcon.Minus;
                case HudIcon.Minus:
                    Line(-.58f,0,.58f,0); break;
                case HudIcon.Critical:
                    Line(-.75f,-.64f,.75f,-.64f); Line(.75f,-.64f,0,.79f); Line(0,.79f,-.75f,-.64f);
                    Line(0,-.23f,0,.29f); Ring(.06f,0,-.42f); break;
            }
        }
    }
}
