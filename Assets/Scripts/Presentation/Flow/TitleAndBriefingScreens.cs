using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.State;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectS.Presentation.Flow
{
    /// <summary>
    /// 타이틀 (CLAUDE.md 화면 흐름: 처음 실행 시, 스테이지 선택의 메뉴 → 타이틀로). 시작 → 스테이지 선택.
    /// 불러오기·옵션은 [미정] — 버튼만 두고 누를 수 없게 둔다. 끝내기는 게임을 닫는다 (에디터에서는 Play 를 멈춘다).
    /// </summary>
    public sealed class TitleScreen : MonoBehaviour
    {
        public event Action Started;

        public static TitleScreen Create(UiSkinAsset skin)
        {
            skin = skin != null ? skin : ScriptableObject.CreateInstance<UiSkinAsset>();
            var screen = new GameObject("Title").AddComponent<TitleScreen>();
            UiKit.EnsureEventSystem();
            var root = (RectTransform)UiKit.Canvas("TitleUi", 20, screen.transform).transform;

            UiKit.Panel("Background", root, new Color(0.04f, 0.05f, 0.08f)).Skin(skin.titleBackground).rectTransform.Fill();
            if (skin.titleShip != null)
            {
                var ship = UiKit.Picture(root, skin.titleShip, Color.clear);
                ship.rectTransform.PlaceAt(new Vector2(0.62f, 0.55f), Vector2.zero, skin.titleShip.rect.size);
            }

            if (skin.titleLogo != null)
            {
                var logo = UiKit.Picture(root, skin.titleLogo, Color.clear);
                logo.rectTransform.PlaceAt(new Vector2(0.08f, 0.72f), Vector2.zero, skin.titleLogo.rect.size);
                logo.rectTransform.pivot = new Vector2(0, 0.5f);
            }
            else
            {
                var logo = UiKit.Label(root, "Project S", 96, TextAnchor.MiddleLeft, UiKit.AccentColor);
                logo.rectTransform.PlaceAt(new Vector2(0.08f, 0.72f), Vector2.zero, new Vector2(900, 140));
                logo.rectTransform.pivot = new Vector2(0, 0.5f);
            }

            var menu = UiKit.Rect("Menu", root).PlaceAt(new Vector2(0.08f, 0.38f), Vector2.zero, new Vector2(360, 320));
            menu.pivot = new Vector2(0, 0.5f);
            var layout = menu.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;

            Add(menu, skin.titleStart, "시작", () => screen.Started?.Invoke(), true);
            Add(menu, skin.titleLoad, "불러오기", null, false);
            Add(menu, skin.titleOption, "옵션", null, false);
            Add(menu, skin.titleExit, "끝내기", Quit, true);
            return screen;
        }

        private static void Add(Transform parent, Sprite sprite, string text, Action onClick, bool enabled)
        {
            var button = UiKit.ImageButton(parent, sprite, text, onClick, 30);
            ((RectTransform)button.transform).sizeDelta = sprite != null ? sprite.rect.size * 1.4f : new Vector2(300, 64);
            if (sprite != null) button.image.color = Color.white;
            else button.image.color = new Color(0, 0, 0, 0);
            button.interactable = enabled;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>
    /// 출격 대기 (CLAUDE.md 화면 흐름): 스테이지 목표·몹 정보·맵 정보와 지금 편성. 캐릭터 변경·덱 변경 화면을 다녀오고, 전투 시작 → 배치.
    /// 보상은 없다 (결산 시안의 보상 칸은 임의).
    /// </summary>
    public sealed class BriefingScreen : FlowScreen
    {
        public event Action Back;
        public event Action ChangeCharacters;
        public event Action ChangeDeck;
        public event Action StartBattle;

        public static BriefingScreen Create(StageDefinitionAsset stage, IReadOnlyList<UnitDefinitionAsset> party,
            int deckSize, UiSkinAsset skin)
        {
            var screen = new GameObject("Briefing").AddComponent<BriefingScreen>();
            screen.BuildFrame($"출격 대기 — {stage.DisplayName}", skin);
            screen.SetSubtitle("편성을 확인하고 전투를 시작하세요");
            var s = screen.Skin;

            var columns = Row(screen.Content, 30);
            var left = Column(columns, 16);
            left.sizeDelta = new Vector2(1000, 780);

            string target = $"<size=26><b>스테이지 목표</b></size>\n{stage.Mission}\n" +
                            (stage.TurnLimit > 0 ? $"턴 제한 {stage.TurnLimit}턴   " : "") + $"출전 {stage.PartySize}명";
            Panel(left, s.briefingTargetPanel, target, 190);

            var mobs = stage.Enemies.Where(e => e.unit != null).GroupBy(e => e.unit).ToList();
            var mobPanel = Panel(left, s.briefingMobPanel, "<size=26><b>몹 정보</b></size>", 90 + mobs.Count * 76);
            int row = 0;
            foreach (var group in mobs)
            {
                var unit = group.Key;
                var line = UiKit.Rect("Mob", mobPanel.transform).Place(new Vector2(0, 1), Vector2.one,
                    new Vector2(24, -130 - row * 76), new Vector2(-24, -60 - row * 76));
                var pic = UiKit.Picture(line, unit.BoardSprite, unit.Color);
                pic.rectTransform.Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(64, 0));
                UiKit.Label(line, $"{unit.DisplayName} ×{group.Count()}  <color=#a0a6b0>{GameText.Grade(unit.Grade)}</color>   " +
                                  $"HP {unit.MaxHp}  공격력 {unit.Attack}  방어력 {unit.Defense}  이동 {unit.MoveTiles}  범위 {unit.AttackAreaSize}×{unit.AttackAreaSize}", 20)
                    .rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(80, 0), Vector2.zero);
                row++;
            }

            Panel(left, s.briefingMapPanel, $"<size=26><b>맵 정보</b></size>\n{stage.Width}×{stage.Height}", 150);

            var right = Column(columns, 16);
            right.sizeDelta = new Vector2(620, 780);
            var partyText = string.Join("\n", party.Select((u, i) => $"{i + 1}. {u.DisplayName}   <color=#a0a6b0>HP {u.MaxHp} · 공 {u.Attack} · 방 {u.Defense}</color>"));
            var partyPanel = Panel(right, null, $"<size=26><b>출전 캐릭터</b></size>\n{partyText}", 300);
            var portraits = Row(partyPanel.transform, 8, TextAnchor.LowerLeft);
            portraits.Place(Vector2.zero, new Vector2(1, 0.45f), new Vector2(20, 10), new Vector2(-20, 0));
            foreach (var unit in party)
            {
                var pic = UiKit.Picture(portraits, unit.BoardSprite, unit.Color);
                pic.rectTransform.sizeDelta = new Vector2(90, 110);
            }

            Panel(right, null, $"<size=26><b>덱</b></size>\n{deckSize}장 (캐릭터 카드 + 공용 카드)", 130);

            screen.AddButton("뒤로", () => screen.Back?.Invoke(), 160);
            screen.AddButton("캐릭터 변경", () => screen.ChangeCharacters?.Invoke(), 240);
            screen.AddButton("덱 변경", () => screen.ChangeDeck?.Invoke(), sprite: s.deckChangeButton);
            screen.AddButton("전투 시작", () => screen.StartBattle?.Invoke(), sprite: s.battleStartButton);
            return screen;
        }

        private static Image Panel(Transform parent, Sprite sprite, string text, float height)
        {
            var panel = UiKit.Panel("Panel", parent, UiKit.PanelColor).Skin(sprite);
            panel.rectTransform.sizeDelta = new Vector2(((RectTransform)parent).sizeDelta.x, height);
            UiKit.Label(panel.transform, text, 21, TextAnchor.UpperLeft)
                .rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(24, 14), new Vector2(-24, -14));
            return panel;
        }
    }
}
