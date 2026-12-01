using System;
using ProjectS.Core;
using ProjectS.Core.Display;
using ProjectS.Presentation.Definitions;
using UnityEngine;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 전장의 말 하나. 표시 값(UnitDisplay)을 받아 그리기만 한다.
    /// HP 바: 밝은 칸 = 현재 HP, 어두운 칸 = 예약된 행동이 모두 실행된 뒤의 예상 HP 까지 줄어들 부분.
    /// 예상 위치가 현재 위치와 다르면 그 칸에 반투명 그림자를 둔다 (예상 장부, 5장).
    /// 연출이 재생 중이면(Overridden) 위치·투명도는 연출이 정한다.
    /// </summary>
    public sealed class UnitView : MonoBehaviour
    {
        private const float BarWidth = 0.84f;

        private SpriteRenderer body;
        private SpriteRenderer ring;
        private SpriteRenderer ghost;
        private SpriteRenderer barBack;
        private SpriteRenderer barProjected;
        private SpriteRenderer barCurrent;
        private Color baseColor;
        private float flash;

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

            bool hasArt = asset != null && asset.BoardSprite != null;
            var teamColor = team == Team.Player ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.4f, 0.35f);
            view.baseColor = hasArt ? Color.white : asset != null && asset.Color != Color.white ? asset.Color : teamColor;

            view.ring = RuntimeSprites.Renderer("Ring", go.transform, RuntimeSprites.Circle, teamColor, 10, Vector3.zero, 0.95f);
            view.body = RuntimeSprites.Renderer("Body", go.transform, hasArt ? asset.BoardSprite : RuntimeSprites.Circle,
                view.baseColor, 11, Vector3.zero, hasArt ? 1f : 0.78f);
            view.barBack = RuntimeSprites.Renderer("HpBack", go.transform, RuntimeSprites.Square, new Color(0, 0, 0, 0.8f), 12,
                new Vector3(0, -0.42f, 0));
            view.barBack.transform.localScale = new Vector3(BarWidth + 0.04f, 0.12f, 1f);
            view.barProjected = RuntimeSprites.Renderer("HpProjected", go.transform, RuntimeSprites.Square, new Color(0.9f, 0.75f, 0.2f, 0.9f), 13,
                new Vector3(0, -0.42f, 0));
            view.barCurrent = RuntimeSprites.Renderer("HpCurrent", go.transform, RuntimeSprites.Square,
                team == Team.Player ? new Color(0.35f, 0.9f, 0.45f) : new Color(0.95f, 0.3f, 0.3f), 14, new Vector3(0, -0.42f, 0));

            view.ghost = RuntimeSprites.Renderer("Ghost", parent, RuntimeSprites.Circle, new Color(teamColor.r, teamColor.g, teamColor.b, 0.3f), 9,
                Vector3.zero, 0.7f);
            view.ghost.enabled = false;
            return view;
        }

        public Vector3 WorldPosition => transform.position;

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

            float max = Mathf.Max(1, u.MaxHp);
            SetBar(barCurrent, Mathf.Clamp01(Mathf.Min(u.Hp, u.ProjectedHp) / max));
            SetBar(barProjected, Mathf.Clamp01(u.Hp / max));

            bool ghostShown = Visible && !u.ProjectedDefeated && u.ProjectedPosition.HasValue &&
                              !Nullable.Equals(u.Position, u.ProjectedPosition);
            ghost.enabled = ghostShown;
            if (ghostShown) ghost.transform.position = BoardView.World(u.ProjectedPosition.Value);
        }

        private static void SetBar(SpriteRenderer bar, float fraction)
        {
            bar.transform.localScale = new Vector3(BarWidth * fraction, 0.08f, 1f);
            bar.transform.localPosition = new Vector3(-BarWidth * (1f - fraction) / 2f, -0.42f, 0f);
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

        public void Flash() => flash = 1f;

        public void SetAlpha(float alpha)
        {
            var c = body.color;
            body.color = new Color(c.r, c.g, c.b, alpha);
            var r = ring.color;
            ring.color = new Color(r.r, r.g, r.b, alpha);
        }

        private void Update()
        {
            if (flash <= 0f) return;
            flash = Mathf.Max(0f, flash - Time.deltaTime * 4f);
            var c = Color.Lerp(baseColor, Color.white, flash);
            body.color = new Color(c.r, c.g, c.b, body.color.a);
        }

        private void OnDestroy()
        {
            if (ghost != null) Destroy(ghost.gameObject);
        }
    }
}
