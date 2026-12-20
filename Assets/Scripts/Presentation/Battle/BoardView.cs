using System.Collections.Generic;
using ProjectS.Core;
using ProjectS.Core.Display;
using ProjectS.Presentation.Definitions;
using UnityEngine;

namespace ProjectS.Presentation.Battle
{
    public enum TileMark
    {
        None,
        /// <summary>이동할 수 있는 칸</summary>
        Reach,
        /// <summary>제안된 이동 경로</summary>
        Path,
        /// <summary>카드 단계의 거리 조건 안 (공격 범위 등)</summary>
        Range,
        /// <summary>지금 고를 수 있는 대상</summary>
        Target,
        /// <summary>배치할 수 있는 칸</summary>
        Deploy,
        /// <summary>이미 고른 대상</summary>
        Chosen,
        /// <summary>가리킨 칸에 범위 효과를 쓰면 맞을 칸 (포격 등)</summary>
        Area,
    }

    /// <summary>기술 완성본용 그림: 흰 사각형·원 스프라이트를 코드로 만든다. 아트가 들어오면 이 자리를 바꾼다.</summary>
    public static class RuntimeSprites
    {
        private static Sprite square;
        private static Sprite circle;

        public static Sprite Square => square != null ? square : square = Make(Texture(8, false), 8);
        public static Sprite Circle => circle != null ? circle : circle = Make(Texture(64, true), 64);

        private static Texture2D Texture(int size, bool round)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float a = 1f;
                if (round)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    a = Mathf.Clamp01(r - d);
                }

