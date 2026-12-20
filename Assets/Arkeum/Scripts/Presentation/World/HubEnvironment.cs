using System.Collections.Generic;
using Arkeum.Production.Gameplay.Map;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Arkeum.Production.Presentation.World
{
    [System.Serializable]
    public sealed class HubArt
    {
        public Sprite[] slate, water;
        public Sprite bank, pier, stair, soil, crest, pine, blossom, bush, grass, rocks, lotus;
        public Sprite shrine, memorial, library, pavilion, bell, forge, shop, gate, ferry, altar;
        public Sprite lantern, fire, light, pixel, petal;
    }

    // Runtime tiles are shared across cells, and released together with the hub.
    internal sealed class HubWater : TileBase
    {
        public Sprite[] frames;

        public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData data)
        {
            data.sprite = frames[0];
            data.color = Color.white;
            data.transform = Matrix4x4.identity;
        }

        public override bool GetTileAnimationData(Vector3Int position, ITilemap tilemap, ref TileAnimationData data)
        {
            data.animatedSprites = frames;
            data.animationSpeed = 5;
            data.animationStartTime = Mathf.Abs(position.x * 3 + position.y) % frames.Length / 5f;
            return true;
        }
    }

    public sealed class HubEnvironment : MonoBehaviour
    {
        private const int Left = -11, Bottom = -23, Width = 23, Height = 48;
        private readonly List<TileBase> tiles = new();
        private readonly List<SpriteRenderer> lights = new();
        private readonly List<Transform> bells = new();
        private readonly List<Mote> particles = new();
        private static readonly Color Amber = new Color(1, .51f, .12f);
        private static readonly Color Jade = new Color(.18f, 1, .84f);
        private static readonly Color Violet = new Color(.64f, .34f, 1);
        private HubArt art;
        private Transform boat, flame;
        private float time;

        private enum Kind { Firefly, Petal, Smoke, Fog, Spark, Spirit, Reflection, Curse }

        private struct Mote
        {
            public SpriteRenderer sprite;
            public Kind kind;
            public Vector2 origin;
            public Color color;
            public float phase;
        }

        public Bounds Build(HubArt sprites, MapDefinition map)
        {
            art = sprites;
            var walk = new HashSet<Vector2Int>(map.WalkableCells);
            BuildGround(walk);
            Add(art.crest, 0, 0, -7);
            Landscape(walk);
            Facilities();
            Tick();
            return new Bounds(new Vector3(0, .5f), new Vector3(Width, Height, 1));
        }

        private Tile StaticTile(Sprite sprite)
        {
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;
            tile.colliderType = Tile.ColliderType.None;
            tiles.Add(tile);
            return tile;
        }

        private static bool River(int x, int y) =>
            y <= -14 || y < -4 && x < -2 || y <= -11 && Mathf.Abs(x) >= 3;

        private void BuildGround(HashSet<Vector2Int> walk)
        {
            var ground = new GameObject("Ground 16px", typeof(Tilemap), typeof(TilemapRenderer));
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = new Vector3(-.5f, -.5f);
            ground.GetComponent<TilemapRenderer>().sortingOrder = -10;
            var paving = System.Array.ConvertAll(art.slate, StaticTile);
            var soil = StaticTile(art.soil);
            var river = ScriptableObject.CreateInstance<HubWater>();
            river.frames = art.water;
            tiles.Add(river);
            var cells = new TileBase[Width * Height];
            for (int y = Bottom; y < Bottom + Height; y++)
            for (int x = Left; x < Left + Width; x++)
            {
                int index = (y - Bottom) * Width + x - Left;
                if (walk.Contains(new Vector2Int(x, y)))
                    cells[index] = paving[Mathf.Abs(x * 13 + y * 7 + x * y) % paving.Length];
                else
                    cells[index] = River(x, y) ? river : soil;
            }
            ground.GetComponent<Tilemap>().SetTilesBlock(new BoundsInt(Left, Bottom, 0, Width, Height, 1), cells);
        }

        private SpriteRenderer Add(Sprite sprite, float x, float y, int order = 0)
        {
            var obj = new GameObject(sprite.name, typeof(SpriteRenderer));
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = new Vector3(x, y);
            var renderer = obj.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        private void Landscape(HashSet<Vector2Int> walk)
        {
            var rng = new System.Random(712);
            for (int y = 23; y >= -17; y--)
            for (int x = -10; x <= 10; x++)
            {
                if (walk.Contains(new Vector2Int(x, y))) continue;
                if (River(x, y))
                {
                    if (rng.Next(12) == 0 && (x < -5 || y < -10))
                        Add(art.lotus, x, y, -5);
                    continue;
                }
                int a = Mathf.Abs(x);
                if (a >= 7 || y >= 18 || (a >= 5 && y >= 5 && y <= 7) ||
                    (a == 2 && y >= -6 && y <= -5) || (a >= 3 && y <= -4 && y >= -7 && x > 0))
                {
                    if ((x + y) % 2 == 0)
                    {
                        var tree = Add(rng.Next(5) == 0 ? art.blossom : art.pine, x, y + .5f, -4);
                        tree.flipX = x > 0;
                        tree.color = y >= 18 ? new Color(.46f,.58f,.72f) : new Color(.8f,.87f,.98f);
                        continue;
                    }
                }
                if (rng.Next(3) != 0)
                    Add(rng.Next(4) switch { 0 => art.rocks, 1 => art.grass, _ => art.bush }, x, y, -6);
            }

            // Stone landing edging, a timber pier and a stair down to the water.
            for (int i = -1; i <= 1; i++)
            {
                Add(art.stair, i, -12, -1);
                Add(art.stair, i, -13, -1);
                Add(art.pier, -3.5f + i, -9.35f, -3);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 4; i++)
                    Add(art.bank, side * 2, -10 - i, -2);
                Add(art.blossom, side * 3.25f, -11.6f, 1).flipX = side > 0;
                Add(art.rocks, side * 3.2f, -12.9f, 0);
                Add(art.bush, side * 2, -13.3f, 0);
                Add(art.grass, side * 2, -12.7f, 2);
                Add(art.blossom, side * 3.45f, -5.1f, -2);
                Add(art.blossom, side * 4.8f, 3.15f, -2);
                Add(art.blossom, side * 3.6f, 14.75f);
                Add(art.pine, side * 1.75f, 9.9f, -4);
                Add(art.grass, side * 1.7f, 9.2f, -3);
                Add(art.rocks, side * 4.5f, -13.3f);
            }
            for (int i = 0; i < 84; i++)
            {
                float x = (float)rng.NextDouble() * 15 - 7.5f;
                float y = (float)rng.NextDouble() * 36 - 17;
                Emit(i % 4 == 0 ? Kind.Petal : Kind.Firefly, x, y, 1);
            }
            for (int i = 0; i < 19; i++)
                Emit(Kind.Fog, i % 2 == 0 ? -5 : 5, i * 2 - 18, 1);
        }

        private void Facilities()
        {
            // Doors and paths follow Hub.asset. The right-hand gate is entered at (4,-9).
            boat = Add(art.ferry, -4.125f, -8.1f).transform;
            Add(art.gate, 4.25f, -8);
            Add(art.altar, 0, -11);
            Emit(Kind.Smoke, 0, -10.4f, 6);
            Emit(Kind.Spirit, 4.25f, -8.5f, 13);
            Emit(Kind.Reflection, -4.25f, -10.4f, 11);
            Emit(Kind.Reflection, 0, -15.5f, 22);
            Light(0, -10.9f, Amber);
            Light(4.25f, -8.65f, Jade);
            Light(-3.25f, -7.85f, Amber);

            Add(art.forge, -4.94f, 0);
            flame = Add(art.fire, -5.12f, -.2f, 3).transform;
            Light(-5.12f, -.2f, Amber);
            Emit(Kind.Spark, -5.1f, -.2f, 9);
            Add(art.shop, 4.94f, 0);
            Light(4, 0, Amber);

            Add(art.pavilion, 0, 6.25f);
            for (int i = -3; i <= 3; i++)
                bells.Add(Add(art.bell, i * .625f, 5.875f, 2).transform);
            Add(art.memorial, -5.5f, 9.75f);
            Add(art.library, 5.25f, 10);
            Add(art.shrine, 0, 15.5f);
            for (int side = -1; side <= 1; side += 2)
            {
                Lantern(2 * side, -6.85f);
                Lantern(2.75f * side, 4.95f);
                Lantern(2 * side, 13.9f);
                Light(2.4f * side, 15, Violet);
                Emit(Kind.Curse, side * 2.6f, 14, 9);
            }
        }

        private void Lantern(float x, float y)
        {
            Add(art.lantern, x, y, 4);
            Light(x, y + .13f, Amber);
        }

        private void Light(float x, float y, Color color)
        {
            var glow = Add(art.light, x, y, 8);
            glow.color = color;
            lights.Add(glow);
        }

        private void Emit(Kind kind, float x, float y, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Sprite shape = kind switch
                {
                    Kind.Fog or Kind.Smoke or Kind.Curse => art.light,
                    Kind.Petal => art.petal,
                    _ => art.pixel
                };
                var sprite = Add(shape, x, y, 12);
                Color tint = kind switch
                {
                    Kind.Spirit or Kind.Reflection => Jade,
                    Kind.Smoke or Kind.Fog => new Color(.65f,.79f,1),
                    Kind.Petal => new Color(1,.56f,.71f),
                    Kind.Curse => Violet,
                    Kind.Spark => Amber,
                    _ => new Color(1,.88f,.37f)
                };
                particles.Add(new Mote { sprite = sprite, kind = kind, origin = new Vector2(x,y),
                    phase = particles.Count * .61803399f, color = tint });
            }
        }

        private void Update()
        {
            if (Time.deltaTime <= 0 || boat == null) return;
            time += Time.deltaTime;
            Tick();
        }

        private void Tick()
        {
            boat.localPosition = new Vector3(-4.125f, -8.1f + .065f * Mathf.Sin(time * 1.7f));
            boat.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(time * 1.2f) * 1.4f);
            flame.localScale = new Vector3(.83f + .14f * Mathf.Sin(time * 19), .7f + .21f * Mathf.Sin(time * 14), 1);
            for (int i = 0; i < bells.Count; i++)
            {
                float swing = Mathf.Sin(time * 2.7f + i * .5f) * (3 + 4 * Mathf.Sin(time * .8f));
                bells[i].localRotation = Quaternion.Euler(0, 0, swing);
                bells[i].localPosition = new Vector3((i - 3) * .625f + swing * .009f, 5.875f);
            }
            for (int i = 0; i < lights.Count; i++)
            {
                float pulse = Mathf.Sin(time * 3.1f + i) * .05f + Mathf.Sin(time * 8.3f + i * 3) * .04f;
                lights[i].transform.localScale = Vector3.one * (.86f + pulse);
                Color tint = lights[i].color;
                tint.a = .35f + pulse;
                lights[i].color = tint;
            }
            foreach (var particle in particles) Animate(particle);
        }

        private void Animate(Mote m)
        {
            float seed = m.phase * 6.283f;
            float wave = Mathf.Sin(seed + time);
            float speed = m.kind switch
            {
                Kind.Spark => 1.2f, Kind.Smoke => .55f, Kind.Spirit => .52f,
                Kind.Curse => .3f, Kind.Reflection => .64f, _ => .12f
            };
            float life = Mathf.Repeat(m.phase + time * speed, 1);
            float alpha = Mathf.Sin(life * Mathf.PI);
            Vector2 pos = m.origin;
            Vector3 scale = Vector3.one;
            switch (m.kind)
            {
                case Kind.Fog:
                    pos.x += wave;
                    scale = new Vector3(2.6f, .52f, 1);
                    alpha *= .135f;
                    break;
                case Kind.Smoke:
                case Kind.Curse:
                    pos += new Vector2(wave * life * .48f, life * 1.9f);
                    scale *= (.08f + life * .25f) * (m.kind == Kind.Curse ? 2 : 1);
                    alpha *= .48f;
                    break;
                case Kind.Petal:
                    pos += new Vector2(.75f * wave + life, 2 - 4 * life);
                    m.sprite.transform.localRotation = Quaternion.Euler(0, 0, time * 90 + seed);
                    break;
                case Kind.Firefly:
                    pos += new Vector2(wave, Mathf.Cos(seed * 3 + time * .65f)) * .58f;
                    alpha *= .7f + .3f * Mathf.Sin(time * 4 + seed);
                    break;
                case Kind.Reflection:
                    pos += new Vector2(wave * .52f, Mathf.Cos(seed) * .84f);
                    scale.x = 2 + alpha * 6;
                    alpha *= .58f;
                    break;
                case Kind.Spirit:
                    float radius = .15f + .39f * life;
                    pos += new Vector2(Mathf.Cos(time * 2 + seed), Mathf.Sin(time * 2 + seed)) * radius;
                    break;
                case Kind.Spark:
                    pos += new Vector2(wave * .38f, 1.2f * life);
                    break;
            }
            m.sprite.transform.localPosition = pos;
            m.sprite.transform.localScale = scale;
            m.color.a = alpha;
            m.sprite.color = m.color;
        }

        private void OnDestroy()
        {
            foreach (var tile in tiles) Destroy(tile);
        }
    }
}
