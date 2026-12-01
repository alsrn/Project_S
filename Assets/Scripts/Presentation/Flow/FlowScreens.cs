using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Ui;
using UnityEngine;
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

        protected void BuildFrame(string title, UiSkinAsset skin, bool opaque = true)
        {
            Skin = skin != null ? skin : ScriptableObject.CreateInstance<UiSkinAsset>();
            UiKit.EnsureEventSystem();
            var canvas = UiKit.Canvas(GetType().Name, 20, transform);
            var root = (RectTransform)canvas.transform;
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

    /// <summary>스테이지 선택. 앞 스테이지를 깨야 다음 스테이지가 열린다 [임시].</summary>
    public sealed class StageSelectScreen : FlowScreen
    {
        public event Action<int> StageChosen;
        public event Action ResetRequested;
        public event Action ToTitle;

        public static StageSelectScreen Create(GameCatalogAsset catalog, SaveStore save)
        {
            var screen = new GameObject("StageSelect").AddComponent<StageSelectScreen>();
            screen.BuildFrame("스테이지 선택", catalog.UiSkin);
            screen.SetTitleImage(screen.Skin.stageSelectTitle);
            screen.SetSubtitle("스테이지를 고르세요");
            var column = Column(screen.Content, 16);
            for (int i = 0; i < catalog.Stages.Count; i++)
            {
                var stage = catalog.Stages[i];
                if (stage == null) continue;
                int index = i;
                bool unlocked = i == 0 || (catalog.Stages[i - 1] != null && save.IsCleared(catalog.Stages[i - 1].StageId));
                bool cleared = save.IsCleared(stage.StageId);
                string label = $"{stage.DisplayName}    <size=20><color=#a0a6b0>{stage.Mission}</color></size>" +
                               (cleared ? "   <color=#7fd88a>클리어</color>" : "");
                var button = UiKit.Button(column, unlocked ? label : $"{stage.DisplayName}  (잠김)", () => screen.StageChosen?.Invoke(index), 28);
                ((RectTransform)button.transform).sizeDelta = new Vector2(1100, 110);
                button.image.Skin(cleared ? screen.Skin.stageButtonSelected : screen.Skin.stageButton);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                button.GetComponentInChildren<Text>().rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(30, 0), Vector2.zero);
                button.interactable = unlocked;
            }

            screen.AddButton("기록 지우기", () => screen.ResetRequested?.Invoke(), 200);
            screen.AddButton("타이틀로", () => screen.ToTitle?.Invoke(), 200);
            return screen;
        }
    }

    /// <summary>캐릭터 편성 (1.2). 고른 순서가 파티 슬롯 순서 = 배치 순서다 (12.5).</summary>
    public sealed class PartyScreen : FlowScreen
    {
        public event Action<List<UnitDefinitionAsset>> Confirmed;
        public event Action Back;

        private readonly List<UnitDefinitionAsset> picked = new List<UnitDefinitionAsset>();
        private readonly Dictionary<UnitDefinitionAsset, (Image frame, Text slot)> cards = new Dictionary<UnitDefinitionAsset, (Image, Text)>();
        private Button next;
        private int size;

        public static PartyScreen Create(GameCatalogAsset catalog, int stageIndex, IEnumerable<UnitDefinitionAsset> initial)
        {
            var screen = new GameObject("Party").AddComponent<PartyScreen>();
            var stage = catalog.Stages[stageIndex];
            screen.size = stage.PartySize;
            screen.BuildFrame("캐릭터 편성", catalog.UiSkin);
            var row = Row(screen.Content, 24, TextAnchor.UpperCenter);
            for (int i = 0; i < catalog.Characters.Count; i++)
            {
                var unit = catalog.Characters[i];
                if (unit == null) continue;
                screen.AddCharacter(row, unit, catalog.IsUnlocked(i, stageIndex));
            }

            foreach (var unit in initial)
                if (screen.cards.ContainsKey(unit) && screen.picked.Count < screen.size) screen.picked.Add(unit);

            int unlocked = Enumerable.Range(0, catalog.Characters.Count).Count(i => catalog.Characters[i] != null && catalog.IsUnlocked(i, stageIndex));
            screen.size = Math.Min(screen.size, unlocked);
            screen.AddButton("뒤로", () => screen.Back?.Invoke(), 180);
            screen.next = screen.AddButton("확인", () => screen.Confirmed?.Invoke(screen.picked.ToList()), sprite: screen.Skin.confirmButton);
            screen.Refresh();
            return screen;
        }

        private void AddCharacter(Transform parent, UnitDefinitionAsset unit, bool unlocked)
        {
            var frame = UiKit.Panel("Character", parent, UiKit.ButtonColor);
            frame.rectTransform.sizeDelta = new Vector2(320, 640);
            var button = frame.gameObject.AddComponent<Button>();
            button.interactable = unlocked;
            button.onClick.AddListener(() => Toggle(unit));

            var portrait = UiKit.Picture(frame.transform, unit.Portrait, unit.Color * 0.7f);
            portrait.rectTransform.Place(new Vector2(0, 0.45f), Vector2.one, new Vector2(10, 0), new Vector2(-10, -10));
            var slot = UiKit.Label(frame.transform, "", 48, TextAnchor.UpperRight, UiKit.AccentColor);
            slot.rectTransform.Place(new Vector2(0, 0.8f), Vector2.one, Vector2.zero, new Vector2(-16, -8));
            slot.gameObject.AddComponent<Outline>().effectColor = Color.black;

            string passives = string.Join(", ", unit.PassiveIds.Select(GameText.Passive));
            string cardNames = string.Join(", ", unit.Cards.Where(c => c != null).Select(c => c.DisplayName));
            var info = UiKit.Label(frame.transform,
                $"<size=30><b>{unit.DisplayName}</b></size>\n" +
                $"HP {unit.MaxHp}   공격력 {unit.Attack}   방어력 {unit.Defense}\n" +
                $"이동 {unit.MoveTiles}칸   공격 범위 {unit.AttackAreaSize}×{unit.AttackAreaSize}\n" +
                (passives.Length > 0 ? $"패시브: {passives}\n" : "") +
                $"<color=#a0a6b0>카드: {cardNames}</color>" +
                (unlocked ? "" : "\n<color=#e07070>아직 해금되지 않았습니다</color>"), 19, TextAnchor.UpperLeft);
            info.rectTransform.Place(Vector2.zero, new Vector2(1, 0.45f), new Vector2(16, 10), new Vector2(-16, -10));
            cards[unit] = (frame, slot);
        }

        private void Toggle(UnitDefinitionAsset unit)
        {
            if (!picked.Remove(unit) && picked.Count < size) picked.Add(unit);
            Refresh();
        }

        private void Refresh()
        {
            foreach (var pair in cards)
            {
                int index = picked.IndexOf(pair.Key);
                pair.Value.frame.color = index >= 0 ? new Color(0.45f, 0.38f, 0.16f) : UiKit.ButtonColor;
                pair.Value.slot.text = index >= 0 ? (index + 1).ToString() : "";
            }

            SetSubtitle($"출전할 캐릭터를 {size}명 고르세요 (고른 순서 = 슬롯 순서)   {picked.Count} / {size}");
            next.interactable = picked.Count == size;
        }
    }

    /// <summary>
    /// 공용 덱 편성 (1.2). 캐릭터 카드는 편성한 캐릭터의 카드가 그대로 들어가고(장 수는 카드 정의), 공용 카드는 장 수를 고른다.
    /// 공용 카드 한 종류의 최대 장 수와 덱 크기 제한은 [미정] — 지금은 종류당 0~3장 [임시값].
    /// </summary>
    public sealed class DeckScreen : FlowScreen
    {
        public const int MaxCopies = 3;

        public event Action<Dictionary<CardDefinitionAsset, int>> Confirmed;
        public event Action Back;

        private readonly Dictionary<CardDefinitionAsset, int> counts = new Dictionary<CardDefinitionAsset, int>();
        private readonly Dictionary<CardDefinitionAsset, Text> countTexts = new Dictionary<CardDefinitionAsset, Text>();
        private int characterCards;

        public static DeckScreen Create(GameCatalogAsset catalog, IReadOnlyList<UnitDefinitionAsset> party,
            Func<CardDefinitionAsset, int> initialCount)
        {
            var screen = new GameObject("Deck").AddComponent<DeckScreen>();
            screen.BuildFrame("공용 덱 편성", catalog.UiSkin);
            var columns = Row(screen.Content, 40);

            var common = Column(columns, 10);
            common.sizeDelta = new Vector2(1050, 760);
            UiKit.Label(common, "공용 카드", 26, TextAnchor.MiddleLeft, UiKit.AccentColor).rectTransform.sizeDelta = new Vector2(1000, 40);
            foreach (var card in catalog.CommonCards.Where(c => c != null))
            {
                screen.counts[card] = Mathf.Clamp(initialCount(card), 0, MaxCopies);
                screen.AddCommonRow(common, card);
            }

            var own = Column(columns, 8);
            own.sizeDelta = new Vector2(600, 760);
            UiKit.Label(own, "캐릭터 카드 (편성한 캐릭터의 카드)", 26, TextAnchor.MiddleLeft, UiKit.AccentColor).rectTransform.sizeDelta = new Vector2(600, 40);
            foreach (var unit in party)
            foreach (var card in unit.Cards.Where(c => c != null && c.CopiesInDeck > 0))
            {
                screen.characterCards += card.CopiesInDeck;
                var line = UiKit.Label(own, $"{unit.DisplayName} · {card.DisplayName}  <color=#f3c04d>{card.SpCost}</color>" +
                                            (card.CopiesInDeck > 1 ? $"  ×{card.CopiesInDeck}" : ""), 20);
                line.rectTransform.sizeDelta = new Vector2(600, 30);
            }

            screen.AddButton("뒤로", () => screen.Back?.Invoke(), 180);
            screen.AddButton("확인", () => screen.Confirmed?.Invoke(new Dictionary<CardDefinitionAsset, int>(screen.counts)),
                sprite: screen.Skin.confirmButton);
            screen.Refresh();
            return screen;
        }

        private void AddCommonRow(Transform parent, CardDefinitionAsset card)
        {
            var row = UiKit.Panel("Card", parent, UiKit.PanelColor);
            row.rectTransform.sizeDelta = new Vector2(1040, 100);
            var text = UiKit.Label(row.transform, $"<b>{card.DisplayName}</b>  <color=#f3c04d>SP {card.SpCost}</color>\n" +
                                                  $"<size=18><color=#a0a6b0>{card.Description}</color></size>", 22);
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(20, 0), new Vector2(-260, 0));

            var minus = UiKit.Button(row.transform, "−", () => Change(card, -1), 32);
            ((RectTransform)minus.transform).PlaceAt(new Vector2(1, 0.5f), new Vector2(-170, 0), new Vector2(64, 64));
            var count = UiKit.Label(row.transform, "", 30, TextAnchor.MiddleCenter);
            count.rectTransform.PlaceAt(new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(60, 64));
            var plus = UiKit.Button(row.transform, "+", () => Change(card, 1), 32);
            ((RectTransform)plus.transform).PlaceAt(new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(64, 64));
            countTexts[card] = count;
        }

        private void Change(CardDefinitionAsset card, int delta)
        {
            counts[card] = Mathf.Clamp(counts[card] + delta, 0, MaxCopies);
            Refresh();
        }

        private void Refresh()
        {
            foreach (var pair in countTexts) pair.Value.text = counts[pair.Key].ToString();
            SetSubtitle($"공용 카드 장 수를 고르세요 (종류당 0~{MaxCopies}장, 임시)   덱 {characterCards + counts.Values.Sum()}장 " +
                        $"(캐릭터 {characterCards} + 공용 {counts.Values.Sum()})");
        }
    }

    /// <summary>결산. 승리면 다음 전투(다음 스테이지 편성) 또는 홈, 패배면 다시 시도(같은 편성, 발견 기록 유지) 또는 홈.</summary>
    public sealed class SettlementScreen : FlowScreen
    {
        public event Action Retry;
        public event Action NextBattle;
        public event Action ToStageSelect;

        public static SettlementScreen Create(string stageName, BattleReport report, UiSkinAsset skin)
        {
            var screen = new GameObject("Settlement").AddComponent<SettlementScreen>();
            screen.BuildFrame($"결산 — {stageName}", skin);
            screen.SetSubtitle(report.Victory ? "임무 완료" : "임무 실패");

            var column = Column(screen.Content, 14);
            var title = UiKit.Label(column, report.Victory ? "승리" : "패배", 80, TextAnchor.MiddleLeft,
                report.Victory ? UiKit.AccentColor : new Color(0.9f, 0.4f, 0.4f));
            title.rectTransform.sizeDelta = new Vector2(1200, 160);
            var titleArt = report.Victory ? screen.Skin.victoryTitle : screen.Skin.defeatTitle;
            if (titleArt != null)
            {
                title.enabled = false;
                var image = UiKit.Picture(title.transform, titleArt, Color.clear);
                image.rectTransform.Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(0, 0));
                image.rectTransform.sizeDelta = new Vector2(160 * titleArt.rect.width / titleArt.rect.height, 0);
                image.rectTransform.pivot = new Vector2(0, 0.5f);
                image.preserveAspect = true;
            }

            if (!report.Victory && screen.Skin.defeatDecor != null)
            {
                var decor = UiKit.Picture(screen.Content, screen.Skin.defeatDecor, Color.clear);
                decor.rectTransform.Place(new Vector2(0.55f, 0), Vector2.one);
                decor.preserveAspect = true;
            }
            var lines = new List<string>
            {
                report.Reason,
                $"걸린 턴: {report.Turns}" + (report.TurnLimit > 0 ? $" / {report.TurnLimit}" : ""),
                $"쓰러뜨린 적: {report.EnemiesDefeated} / {report.EnemyCount}",
            };
            if (report.NewDiscoveries > 0) lines.Add($"새로 알게 된 것: {report.NewDiscoveries}개 (다음 시도에 이어집니다)");
            lines.Add("");
            foreach (var (name, hp, maxHp, defeated) in report.Allies)
                lines.Add(defeated ? $"{name}   <color=#e07070>쓰러짐</color>" : $"{name}   HP {hp} / {maxHp}");
            var body = UiKit.Label(column, string.Join("\n", lines), 26, TextAnchor.UpperLeft);
            body.rectTransform.sizeDelta = new Vector2(1200, 500);

            if (report.Victory) screen.AddButton("다음 전투", () => screen.NextBattle?.Invoke(), sprite: screen.Skin.nextBattleButton);
            else screen.AddButton("다시 시도", () => screen.Retry?.Invoke(), sprite: screen.Skin.retryButton);
            screen.AddButton("홈으로", () => screen.ToStageSelect?.Invoke(), sprite: screen.Skin.homeButton);
            return screen;
        }
    }
}