                tex.SetPixel(x, y, new Color(1, 1, 1, a));
            }

            tex.Apply();
            return tex;
        }

        private static Sprite Make(Texture2D tex, int pixelsPerUnit) =>
            Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);

        /// <summary>그림의 긴 변이 size(월드 유닛)가 되게 맞추는 배율. PPU 와 상관없이 칸에 맞춘다 (PPU [미정], 14.3.2).</summary>
        public static float FitScale(Sprite sprite, float size)
        {
            if (sprite == null) return size;
            var bounds = sprite.bounds.size;
            float longest = Mathf.Max(bounds.x, bounds.y);
            return longest <= 0f ? size : size / longest;
        }

        public static SpriteRenderer Renderer(string name, Transform parent, Sprite sprite, Color color, int order, Vector3 local,
            float scale = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }
    }

    /// <summary>
    /// 전장 그림. 장부를 모른다 — 표시 창구의 스냅샷(DisplaySnapshot)으로 그리고, 연출(BoardPresenter)이 재생 중인 유닛은 연출에 맡긴다.
    /// 좌표: 칸 (x, y) 의 가운데가 월드 (x, −y). 1칸 = 1유닛 (1.1). 기획 y 가 클수록 화면 아래다.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        private static readonly Color TileA = new Color(0.30f, 0.38f, 0.30f);
        private static readonly Color TileB = new Color(0.27f, 0.34f, 0.27f);

        private readonly Dictionary<UnitId, UnitView> units = new Dictionary<UnitId, UnitView>();
        private readonly Dictionary<MapObjectId, SpriteRenderer> objects = new Dictionary<MapObjectId, SpriteRenderer>();
        private SpriteRenderer[,] marks;
        private SpriteRenderer[,] area;
        private SpriteRenderer hover;
        private readonly List<SpriteRenderer> dots = new List<SpriteRenderer>();
        private SpriteRenderer ghost;
        private SpriteClip ghostClip;
        private float ghostTime;

        private const float DotSpacing = 0.25f;

        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <param name="ground">바닥 타일 그림 (스테이지 정의). 없으면 색 칸.</param>
        public void Build(int width, int height, Sprite ground = null)
        {
            Width = width;
            Height = height;
            marks = new SpriteRenderer[width, height];
            area = new SpriteRenderer[width, height];
            var tiles = new GameObject("Tiles").transform;
            tiles.SetParent(transform, false);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var pos = World(new GridCoord(x, y));
                if (ground != null)
                    RuntimeSprites.Renderer($"T{x},{y}", tiles, ground, (x + y) % 2 == 0 ? Color.white : new Color(0.9f, 0.9f, 0.9f), 0, pos,
                        RuntimeSprites.FitScale(ground, 1f));
                else
                    RuntimeSprites.Renderer($"T{x},{y}", tiles, RuntimeSprites.Square, (x + y) % 2 == 0 ? TileA : TileB, 0, pos, 0.97f);
                var mark = RuntimeSprites.Renderer($"M{x},{y}", tiles, RuntimeSprites.Square, Color.clear, 1, pos, 0.97f);
                mark.enabled = false;
                marks[x, y] = mark;
                var reach = RuntimeSprites.Renderer($"A{x},{y}", tiles, RuntimeSprites.Square, Color.clear, 2, pos, 0.97f);
                reach.enabled = false;
                area[x, y] = reach;
            }

            hover = RuntimeSprites.Renderer("Hover", transform, RuntimeSprites.Square, new Color(1f, 1f, 1f, 0.18f), 4, Vector3.zero);
            hover.enabled = false;
            ghost = RuntimeSprites.Renderer("MoveGhost", transform, null, new Color(1f, 1f, 1f, 0.5f), 0, Vector3.zero);
            ghost.enabled = false;
        }

        // ---------------- 이동 예약 미리보기 ----------------

        /// <summary>
        /// 이동을 예약하는 동안(경유지를 찍고 확정 전): 경로 점선, 목적지의 반투명 말(이동 애니메이션), 목적지에서의 공격 범위.
        /// points 는 출발 칸부터 점선 끝까지 칸 순서(null 이면 점선 없음), ghostAt 은 반투명 말 자리(null 이면 없음),
        /// attackArea 는 공격 범위 칸 → 적이 있는지.
        /// </summary>
        public void SetMovePreview(IReadOnlyList<GridCoord> points, UnitView unit, GridCoord? ghostAt, IReadOnlyDictionary<GridCoord, bool> attackArea)
        {
            int used = 0;
            if (points != null)
                for (int i = 1; i < points.Count; i++)
                {
                    Vector3 a = World(points[i - 1]), b = World(points[i]);
                    int steps = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / DotSpacing));
                    for (int s = 1; s <= steps; s++)
                    {
                        if (used == dots.Count)
                            dots.Add(RuntimeSprites.Renderer("PathDot", transform, RuntimeSprites.Circle, new Color(1f, 1f, 1f, 0.9f), 6, Vector3.zero, 0.11f));
                        var dot = dots[used++];
                        dot.enabled = true;
                        dot.transform.position = Vector3.Lerp(a, b, s / (float)steps);
                    }
                }

            for (int i = used; i < dots.Count; i++) dots[i].enabled = false;

            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var r = area[x, y];
                r.enabled = attackArea != null && attackArea.TryGetValue(new GridCoord(x, y), out bool enemy);
                if (r.enabled) r.color = attackArea[new GridCoord(x, y)] ? new Color(1f, 0.25f, 0.2f, 0.5f) : new Color(1f, 0.5f, 0.3f, 0.2f);
            }

            bool show = ghostAt.HasValue && unit != null;
            var sprite = unit != null ? unit.IdleSprite : null;
            var clip = unit != null ? unit.Animations?.moveLoop : null;
            ghostClip = clip != null && !clip.IsEmpty ? clip : null;
            ghost.enabled = show && (sprite != null || ghostClip != null);
            if (!ghost.enabled) return;
            var at = World(ghostAt.Value);
            ghost.transform.position = at;
            ghost.sortingOrder = 20 + 1000 - Mathf.RoundToInt(at.y * 10f) - 1;
            if (ghostClip == null) ghost.sprite = sprite;
        }

        private void Update()
        {
            if (ghost == null || !ghost.enabled || ghostClip == null) return;
            ghostTime += Time.deltaTime;
            var frame = ghostClip.Frame(ghostTime, true);
            if (frame != null) ghost.sprite = frame;
        }

        public static Vector3 World(GridCoord c) => new Vector3(c.X, -c.Y, 0f);

        public bool TryCoordAt(Vector3 world, out GridCoord coord)
        {
            coord = new GridCoord(Mathf.RoundToInt(world.x), Mathf.RoundToInt(-world.y));
            return coord.X >= 0 && coord.Y >= 0 && coord.X < Width && coord.Y < Height;
        }

        /// <summary>가리킨 칸 표시. 그 칸을 가리는 앞 줄 말은 반투명하게 한다 (UnitView.Covers).</summary>
        public void SetHover(GridCoord? c)
        {
            hover.enabled = c.HasValue;
            if (c.HasValue) hover.transform.position = World(c.Value);
            foreach (var view in units.Values) view.SetFaded(c.HasValue && view.Covers(c.Value));
        }

        public void SetMarks(IReadOnlyDictionary<GridCoord, TileMark> wanted)
        {
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var kind = wanted != null && wanted.TryGetValue(new GridCoord(x, y), out var k) ? k : TileMark.None;
                var mark = marks[x, y];
                mark.enabled = kind != TileMark.None;
                if (mark.enabled) mark.color = MarkColor(kind);
            }
        }

        private static Color MarkColor(TileMark kind) => kind switch
        {
            TileMark.Reach => new Color(0.35f, 0.6f, 1f, 0.35f),
            TileMark.Path => new Color(0.4f, 1f, 0.5f, 0.6f),
            TileMark.Range => new Color(1f, 0.55f, 0.35f, 0.2f),
            TileMark.Target => new Color(1f, 0.3f, 0.25f, 0.55f),
            TileMark.Deploy => new Color(0.4f, 0.9f, 1f, 0.3f),
            TileMark.Chosen => new Color(1f, 0.9f, 0.2f, 0.6f),
            TileMark.Area => new Color(1f, 0.35f, 0.3f, 0.35f),
            _ => Color.clear,
        };

        public UnitView Unit(UnitId id) => units.TryGetValue(id, out var view) ? view : null;

        public IEnumerable<UnitView> Units => units.Values;

        public bool TryGetObjectPosition(MapObjectId id, out Vector3 world)
        {
            world = default;
            if (!objects.TryGetValue(id, out var sr) || !sr.enabled) return false;
            world = sr.transform.position;
            return true;
        }

        /// <summary>표시 값으로 다시 그린다. 연출이 쥐고 있는 유닛의 위치·투명도는 건드리지 않는다.</summary>
        public void Sync(DisplaySnapshot snapshot, BuiltBattle built)
        {
            foreach (var u in snapshot.Units)
            {
                if (!units.TryGetValue(u.Id, out var view))
                {
                    built.UnitAssets.TryGetValue(u.Id, out var asset);
                    view = UnitView.Create(transform, u.Id, u.Team, asset);
                    units[u.Id] = view;
                }

                view.Apply(u);
            }

            foreach (var o in snapshot.MapObjects)
            {
                if (!objects.TryGetValue(o.Id, out var sr))
                {
                    sr = RuntimeSprites.Renderer($"Object {o.Id}", transform, RuntimeSprites.Square,
                        o.IsTrap ? new Color(0.8f, 0.3f, 0.9f, 0.6f) : new Color(0.45f, 0.42f, 0.4f), 3, Vector3.zero, o.IsTrap ? 0.5f : 0.9f);
                    objects[o.Id] = sr;
                }

                sr.enabled = !o.IsDestroyed && o.Position.HasValue;
                if (o.Position.HasValue) sr.transform.position = World(o.Position.Value);
                if (o.IsTrap && o.IsTriggered) sr.color = new Color(0.5f, 0.2f, 0.6f, 0.5f);
            }
        }
    }
}
