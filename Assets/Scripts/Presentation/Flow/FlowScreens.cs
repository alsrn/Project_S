using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectS.Presentation.Flow
{
    /// <summary>
    /// 진행 단계 화면들의 공통 틀: 화면 전체 패널, 위쪽 제목, 가운데 내용, 아래쪽 버튼 줄. 기술 완성본용 임시 화면이다 (코드로 만든 uGUI).
    /// UI 작업 때 이 화면들을 프리팹으로 바꿔도 StageFlowController 가 부르는 공개 함수·이벤트는 그대로 둔다.
    /// </summary>
    public abstract class FlowScreen : MonoBehaviour
    {
        protected RectTransform Content { get; private set; }
        protected RectTransform Buttons { get; private set; }
        protected UiSkinAsset Skin { get; private set; }
        private Text subtitle;
        private Text titleText;

        /// <summary>화면 전체 캔버스만 만든다 (시안대로 직접 배치하는 화면용). 1920×1080 기준 좌표.</summary>
        protected RectTransform BuildCanvas(UiSkinAsset skin, int sortingOrder)
        {
            Skin = skin != null ? skin : ScriptableObject.CreateInstance<UiSkinAsset>();
            UiKit.EnsureEventSystem();
            return (RectTransform)UiKit.Canvas(GetType().Name, sortingOrder, transform).transform;
        }

        /// <summary>
        /// 화면 위에 뜨는 창 (캐릭터 편성·덱 변경): 뒤를 어둡게 덮고, 창 배경(popupBackground, 1683×805)을 (118,130) 에 둔다.
        /// 왼쪽 위에 뒤로 화살표 + 제목. 돌려주는 창 안 좌표는 창의 왼쪽 위 기준이다.
        /// </summary>
        protected RectTransform BuildPopup(UiSkinAsset skin, string title, Action onBack)
        {
            popupBack = onBack;
            var root = BuildCanvas(skin, 30);
            UiKit.Panel("Dim", root, new Color(0, 0, 0, 0.55f)).rectTransform.Fill();
            var panel = UiKit.Panel("Window", root, new Color(0.13f, 0.13f, 0.14f, 0.97f)).Skin(Skin.popupBackground);
            At(panel.rectTransform, 118, 130, 1683, 805);
            if (Skin.popupBackground == null)
                At(UiKit.Panel("Strip", panel.transform, new Color(0.93f, 0.93f, 0.93f)).rectTransform, 0, 0, 1683, 18);
            BackHeader(panel.rectTransform, title, 42, 44, onBack, 52);
            return panel.rectTransform;
        }

        /// <summary>뒤로 화살표 + 제목 (누르면 뒤로). 시안의 화살표·제목 그림은 검은 글자라(시안에서 흰색으로 덧칠) 흰 글자로 그린다.</summary>
        protected static void BackHeader(RectTransform parent, string title, float x, float y, Action onBack, int size)
        {
            var button = UiKit.Button(parent, "", () => onBack?.Invoke());
            button.image.color = Color.clear;
            At((RectTransform)button.transform, x, y, size * 0.6f + title.Length * size * 0.95f, size * 1.5f);
            var label = button.GetComponentInChildren<Text>();
            label.text = $"<size={size * 6 / 5}>‹</size> {title}";
            label.fontSize = size;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        /// <summary>1920×1080(또는 창) 기준 왼쪽 위 좌표·크기로 놓는다.</summary>
        protected static RectTransform At(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        protected static Text Bold(Text text)
        {
            text.fontStyle = FontStyle.Bold;
            return text;
        }

        /// <summary>밝은 회색 글자 버튼 (시안의 '캐릭터 편성' 버튼 — 그림이 없어 글자로).</summary>
        protected static Button TextButton(Transform parent, string text, Action onClick, int size)
        {
            var button = UiKit.Button(parent, text, onClick, size);
            button.image.color = new Color(0.86f, 0.86f, 0.87f, 0.95f);
            var label = button.GetComponentInChildren<Text>();
            label.color = new Color(0.12f, 0.12f, 0.14f);
            label.fontStyle = FontStyle.Bold;
            return button;
        }

        protected void BuildFrame(string title, UiSkinAsset skin, bool opaque = true)
        {
            var root = BuildCanvas(skin, 20);
            if (opaque) UiKit.Panel("Background", root, new Color(0.06f, 0.07f, 0.09f, 1f)).rectTransform.Fill();

            titleText = UiKit.Label(root, title, 44, TextAnchor.MiddleLeft, UiKit.AccentColor);
            titleText.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(60, -110), new Vector2(-60, -30));
            subtitle = UiKit.Label(root, "", 22, TextAnchor.MiddleLeft, UiKit.MutedText);
            subtitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(60, -150), new Vector2(-60, -110));

            Content = UiKit.Rect("Content", root).Place(Vector2.zero, Vector2.one, new Vector2(60, 140), new Vector2(-60, -170));
            Buttons = UiKit.Rect("Buttons", root).Place(Vector2.zero, new Vector2(1, 0), new Vector2(60, 30), new Vector2(-60, 120));
            var layout = Buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 20;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
        }

        protected void SetSubtitle(string text) => subtitle.text = text;

        private Action popupBack;

        /// <summary>창이면 Esc = 뒤로.</summary>
        protected virtual void Update()
        {
            if (popupBack == null) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) popupBack();
        }

        /// <summary>제목 자리에 그림을 쓴다 (그림이 있을 때만).</summary>
        protected void SetTitleImage(Sprite sprite)
        {
            if (sprite == null) return;
            titleText.enabled = false;
            var image = UiKit.Picture(titleText.transform.parent, sprite, Color.clear);
            image.rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(60, -100), new Vector2(0, -40));
            image.preserveAspect = true;
            image.rectTransform.pivot = new Vector2(0, 0.5f);
        }

        /// <param name="sprite">글자 있는 버튼 그림 (없으면 글자 버튼)</param>
        protected Button AddButton(string text, Action onClick, float width = 240, Sprite sprite = null)
        {
            var button = UiKit.ImageButton(Buttons, sprite, text, onClick, 26);
            ((RectTransform)button.transform).sizeDelta = sprite != null ? new Vector2(sprite.rect.width * 100f / sprite.rect.height, 100) : new Vector2(width, 80);
            return button;
        }

        protected static RectTransform Row(Transform parent, float spacing = 20, TextAnchor align = TextAnchor.UpperLeft)
        {
            var rect = UiKit.Rect("Row", parent).Fill();
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = align;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            return rect;
        }

        protected static RectTransform Column(Transform parent, float spacing = 12)
        {
            var rect = UiKit.Rect("Column", parent).Fill();
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            return rect;
        }
    }

    /// <summary>
    /// 스테이지 선택 = 출격 대기 (시안 '출격대기화면'): 왼쪽 스테이지 목록, 오른쪽 고른 스테이지의 이야기·목표·몹 정보,
    /// 아래 캐릭터 편성·전투 시작. 캐릭터 편성과 덱 변경은 이 화면 위에 뜨는 창이다.
    /// 앞 스테이지를 깨야 다음 스테이지가 열린다 [임시]. 보상은 없다 (시안의 보상 칸은 임의라 두지 않는다).
    /// </summary>
    public sealed class StageSelectScreen : FlowScreen
    {
        public event Action<int> StageSelected;
        public event Action CharacterSetup;
        public event Action StartBattle;
        public event Action ResetRequested;
        public event Action ToTitle;

        /// <summary>창(캐릭터 편성·덱 변경)이 떠 있으면 Esc 를 이 화면이 받지 않는다.</summary>
        public Func<bool> EscapeBlocked { get; set; }

        /// <summary>Esc: 타이틀로.</summary>
        protected override void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            if (EscapeBlocked != null && EscapeBlocked()) return;
            AskToTitle();
        }

        private ConfirmDialog dialog;

        /// <summary>타이틀로 나가기 전에 확인 창 (Esc·뒤로 화살표 모두).</summary>
        private void AskToTitle()
        {
            if (dialog != null || ConfirmDialog.LastClosedFrame == Time.frameCount) return;
            dialog = ConfirmDialog.Show("타이틀로 돌아가시겠습니까?", "타이틀로", () => ToTitle?.Invoke());
            dialog.Closed += () => dialog = null;
        }

        public static StageSelectScreen Create(GameCatalogAsset catalog, SaveStore save, int selected)
        {
            var screen = new GameObject("StageSelect").AddComponent<StageSelectScreen>();
            var root = screen.BuildCanvas(catalog.UiSkin, 20);
            var s = screen.Skin;
            UiKit.Panel("Background", root, new Color(0.08f, 0.09f, 0.1f)).Skin(s.stageSelectBackground).rectTransform.Fill();
            if (s.stageSelectFog != null) At(UiKit.Picture(root, s.stageSelectFog, Color.clear).rectTransform, 0, 0, s.stageSelectFog.rect.width, 1080);

            BackHeader(root, "STAGE SELECT", 64, 56, screen.AskToTitle, 40);

            // 왼쪽: 스테이지 목록
            float y = 148;
            for (int i = 0; i < catalog.Stages.Count; i++)
            {
                var stage = catalog.Stages[i];
                if (stage == null) continue;
                int index = i;
                bool unlocked = i == 0 || (catalog.Stages[i - 1] != null && save.IsCleared(catalog.Stages[i - 1].StageId));
                bool cleared = save.IsCleared(stage.StageId);
                bool chosen = i == selected;

                var button = UiKit.Button(root, "", () => screen.StageSelected?.Invoke(index));
                var rect = (RectTransform)button.transform;
                float height = chosen ? 178 : 89;
                At(rect, 64, y, chosen ? 460 : 368, height);
                if (chosen && s.stageButtonSelected != null)
                {
                    // 고른 칸 그림은 둘레에 빛·장식이 있다: 단단한 칸이 (35,33) 부터
                    button.image.color = Color.clear;
                    var art = UiKit.Picture(rect, s.stageButtonSelected, Color.clear);
                    art.preserveAspect = false;
                    art.rectTransform.PlaceAt(new Vector2(0, 1), new Vector2(-35, 33), s.stageButtonSelected.rect.size);
                    art.rectTransform.SetAsFirstSibling();
                }
                else if (chosen) button.image.color = new Color(0.3f, 0.5f, 0.7f);
                else button.image.Skin(s.stageButton);

                var label = button.GetComponentInChildren<Text>();
                label.text = $"STAGE {i + 1}" + (cleared ? "   <size=20><color=#7fd88a>CLEAR</color></size>" : "");
                label.fontSize = 38;
                label.fontStyle = FontStyle.Bold;
                label.alignment = chosen ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
                label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(36, 0), new Vector2(-10, chosen ? -34 : 0));
                label.transform.SetAsLastSibling();
                button.interactable = unlocked;
                y += height + 50;
            }

            var reset = UiKit.Button(root, "기록 지우기", () => screen.ResetRequested?.Invoke(), 16);
            reset.image.color = new Color(0, 0, 0, 0.35f);
            At((RectTransform)reset.transform, 64, 1030, 130, 34);

            if (selected >= 0 && selected < catalog.Stages.Count && catalog.Stages[selected] != null)
                screen.BuildInfo(root, catalog.Stages[selected], selected);
            return screen;
        }

        /// <summary>오른쪽: 이야기(map_info), 스테이지 목표(stage_target), 몹 정보(mob_info), 버튼.</summary>
        private void BuildInfo(RectTransform root, StageDefinitionAsset stage, int index)
        {
            var s = Skin;
            const float x = 1358, w = 503;

            var story = InfoPanel(root, s.briefingMapPanel, x, 150, w, 216);
            Bold(UiKit.Label(story, $"STAGE {index + 1}: {stage.DisplayName}", 24)).rectTransform
                .Place(new Vector2(0, 1), Vector2.one, new Vector2(22, -44), new Vector2(-12, -4));
            UiKit.Label(story, stage.Story, 19, TextAnchor.UpperLeft).rectTransform
                .Place(Vector2.zero, Vector2.one, new Vector2(22, 12), new Vector2(-22, -58));

            var target = InfoPanel(root, s.briefingTargetPanel, x, 390, w, 190);
            if (s.briefingTargetPanel == null)
                Bold(UiKit.Label(target, "스테이지 목표", 24)).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(22, -44), new Vector2(-12, -4));
            var goals = new List<string> { GameText.ObjectiveEnemies };
            if (stage.TurnLimit > 0) goals.Add(GameText.ObjectiveTurns(stage.TurnLimit));
            goals.Add(GameText.ObjectiveSurvive);
            goals.Add($"출전 {stage.PartySize}명");
            UiKit.Label(target, string.Join("\n", goals.Select(g => "•  " + g)), 19, TextAnchor.UpperLeft).rectTransform
                .Place(Vector2.zero, Vector2.one, new Vector2(30, 10), new Vector2(-20, -58));

            var mobs = InfoPanel(root, s.briefingMobPanel, x, 600, w, 134);
            if (s.briefingMobPanel == null)
                Bold(UiKit.Label(mobs, "몹 정보", 24)).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(22, -44), new Vector2(-12, -4));
            int slot = 0;
            foreach (var group in stage.Enemies.Where(e => e.unit != null).GroupBy(e => e.unit))
            {
                var unit = group.Key;
                var box = UiKit.Panel("Mob", mobs, new Color(0.13f, 0.13f, 0.14f));
                box.rectTransform.PlaceAt(new Vector2(0, 0), new Vector2(18 + slot * 70, 14), new Vector2(58, 58));
                var pic = UiKit.Picture(box.transform, unit.BoardSprite, unit.Color);
                pic.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(3, 3), new Vector2(-3, -3));
                var count = UiKit.Label(box.transform, $"×{group.Count()}", 15, TextAnchor.LowerRight);
                count.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-2, 0));
                count.gameObject.AddComponent<Outline>().effectColor = Color.black;
                slot++;
            }

            var names = stage.Enemies.Where(e => e.unit != null).GroupBy(e => e.unit)
                .Select(g => $"{g.Key.DisplayName} <color=#a0a6b0>{GameText.Grade(g.Key.Grade)}</color>");
            UiKit.Label(mobs, string.Join("   ", names), 16, TextAnchor.LowerLeft).rectTransform
                .Place(Vector2.zero, Vector2.one, new Vector2(30 + slot * 70, 18), new Vector2(-12, 0));

            var party = TextButton(root, "캐릭터 편성", () => CharacterSetup?.Invoke(), 34);
            At((RectTransform)party.transform, 1356, 915, 232, 100);
            var start = UiKit.ImageButton(root, s.battleStartButton, "전투시작", () => StartBattle?.Invoke(), 34);
            At((RectTransform)start.transform, 1606, 915, 250, 103);
        }

        private static RectTransform InfoPanel(Transform root, Sprite sprite, float x, float y, float w, float h)
        {
            var panel = UiKit.Panel("Info", root, new Color(0.1f, 0.1f, 0.11f, 0.9f)).Skin(sprite);
            panel.raycastTarget = false;
            return At(panel.rectTransform, x, y, w, h);
        }
    }

    /// <summary>
    /// 캐릭터 편성 창 (시안 CharaterSelectExample): 왼쪽 출전 인원, 가운데 고른 캐릭터의 정보, 오른쪽 캐릭터 목록.
    /// 목록을 누르면 정보가 바뀌고, 자리가 있으면 출전에 더한다. 출전 칸을 누르면 뺀다. 고른 순서 = 슬롯 순서 = 배치 순서 (12.5).
    /// </summary>
    public sealed class PartyScreen : FlowScreen
    {
        public event Action<List<UnitDefinitionAsset>> Confirmed;
        public event Action<List<UnitDefinitionAsset>> DeckRequested;
        public event Action Back;

        private readonly List<UnitDefinitionAsset> picked = new List<UnitDefinitionAsset>();
        private readonly List<(UnitDefinitionAsset unit, bool unlocked, Image line)> roster = new List<(UnitDefinitionAsset, bool, Image)>();
        private RectTransform pickedGrid;
        private RectTransform detail;
        private Text countText;
        private Button confirm;
        private UnitDefinitionAsset shown;
        private int size;

        public static PartyScreen Create(GameCatalogAsset catalog, int stageIndex, IEnumerable<UnitDefinitionAsset> initial)
        {
            var screen = new GameObject("Party").AddComponent<PartyScreen>();
            var stage = catalog.Stages[stageIndex];
            var panel = screen.BuildPopup(catalog.UiSkin, "캐릭터 편성", () => screen.Back?.Invoke());

            for (int i = 0; i < catalog.Characters.Count; i++)
                if (catalog.Characters[i] != null)
                    screen.roster.Add((catalog.Characters[i], catalog.IsUnlocked(i, stageIndex), null));
            int unlocked = screen.roster.Count(r => r.unlocked);
            screen.size = Math.Min(stage.PartySize, unlocked);
            foreach (var unit in initial)
                if (screen.roster.Any(r => r.unit == unit && r.unlocked) && screen.picked.Count < screen.size && !screen.picked.Contains(unit))
                    screen.picked.Add(unit);

            // 왼쪽: 출전 인원
            At(UiKit.Panel("Picked", panel, new Color(0.08f, 0.08f, 0.09f)).rectTransform, 47, 125, 820, 578);
            var header = UiKit.Panel("Header", panel, new Color(0.86f, 0.86f, 0.88f));
            At(header.rectTransform, 47, 125, 820, 34);
            screen.countText = Bold(UiKit.Label(header.transform, "", 24, TextAnchor.MiddleLeft, new Color(0.1f, 0.1f, 0.12f)));
            screen.countText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 0), Vector2.zero);
            screen.pickedGrid = At(UiKit.Rect("Grid", panel), 82, 198, 760, 490);
            var grid = screen.pickedGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(147, 225);
            grid.spacing = new Vector2(32, 25);

            // 가운데: 정보
            screen.detail = At(UiKit.Panel("Detail", panel, new Color(0.1f, 0.1f, 0.11f)).rectTransform, 912, 122, 338, 578);

            // 오른쪽: 목록
            At(UiKit.Panel("Roster", panel, new Color(0.1f, 0.1f, 0.11f)).rectTransform, 1302, 122, 335, 578);
            for (int i = 0; i < screen.roster.Count; i++)
            {
                var (unit, open, _) = screen.roster[i];
                var row = UiKit.Button(panel, "", () => screen.Pick(unit));
                row.image.color = new Color(0.16f, 0.16f, 0.17f);
                var rect = At((RectTransform)row.transform, 1323, 148 + i * 81, 295, 46);
                var face = PortraitCrop.Create(rect, unit.Portrait, unit.PortraitFace, unit.PortraitFaceSize, new Vector2(0.5f, 0.5f), 1.1f, Color.clear);
                face.GetComponent<RectTransform>().Place(new Vector2(0.55f, 0), Vector2.one);
                var label = row.GetComponentInChildren<Text>();
                label.text = unit.DisplayName;
                label.fontSize = 28;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(22, 0), Vector2.zero);
                label.transform.SetAsLastSibling();
                label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
                var line = UiKit.Panel("Line", rect, new Color(0.3f, 0.65f, 1f));
                line.rectTransform.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 3));
                line.raycastTarget = false;
                if (!open) row.image.color = new Color(0.1f, 0.1f, 0.1f);
                screen.roster[i] = (unit, open, line);
            }

            var deck = UiKit.ImageButton(panel, screen.Skin.deckChangeButton, "덱 변경", () => screen.DeckRequested?.Invoke(screen.picked.ToList()), 26);
            At((RectTransform)deck.transform, 675, 727, 152, 62);
            screen.confirm = UiKit.ImageButton(panel, screen.Skin.confirmButton, "확인", () => screen.Confirmed?.Invoke(screen.picked.ToList()), 26);
            At((RectTransform)screen.confirm.transform, 853, 727, 152, 62);

            screen.shown = screen.picked.FirstOrDefault() ?? screen.roster.Select(r => r.unit).FirstOrDefault();
            screen.Refresh();
            return screen;
        }

        private void Pick(UnitDefinitionAsset unit)
        {
            shown = unit;
            bool open = roster.Any(r => r.unit == unit && r.unlocked);
            if (open && !picked.Contains(unit) && picked.Count < size) picked.Add(unit);
            Refresh();
        }

        private void Remove(UnitDefinitionAsset unit)
        {
            picked.Remove(unit);
            shown = unit;
            Refresh();
        }

        private void Refresh()
        {
            countText.text = $"출전인원 {picked.Count}/{size}";
            confirm.interactable = picked.Count == size;
            foreach (var (unit, _, line) in roster) line.enabled = picked.Contains(unit);

            foreach (Transform child in pickedGrid) Destroy(child.gameObject);
            foreach (var unit in picked)
            {
                var u = unit;
                var cell = UiKit.Button(pickedGrid, "", () => Remove(u));
                cell.image.color = new Color(0.13f, 0.13f, 0.14f);
                var crop = PortraitCrop.Create(cell.transform, unit.Portrait, unit.PortraitFace, unit.PortraitFaceSize, new Vector2(0.5f, 0.8f), 0.2f, unit.Color * 0.6f);
                crop.GetComponent<RectTransform>().Fill();
                var label = cell.GetComponentInChildren<Text>();
                label.text = unit.DisplayName;
                label.fontSize = 26;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.LowerLeft;
                label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 10), Vector2.zero);
                label.transform.SetAsLastSibling();
                label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
            }

            foreach (Transform child in detail) Destroy(child.gameObject);
            if (shown == null) return;
            Bold(UiKit.Label(detail, shown.DisplayName, 46)).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(37, -88), new Vector2(-70, -18));
            bool open = roster.Any(r => r.unit == shown && r.unlocked);
            string role = open ? shown.RoleName : "<color=#e07070>잠김</color>";
            if (!string.IsNullOrEmpty(role))
                Bold(UiKit.Label(detail, role, 24)).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(37, -126), new Vector2(-20, -90));
            if (shown.PassiveIds.Count > 0)
            {
                var badge = UiKit.Panel("Passive", detail, new Color(0.24f, 0.24f, 0.26f));
                badge.rectTransform.PlaceAt(new Vector2(1, 1), new Vector2(-32, -28), new Vector2(46, 46));
                Bold(UiKit.Label(badge.transform, "패시브", 11, TextAnchor.MiddleCenter)).rectTransform.Fill();
            }

            var portrait = PortraitCrop.Create(detail, shown.Portrait, shown.PortraitFace, shown.PortraitFaceSize, new Vector2(0.55f, 0.78f), 0.26f,
                shown.Color * 0.6f);
            var box = portrait.GetComponent<RectTransform>();
            box.Place(new Vector2(0, 1), Vector2.one, new Vector2(37, -336), new Vector2(-33, -141));
            UiKit.Panel("Back", box, new Color(0.2f, 0.2f, 0.21f)).rectTransform.Fill();
            box.GetChild(box.childCount - 1).SetAsFirstSibling();

            var rows = new List<(string, string)>
            {
                ("공격력", shown.Attack.ToString()),
                ("체력", shown.MaxHp.ToString()),
                ("이동 범위", shown.MoveTiles.ToString()),
                ("방어력", shown.Defense.ToString()),
                ("공격 범위", $"{shown.AttackAreaSize}X{shown.AttackAreaSize}"),
            };
            if (shown.PassiveIds.Count > 0) rows.Add(("패시브", string.Join(", ", shown.PassiveIds.Select(GameText.Passive))));
            for (int i = 0; i < rows.Count; i++)
            {
                float top = 352 + i * 36;
                UiKit.Label(detail, rows[i].Item1, 21).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(37, -top - 34), new Vector2(-20, -top));
                UiKit.Label(detail, rows[i].Item2, 21, TextAnchor.MiddleRight).rectTransform
                    .Place(new Vector2(0, 1), Vector2.one, new Vector2(120, -top - 34), new Vector2(-33, -top));
            }
        }
    }

    /// <summary>
    /// 덱 변경 창 (시안 DeckSelectExample): 왼쪽 덱 슬롯 5개(공용 카드 장 수 묶음), 가운데 고유 카드(편성한 캐릭터의 카드, 바꿀 수 없음),
    /// 오른쪽 공용 카드(가로로 넘긴다). 공용 카드: 왼쪽 클릭 +1 (최대에서 누르면 0), 오른쪽 클릭 −1.
    /// 공용 카드 한 종류의 최대 장 수와 덱 크기 제한은 [미정] — 지금은 종류당 0~3장 [임시값]. 덱 슬롯 5개 [임시 해석: 시안 기준].
    /// </summary>
    public sealed class DeckScreen : FlowScreen
    {
        public const int MaxCopies = 3;
        public const int SlotCount = SaveStore.DeckSlotCount;

        /// <summary>(고른 슬롯, 슬롯별 공용 카드 장 수)</summary>
        public event Action<int, List<Dictionary<CardDefinitionAsset, int>>> Confirmed;
        public event Action Back;

        private readonly List<Dictionary<CardDefinitionAsset, int>> slots = new List<Dictionary<CardDefinitionAsset, int>>();
        private readonly Dictionary<CardDefinitionAsset, (Image image, Text count)> commonViews = new Dictionary<CardDefinitionAsset, (Image, Text)>();
        private readonly List<(Image image, Text label)> slotViews = new List<(Image, Text)>();
        private int selected;
        private int characterCards;
        private Text totalText;

        public static DeckScreen Create(GameCatalogAsset catalog, IReadOnlyList<UnitDefinitionAsset> party,
            Func<int, CardDefinitionAsset, int> slotCount, int selectedSlot)
        {
            var screen = new GameObject("Deck").AddComponent<DeckScreen>();
            var panel = screen.BuildPopup(catalog.UiSkin, "덱 변경", () => screen.Back?.Invoke());
            var layer = (RectTransform)panel.parent;
            var commons = catalog.CommonCards.Where(c => c != null).Distinct().ToList();
            screen.selected = Mathf.Clamp(selectedSlot, 0, SlotCount - 1);
            for (int i = 0; i < SlotCount; i++)
            {
                int slot = i;
                screen.slots.Add(commons.ToDictionary(c => c, c => Mathf.Clamp(slotCount(slot, c), 0, MaxCopies)));
            }

            screen.totalText = UiKit.Label(panel, "", 22, TextAnchor.MiddleRight, UiKit.MutedText);
            At(screen.totalText.rectTransform, 1200, 50, 440, 40);

            // 왼쪽: 덱 슬롯
            for (int i = 0; i < SlotCount; i++)
            {
                int slot = i;
                var button = UiKit.Button(panel, $"덱 {i + 1}", () => screen.SelectSlot(slot), 38);
                At((RectTransform)button.transform, 42, 138 + i * 130, 298, 82);
                var label = button.GetComponentInChildren<Text>();
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(32, 0), Vector2.zero);
                screen.slotViews.Add((button.image, label));
            }

            // 가운데: 고유 카드 (캐릭터마다 한 줄)
            Bold(UiKit.Label(panel, "고유 카드", 28, TextAnchor.MiddleCenter)).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(459, -110), new Vector2(855, -70));
            var own = At(UiKit.Rect("Own", panel), 459, 133, 400, 540);
            var ownGrid = own.gameObject.AddComponent<GridLayoutGroup>();
            ownGrid.cellSize = new Vector2(108, 163);
            ownGrid.spacing = new Vector2(36, 22);
            ownGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            ownGrid.constraintCount = 3;
            foreach (var unit in party)
            {
                var cards = unit.Cards.Where(c => c != null && c.CopiesInDeck > 0).ToList();
                foreach (var card in cards)
                {
                    screen.characterCards += card.CopiesInDeck;
                    var image = screen.Card(own, layer, card, unit.DisplayName);
                    if (card.CopiesInDeck > 1) CardView.Badge(image.transform, $"×{card.CopiesInDeck}", new Vector2(0.95f, 0.04f), UiKit.AccentColor);
                }

                for (int pad = cards.Count; pad % 3 != 0; pad++) UiKit.Rect("Empty", own);
            }

            var divider = UiKit.Panel("Divider", panel, new Color(0.35f, 0.35f, 0.37f));
            At(divider.rectTransform, 909, 135, 2, 535);

            // 오른쪽: 공용 카드 (세 줄, 가로로 넘긴다)
            Bold(UiKit.Label(panel, "공용 카드", 28, TextAnchor.MiddleCenter)).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(967, -110), new Vector2(1600, -70));
            var view = At(UiKit.Rect("Viewport", panel), 967, 133, 600, 540);
            view.gameObject.AddComponent<RectMask2D>();
            var content = UiKit.Rect("Content", view);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0, 1);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(108, 163);
            grid.spacing = new Vector2(36, 22);
            grid.startAxis = GridLayoutGroup.Axis.Vertical;
            grid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
            grid.constraintCount = 3;
            int columns = Mathf.Max(1, (commons.Count + 2) / 3);
            content.sizeDelta = new Vector2(columns * 144 - 36, 533);
            foreach (var card in commons)
            {
                var c = card;
                var image = screen.Card(content, layer, card, null);
                var count = CardView.Badge(image.transform, "", new Vector2(0.95f, 0.04f), UiKit.AccentColor, 20);
                image.gameObject.AddComponent<ClickRelay>().Clicked += button => screen.Change(c, button == PointerEventData.InputButton.Right ? -1 : 1);
                screen.commonViews[card] = (image, count);
            }

            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.vertical = false;
            scroll.horizontal = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            if (content.sizeDelta.x > 600)
            {
                var bar = UiKit.Panel("Scrollbar", panel, new Color(0.3f, 0.3f, 0.32f));
                At(bar.rectTransform, 1012, 707, 525, 6);
                var handle = UiKit.Panel("Handle", bar.transform, new Color(0.85f, 0.85f, 0.87f));
                handle.rectTransform.Fill();
                var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
                scrollbar.handleRect = handle.rectTransform;
                scrollbar.targetGraphic = handle;
                scrollbar.direction = Scrollbar.Direction.LeftToRight;
                scroll.horizontalScrollbar = scrollbar;
            }

            UiKit.Label(panel, $"공용 카드: 왼쪽 클릭 +1 · 오른쪽 클릭 −1 (종류당 0~{MaxCopies}장)", 17, TextAnchor.MiddleLeft, UiKit.MutedText)
                .rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(1012, -760), new Vector2(1640, -720));

            var confirm = UiKit.ImageButton(panel, screen.Skin.confirmButton, "확인",
                () => screen.Confirmed?.Invoke(screen.selected, screen.slots.Select(d => new Dictionary<CardDefinitionAsset, int>(d)).ToList()), 26);
            At((RectTransform)confirm.transform, 765, 727, 152, 62);
            screen.Refresh();
            return screen;
        }

        private Image Card(Transform parent, RectTransform layer, CardDefinitionAsset card, string owner)
        {
            var image = CardView.Create(parent, card.Art, 163, card.DisplayName, card.SpCost, card.Description, owner);
            CardHover.Attach(image, layer, (p, h) => CardView.Create(p, card.Art, h, card.DisplayName, card.SpCost, card.Description, owner));
            return image;
        }

        private void SelectSlot(int slot)
        {
            selected = slot;
            Refresh();
        }

        private void Change(CardDefinitionAsset card, int delta)
        {
            var counts = slots[selected];
            int next = counts[card] + delta;
            counts[card] = next > MaxCopies ? 0 : Mathf.Max(0, next);
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < slotViews.Count; i++)
            {
                var (image, label) = slotViews[i];
                bool on = i == selected;
                var sprite = on ? Skin.deckSlotSelected : Skin.deckSlot;
                image.sprite = sprite;
                image.type = Image.Type.Simple;
                image.color = sprite != null ? Color.white : on ? new Color(0.55f, 0.75f, 0.95f) : new Color(0.88f, 0.88f, 0.9f);
                label.color = new Color(0.1f, 0.1f, 0.12f);
                // 고른 칸 그림(batch_hover)은 둘레에 빛이 있다: 단단한 칸이 (22,22)~(449,103) / 471×124
                var rect = image.rectTransform;
                rect.sizeDelta = on && sprite != null ? new Vector2(298 * 471f / 427f, 82 * 124f / 81f) : new Vector2(298, 82);
                rect.anchoredPosition = new Vector2(42 - (on && sprite != null ? 298 * 22f / 427f : 0), -(138 + i * 130) + (on && sprite != null ? 82 * 22f / 81f : 0));
            }

            var counts = slots[selected];
            foreach (var pair in commonViews)
            {
                int n = counts[pair.Key];
                pair.Value.count.text = $"×{n}";
                pair.Value.count.transform.parent.gameObject.SetActive(n > 0);
                pair.Value.image.color = n > 0 ? Color.white : new Color(0.4f, 0.4f, 0.4f, 1f);
            }

            int common = counts.Values.Sum();
            totalText.text = $"덱 {characterCards + common}장  (고유 {characterCards} + 공용 {common})";
        }
    }

    /// <summary>왼쪽·오른쪽 클릭을 함께 받는다 (Button 은 왼쪽만 받는다).</summary>
    public sealed class ClickRelay : MonoBehaviour, IPointerClickHandler
    {
        public event Action<PointerEventData.InputButton> Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left || eventData.button == PointerEventData.InputButton.Right)
                Clicked?.Invoke(eventData.button);
        }
    }

    /// <summary>
    /// 결산 (시안 DefeatExample): 왼쪽에 스탠딩 일러스트, 오른쪽에 VICTORY/DEFEAT, 스테이지 이름, 달성 목표(달성한 것에 표시), 전투 기록.
    /// 버튼 — 승리: 홈으로 · 카드 편성 · 다음 전투, 패배: 홈으로 · 재도전 · 카드 편성. 보상 칸은 두지 않는다 (보상 시스템 없음).
    /// 카드 편성 = 이 스테이지의 스테이지 선택 화면에서 덱 변경 창을 연다.
    /// </summary>
    public sealed class SettlementScreen : FlowScreen
    {
        public event Action Retry;
        public event Action NextBattle;
        public event Action ToStageSelect;
        public event Action EditCards;

        public static SettlementScreen Create(string stageLabel, BattleReport report, int turnLimit, UiSkinAsset skin)
        {
            var screen = new GameObject("Settlement").AddComponent<SettlementScreen>();
            var root = screen.BuildCanvas(skin, 20);
            var s = screen.Skin;
            UiKit.Panel("Background", root, report.Victory ? new Color(0.05f, 0.07f, 0.11f) : new Color(0.06f, 0.05f, 0.09f)).rectTransform.Fill();

            if (s.resultCharacterBack != null) At(UiKit.Picture(root, s.resultCharacterBack, Color.clear).rectTransform, -120, 120, 942, 931);
            if (report.Hero != null)
            {
                var hero = UiKit.Picture(root, report.Hero, Color.clear);
                hero.preserveAspect = true;
                At(hero.rectTransform, -60, 150, 900, 1350);
            }

            // 제목 그림 (가운데 x 1378)
            var titleArt = report.Victory ? s.victoryTitle : s.defeatTitle;
            if (titleArt != null)
            {
                var size = titleArt.rect.size;
                At(UiKit.Picture(root, titleArt, Color.clear).rectTransform, 1378 - size.x / 2, 40, size.x, size.y);
            }
            else
            {
                var title = Bold(UiKit.Label(root, report.Victory ? "VICTORY" : "DEFEAT", 110, TextAnchor.MiddleCenter,
                    report.Victory ? new Color(0.85f, 0.92f, 1f) : new Color(0.85f, 0.25f, 0.25f)));
                At(title.rectTransform, 1078, 110, 600, 150);
            }

            var stageName = UiKit.Label(root, stageLabel, 30, TextAnchor.MiddleCenter);
            At(stageName.rectTransform, 1028, 278, 700, 50);
            stageName.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            // 달성 목표
            if (s.resultObjectiveTitle != null) At(UiKit.Picture(root, s.resultObjectiveTitle, Color.clear).rectTransform, 1238, 465, 139, 35);
            else At(Bold(UiKit.Label(root, "달성 목표", 32)).rectTransform, 1238, 460, 300, 45);
            var goals = new List<(string text, bool done)> { (GameText.ObjectiveEnemies, report.AllEnemiesDefeated) };
            if (turnLimit > 0) goals.Add((GameText.ObjectiveTurns(turnLimit), report.Victory));
            goals.Add((GameText.ObjectiveSurvive, report.AnyAllyAlive));
            for (int i = 0; i < goals.Count; i++)
            {
                float y = 535 + i * 57;
                At(UiKit.Label(root, goals[i].text, 22, TextAnchor.MiddleLeft, goals[i].done ? UiKit.TextColor : UiKit.MutedText).rectTransform, 1290, y, 520, 40);
                if (!goals[i].done) continue;
                if (s.resultObjectiveDone != null) At(UiKit.Picture(root, s.resultObjectiveDone, Color.clear).rectTransform, 1236, y + 7, 29, 26);
                else At(UiKit.Label(root, "✔", 22, TextAnchor.MiddleCenter, new Color(0.2f, 0.85f, 0.9f)).rectTransform, 1236, y, 29, 40);
            }

            // 전투 기록 (시안의 보상 자리)
            var lines = new List<string>
            {
                $"{report.Reason}",
                $"걸린 턴 {report.Turns}" + (report.TurnLimit > 0 ? $" / {report.TurnLimit}" : "") + $"     쓰러뜨린 적 {report.EnemiesDefeated} / {report.EnemyCount}",
                string.Join("    ", report.Allies.Select(a => a.defeated ? $"{a.name} <color=#e07070>쓰러짐</color>" : $"{a.name} {a.hp}/{a.maxHp}")),
            };
            if (report.NewDiscoveries > 0) lines.Add($"새로 알게 된 것 {report.NewDiscoveries}개 (다음 시도에 이어집니다)");
            At(UiKit.Label(root, string.Join("\n", lines), 19, TextAnchor.UpperLeft, UiKit.MutedText).rectTransform, 1238, 735, 640, 150);

            // 버튼
            Button Light(Sprite sprite, string text, Action onClick, float x)
            {
                var b = sprite != null ? UiKit.ImageButton(root, sprite, text, onClick, 34) : TextButton(root, text, onClick, 34);
                At((RectTransform)b.transform, x, 913, 232, 101);
                return b;
            }

            Light(s.homeButton, "홈으로", () => screen.ToStageSelect?.Invoke(), 1003);
            if (report.Victory)
            {
                Light(null, "카드 편성", () => screen.EditCards?.Invoke(), 1266);
                var next = UiKit.ImageButton(root, s.nextBattleButton, "다음 전투", () => screen.NextBattle?.Invoke(), 34);
                At((RectTransform)next.transform, 1527, 913, 232, 101);
            }
            else
            {
                Light(s.retryButton, "재도전", () => screen.Retry?.Invoke(), 1266);
                var edit = UiKit.Button(root, "카드 편성", () => screen.EditCards?.Invoke(), 34);
                edit.image.color = new Color(0.28f, 0.68f, 1f);
                var label = edit.GetComponentInChildren<Text>();
                label.fontStyle = FontStyle.Bold;
                label.color = new Color(0.08f, 0.1f, 0.14f);
                At((RectTransform)edit.transform, 1527, 913, 232, 101);
            }

            return screen;
        }
    }
}
