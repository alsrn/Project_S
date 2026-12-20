using System;
using System.Collections.Generic;
using ProjectS.Core;
using ProjectS.Core.Display;
using ProjectS.Presentation.Definitions;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 전장의 말 하나. 표시 값(UnitDisplay)을 받아 그리기만 한다.
    /// HP 바: 밝은 칸 = 현재 HP, 어두운 칸 = 예약된 행동이 모두 실행된 뒤의 예상 HP 까지 줄어들 부분.
    /// 예상 위치가 현재 위치와 다르면 그 칸에 반투명 그림자를 둔다 (예상 장부, 5장).
    /// 연출이 재생 중이면(Overridden) 위치·투명도는 연출이 정한다.
    /// 말 그림은 가져오기 설정의 PPU(64)대로 그린다 — 1타일 = 1유닛 (1.1). 그림이 없으면 색 원.
    /// 말 그림의 피벗은 두 발목 사이다(DotPivots) — 말의 위치 = 칸 가운데 = 발. 그림은 위 칸으로 솟는다.
    /// 아래 줄에 선 말이 앞에 보이도록 말마다 SortingGroup 순서를 y 로 정한다.
    /// 도트 애니메이션(평타·피격·이동)은 정의 에셋의 프레임 묶음을 넘겨 그린다. 끝나면 말 그림(바라보는 방향)으로 돌아간다.
    /// </summary>
    public sealed class UnitView : MonoBehaviour
    {
        /// <summary>HP 바 폭 (칸). 시안처럼 칸보다 넓게.</summary>
        private const float BarWidth = 1.5f;


        private SpriteRenderer body;
        private SpriteRenderer ring;
        private SpriteRenderer ghost;
        private SpriteRenderer barBack;
        private SpriteRenderer barProjected;
        private SpriteRenderer barCurrent;
        private SpriteRenderer barShield;
        private SortingGroup sorting;
        private readonly List<SpriteRenderer> pips = new List<SpriteRenderer>();
        private string stackSignature;

        /// <summary>스택 막대: HP 바 아래, 줄마다 효과 하나 (최대 2줄).</summary>
        private const float PipTop = -0.535f, PipRowStep = 0.09f, PipHeight = 0.065f, PipGap = 0.03f;
        private Color baseColor;
        private Color flashColor;
        private float flash;
        private UnitDefinitionAsset asset;
        private bool hasArt;
        private Sprite idle;
        private SpriteClip clip;
        private SpriteClip nextLoop;
        private bool clipLoops;
        private float clipTime;
        private float alpha = 1f;
        private bool faded;

        /// <summary>가리킨 칸을 가릴 때의 투명도 [임시 연출값].</summary>
        private const float FadedAlpha = 0.35f;

        public UnitId Id { get; private set; }
        public Team Team { get; private set; }
        public bool Overridden { get; private set; }
        public bool Visible { get; private set; }
        public UnitDisplay Last { get; private set; }

        public static UnitView Create(Transform parent, UnitId id, Team team, UnitDefinitionAsset asset)
        {
            var go = new GameObject($"Unit {id}");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<UnitView>();
            view.Id = id;
            view.Team = team;
            view.sorting = go.AddComponent<SortingGroup>();
            view.sorting.sortingOrder = SortingBase;

            bool hasArt = asset != null && asset.BoardSprite != null;
            view.asset = asset;
            view.hasArt = hasArt;
            var teamColor = team == Team.Player ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.4f, 0.35f);
            view.baseColor = hasArt ? Color.white : asset != null && asset.Color != Color.white ? asset.Color : teamColor;
            view.flashColor = hasArt ? new Color(1f, 0.45f, 0.45f) : Color.white;

            // 그림이 있으면 고리는 발밑의 진영 표시(납작한 타원), 없으면 말 테두리
            view.ring = hasArt
                ? RuntimeSprites.Renderer("Ring", go.transform, RuntimeSprites.Circle, teamColor, 10, Vector3.zero)
                : RuntimeSprites.Renderer("Ring", go.transform, RuntimeSprites.Circle, teamColor, 10, Vector3.zero, 0.95f);
            if (hasArt) view.ring.transform.localScale = new Vector3(0.8f, 0.3f, 1f);
            view.body = RuntimeSprites.Renderer("Body", go.transform, hasArt ? asset.BoardSprite : RuntimeSprites.Circle,
                view.baseColor, 11, Vector3.zero, hasArt ? 1f : 0.78f);
            view.idle = hasArt ? asset.BoardSprite : null;
            view.barBack = RuntimeSprites.Renderer("HpBack", go.transform, RuntimeSprites.Square, new Color(0.03f, 0.05f, 0.07f, 0.9f), 12,
                new Vector3(0, -0.42f, 0));
            view.barBack.transform.localScale = new Vector3(BarWidth + 0.06f, 0.15f, 1f);
            view.barProjected = RuntimeSprites.Renderer("HpProjected", go.transform, RuntimeSprites.Square, new Color(0.9f, 0.75f, 0.2f, 0.9f), 13,
                new Vector3(0, -0.42f, 0));
            view.barCurrent = RuntimeSprites.Renderer("HpCurrent", go.transform, RuntimeSprites.Square,
                team == Team.Player ? new Color(0.05f, 0.82f, 0.92f) : new Color(0.88f, 0.16f, 0.16f), 14, new Vector3(0, -0.42f, 0));
            view.barShield = RuntimeSprites.Renderer("Shield", go.transform, RuntimeSprites.Square, new Color(0.92f, 0.95f, 1f, 0.95f), 14,
                new Vector3(0, -0.42f, 0));

            view.ghost = RuntimeSprites.Renderer("Ghost", parent, RuntimeSprites.Circle, new Color(teamColor.r, teamColor.g, teamColor.b, 0.3f), 9,
                Vector3.zero, 0.7f);
            view.ghost.enabled = false;
            return view;
        }

        public Vector3 WorldPosition => transform.position;

        /// <summary>그림의 가운데 (카메라가 말을 비출 때, 떠오르는 숫자 자리). 그림이 없으면 위치 그대로.</summary>
        public Vector3 Center => transform.position + (hasArt && idle != null ? new Vector3(0, idle.bounds.center.y, 0) : Vector3.zero);

        /// <summary>이름표 자리: 머리 위.</summary>
        public Vector3 LabelAnchor => transform.position + new Vector3(0, hasArt && idle != null ? idle.bounds.max.y + 0.12f : 0.62f, 0);

        /// <summary>말 그림의 높이 (월드 유닛). 카메라가 '캐릭터가 화면의 몇 분의 1' 을 잴 때 쓴다.</summary>
        public float ArtHeight => hasArt && idle != null ? idle.bounds.size.y : 1f;

        public UnitAnimations Animations => asset != null ? asset.Animations : null;

        /// <summary>지금 서 있는 그림 (바라보는 방향). 그림이 없으면 null.</summary>
        public Sprite IdleSprite => hasArt ? idle : null;

        public void Apply(UnitDisplay u)
        {
            Last = u;
            Visible = !u.IsDefeated && u.Position.HasValue;
            if (!Overridden)
            {
                gameObject.SetActive(Visible);
                if (u.Position.HasValue) transform.position = BoardView.World(u.Position.Value);
                SetAlpha(1f);
            }

            // 보호막은 HP 뒤에 흰 칸으로 잇는다. HP + 보호막이 최대 HP 를 넘으면 막대 전체를 그 합에 맞춘다
            float max = Mathf.Max(1, Mathf.Max(u.MaxHp, u.Hp + u.Shield));
            SetBar(barCurrent, Mathf.Clamp01(Mathf.Min(u.Hp, u.ProjectedHp) / max));
            SetBar(barProjected, Mathf.Clamp01(u.Hp / max));
            barShield.enabled = u.Shield > 0;
            if (u.Shield > 0) SetBar(barShield, Mathf.Clamp01(u.Shield / max), Mathf.Clamp01(u.Hp / max));

            bool ghostShown = Visible && !u.ProjectedDefeated && u.ProjectedPosition.HasValue &&
                              !Nullable.Equals(u.Position, u.ProjectedPosition);
            ghost.enabled = ghostShown;
            if (ghostShown) ghost.transform.position = BoardView.World(u.ProjectedPosition.Value);
        }

        /// <summary>막대 칸: 왼쪽 끝에서 start 만큼 띄우고 fraction 만큼 (둘 다 전체 폭의 비율).</summary>
        private static void SetBar(SpriteRenderer bar, float fraction, float start = 0f)
        {
            bar.transform.localScale = new Vector3(BarWidth * fraction, 0.1f, 1f);
            bar.transform.localPosition = new Vector3(-BarWidth / 2f + BarWidth * (start + fraction / 2f), -0.42f, 0f);
        }

        /// <summary>
        /// 스택형 효과의 가로 막대 (SP 막대의 가로판): HP 바 아래에 효과마다 한 줄, 칸 수 = 최대 스택, 찬 칸 = 지금 스택.
        /// 색은 효과마다 (GameText.StackColor). 값이 바뀔 때만 다시 그린다.
        /// </summary>
        public void SetStacks(IReadOnlyList<StackGauge> gauges)
        {
            string signature = gauges == null ? "" : string.Join(",", gauges);
            if (signature == stackSignature) return;
            stackSignature = signature;
            int used = 0;
            if (gauges != null)
                for (int row = 0; row < gauges.Count && row < 2; row++)
                {
                    var g = gauges[row];
                    float width = (BarWidth - PipGap * (g.Max - 1)) / g.Max;
                    var color = GameText.StackColor(g.Id);
                    for (int i = 0; i < g.Max; i++)
                    {
                        if (used == pips.Count) pips.Add(RuntimeSprites.Renderer("StackPip", transform, RuntimeSprites.Square, Color.white, 15, Vector3.zero));
                        var pip = pips[used++];
                        pip.enabled = true;
                        pip.color = i < g.Stacks ? color : new Color(0.05f, 0.06f, 0.08f, 0.85f);
                        pip.transform.localPosition = new Vector3(-BarWidth / 2f + width / 2f + i * (width + PipGap), PipTop - row * PipRowStep, 0f);
                        pip.transform.localScale = new Vector3(width, PipHeight, 1f);
                    }
                }

            for (int i = used; i < pips.Count; i++) pips[i].enabled = false;
        }

        public void SetSelected(bool selected)
        {
            var c = selected
                ? new Color(1f, 0.9f, 0.25f)
                : Team == Team.Player ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.4f, 0.35f);
            ring.color = new Color(c.r, c.g, c.b, ring.color.a);
        }

        // ---------------- 연출이 쓰는 함수 ----------------

        public void BeginOverride()
        {
            Overridden = true;
            gameObject.SetActive(true);
        }

        public void EndOverride() => Overridden = false;

        public void MoveTo(Vector3 world) => transform.position = world;

        private const int SortingBase = 20;

        /// <summary>아래(화면 앞) 줄의 말이 위에 그려지게. 타일·표시(0~9)보다는 항상 위.</summary>
        private void LateUpdate() => sorting.sortingOrder = SortingBase + 1000 - Mathf.RoundToInt(transform.position.y * 10f);

        public void Flash() => flash = 1f;

        /// <summary>움직이는 방향의 그림으로 바꾼다 (방향별 그림이 있는 말만). 화면 기준 방향.</summary>
        public void Face(Vector3 worldDelta)
        {
            if (!hasArt) return;
            var dir = Mathf.Abs(worldDelta.x) >= Mathf.Abs(worldDelta.y)
                ? new Vector2Int(Math.Sign(worldDelta.x), 0)
                : new Vector2Int(0, Math.Sign(worldDelta.y));
            var sprite = asset.BoardFacing(dir);
            if (sprite == null) return;
            idle = sprite;
            if (clip == null) body.sprite = sprite;
        }

        /// <summary>한 번 재생하고 말 그림으로 돌아간다. 비어 있으면 아무것도 하지 않는다.</summary>
        public void PlayOnce(SpriteClip once)
        {
            if (!hasArt || once == null || once.IsEmpty) return;
            clip = once;
            clipLoops = false;
            nextLoop = null;
            clipTime = 0f;
        }

        /// <summary>intro 를 한 번 재생한 뒤 loop 를 되풀이한다 (이동: 출발 → 지속). StopLoop 나 PlayOnce 로 끝낸다.</summary>
        public void PlayLoop(SpriteClip loop, SpriteClip intro = null)
        {
            if (!hasArt || loop == null || loop.IsEmpty) return;
            bool hasIntro = intro != null && !intro.IsEmpty;
            clip = hasIntro ? intro : loop;
            clipLoops = !hasIntro;
            nextLoop = hasIntro ? loop : null;
            clipTime = 0f;
        }

        public void StopLoop(SpriteClip outro = null)
        {
            if (outro != null && !outro.IsEmpty) PlayOnce(outro);
            else
            {
                clip = null;
                if (idle != null) body.sprite = idle;
            }
        }

        public void SetAlpha(float alpha)
        {
            this.alpha = alpha;
            var c = body.color;
            body.color = new Color(c.r, c.g, c.b, faded ? alpha * FadedAlpha : alpha);
            var r = ring.color;
            ring.color = new Color(r.r, r.g, r.b, alpha);
        }

        /// <summary>
        /// 마우스가 가리킨 칸을 이 말 그림이 가리는지 (2026-12-19 피드백 '주변 반투명'): 같은 열의 아래(화면 앞) 줄에 서 있고
        /// 그림 윗부분이 그 칸에 걸친다. 그림 칸은 좌우에 투명 여백이 있어(128px 칸 = 2타일) 옆 열은 보지 않는다 [임시].
        /// </summary>
        public bool Covers(GridCoord tile)
        {
            if (!gameObject.activeSelf) return false;
            var at = transform.position;
            int x = Mathf.RoundToInt(at.x), y = Mathf.RoundToInt(-at.y);
            return x == tile.X && y > tile.Y && body.bounds.max.y > BoardView.World(tile).y - 0.3f;
        }

        /// <summary>그림만 반투명하게 (발밑 고리·HP 바는 그대로). 연출이 정한 투명도에 곱한다.</summary>
        public void SetFaded(bool value)
        {
            if (faded == value) return;
            faded = value;
            SetAlpha(alpha);
        }

        private void Update()
        {
            AnimateClip(Time.deltaTime);
            if (flash <= 0f) return;
            flash = Mathf.Max(0f, flash - Time.deltaTime * 4f);
            var c = Color.Lerp(baseColor, flashColor, flash);
            body.color = new Color(c.r, c.g, c.b, body.color.a);
        }

        private void AnimateClip(float dt)
        {
            if (clip == null) return;
            clipTime += dt;
            if (!clipLoops && clipTime >= clip.Duration)
            {
                if (nextLoop != null)
                {
                    clip = nextLoop;
                    nextLoop = null;
                    clipLoops = true;
                    clipTime = 0f;
                }
                else
                {
                    clip = null;
                    if (idle != null) body.sprite = idle;
                    return;
                }
            }

            var frame = clip.Frame(clipTime, clipLoops);
            if (frame != null) body.sprite = frame;
        }

        private void OnDestroy()
        {
            if (ghost != null) Destroy(ghost.gameObject);
        }
    }
}
