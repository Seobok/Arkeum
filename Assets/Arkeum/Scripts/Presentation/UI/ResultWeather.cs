using UnityEngine;
using UnityEngine.UI;

namespace Arkeum.Production.Presentation.UI
{
    // A single UI mesh keeps the effect independent of world cameras and gameplay time.
    public sealed class ResultWeather : MaskableGraphic
    {
        private static readonly Vector2[] Petal =
        {
            new(-.95f, 0), new(-.3f, .48f), new(.62f, .56f), new(1, .25f),
            new(.79f, 0), new(1, -.27f), new(.4f, -.57f), new(-.38f, -.4f)
        };

        private static readonly Vector2[] Maple =
        {
            new(-.04f, -.31f), new(-.58f, -.59f), new(-.43f, -.2f), new(-1, .08f),
            new(-.52f, .16f), new(-.78f, .71f), new(-.24f, .43f), new(0, 1.12f),
            new(.24f, .43f), new(.78f, .71f), new(.52f, .16f), new(1, .08f),
            new(.43f, -.2f), new(.58f, -.59f), new(.04f, -.31f), new(0, -.91f)
        };

        private static readonly Vector2[] Glow =
        {
            new(1,0), new(.71f,.71f), new(0,1), new(-.71f,.71f),
            new(-1,0), new(-.71f,-.71f), new(0,-1), new(.71f,-.71f)
        };

        private bool raining;
        private float elapsed;

        public void Play(bool defeat)
        {
            raycastTarget = false;
            raining = defeat;
            elapsed = 0;
            SetVerticesDirty();
        }

        private void Update()
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, .1f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect area = rectTransform.rect;
            if (area.width < 80 || area.height < 80) return;

            // Repeatable local distribution without consuming gameplay random numbers.
            for (int i = 1; i <= (raining ? 172 : 57); i++)
            {
                float depth = Mathf.Repeat(i * .618034f, 1);
                float phase = Mathf.Repeat(i * .3819f + i * i * .013f, 1);
                float x = Mathf.Repeat(i * .75488f, 1);
                if (raining)
                {
                    float life = Mathf.Repeat(phase + elapsed * (.9f + depth * .84f), 1);
                    Vector2 tip = Position(area, .16f + .84f * x - life * .16f, life);
                    Color tint = new Color(.66f, .84f, 1, (.14f + depth * .34f) * Fade(life));
                    Vector2 tail = tip + new Vector2(.16f, 1) * (10 + depth * 24);
                    Vector2 width = Vector2.right * (.32f + .45f * depth);
                    int start = mesh.currentVertCount;
                    mesh.AddVert(tip - width, tint, Vector2.zero);
                    mesh.AddVert(tip + width, tint, Vector2.zero);
                    tint.a = 0;
                    mesh.AddVert(tail, tint, Vector2.zero);
                    mesh.AddTriangle(start, start + 2, start + 1);
                }
                else
                {
                    float life = Mathf.Repeat(phase + elapsed * (.12f + depth * .16f), 1);
                    Vector2 point = Position(area, .05f + .9f * x + .04f * Mathf.Sin(elapsed + i), .95f - life * .67f);
                    float pulse = .78f + .22f * Mathf.Sin(elapsed * 4 + i);
                    float size = (1 + depth * 1.6f) * pulse;
                    Color gold = new Color(1, .64f, .12f, Fade(life) * pulse);
                    Fan(mesh, Glow, point, Vector2.right * size * 4, 1, gold, new Color(1, .64f, .12f, 0));
                    Fan(mesh, Glow, point, Vector2.right * size, 1, new Color(1, 1, .8f, gold.a), gold);
                }
            }

            for (int i = 1; i <= (raining ? 13 : 24); i++)
            {
                float depth = Mathf.Repeat(i * .618034f, 1);
                float life = Mathf.Repeat(i * .41421f + elapsed * (.085f + .075f * depth), 1);
                float sway = elapsed * (1.4f + depth) + i * 4;
                float x = i * .75488f + life * (raining ? -.28f : .41f) + .05f * Mathf.Sin(sway);
                Vector2 point = Position(area, x, life + .013f * Mathf.Sin(sway * 2));
                float angle = i + .85f * Mathf.Sin(sway) + elapsed * (depth - .5f);
                float size = (raining ? 7 : 3) + depth * (raining ? 7 : 5);
                Vector2 axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size;
                Color tint = raining ? new Color(.91f, .21f, .085f) : new Color(1, .76f, .81f);
                tint.a = Fade(life) * Fade(Mathf.Repeat(x, 1)) * (.6f + .4f * depth);
                float title = Mathf.Clamp01((210 - Mathf.Abs(point.x - area.center.x)) / 45);
                tint.a *= 1 - .72f * title * Mathf.Clamp01((.43f - life) / .08f);
                Color light = Color.Lerp(tint, raining ? Color.yellow : Color.white, raining ? .12f : .65f);
                light.a = tint.a;
                Fan(mesh, raining ? Maple : Petal, point, axis, .65f + .35f * Mathf.Cos(sway * 1.7f), light, tint);
            }
        }

        private static float Fade(float life) => Mathf.Clamp01(Mathf.Min(life, 1 - life) * 9);

        private static Vector2 Position(Rect area, float x, float down) =>
            new(area.xMin + 30 + Mathf.Repeat(x, 1) * (area.width - 60),
                area.yMax - 38 - down * (area.height - 64));

        private static void Fan(VertexHelper mesh, Vector2[] shape, Vector2 center,
            Vector2 axis, float tilt, Color inner, Color outer)
        {
            int start = mesh.currentVertCount;
            Vector2 normal = Vector2.Perpendicular(axis) * tilt;
            mesh.AddVert(center, inner, Vector2.zero);
            foreach (Vector2 p in shape)
                mesh.AddVert(center + axis * p.x + normal * p.y, outer, Vector2.zero);
            for (int i = 0; i < shape.Length; i++)
                mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % shape.Length);
        }
    }
}
