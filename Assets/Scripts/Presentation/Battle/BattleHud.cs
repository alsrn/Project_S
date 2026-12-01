using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectS.Presentation.Battle
{
    /// <summary>연출이 화면 위에 띄우는 것. 연출(BoardPresenter)은 HUD 의 다른 부분을 모른다.</summary>
    public interface IBattleFx
    {
        void Float(Vector3 world, string text, Color color);
        void Banner(string text, float seconds);
        void Cutscene(Sprite sprite, string caption, float seconds);
    }

    /// <summary>패의 카드 한 장의 표시 값. 값은 표시 창구(BattleDisplay)에서 온다 (4.4).</summary>
    public readonly struct HandCard
    {
        public readonly CardId Id;
        public readonly string Title;
        public readonly int Cost;
        public readonly string Owner;
        public readonly string Detail;
        public readonly Sprite Art;
        public readonly bool Usable;
        public readonly bool Armed;

        public HandCard(CardId id, string title, int cost, string owner, string detail, Sprite art, bool usable, bool armed)
        {
            Id = id;
            Title = title;
            Cost = cost;
            Owner = owner;
            Detail = detail;
            Art = art;
            Usable = usable;
            Armed = armed;
        }

        public string Signature => $"{Id}|{Title}|{Cost}|{Owner}|{Detail}|{Usable}|{Armed}";
    }

    /// <summary>
    /// 전투 화면의 UI (기술 완성본용, 코드로 만든 uGUI). 장부를 읽지 않는다 — 전투 화면(BattleScreen)이 표시 값을 넣어 준다.
    /// UI 작업 때 이 클래스의 그리는 부분만 갈아 끼운다.
    /// </summary>
    public sealed class BattleHud : MonoBehaviour, IBattleFx
    {
        private sealed class FloatText
        {
            public Text Label;
            public Vector3 World;
            public float Age;
        }

        public event Action<CardId> CardClicked;
        public event Action EndTurnClicked;
        public event Action ContinueClicked;
        public event Action MenuClicked;

        private RectTransform root;
        private Camera cam;
        private Text stageText;
        private Text turnText;
        private Text spText;
        private Text queueText;
        private RectTransform queuePanel;
        private Text infoText;
        private Image infoPanel;
        private Image infoPortrait;
        private UiSkinAsset skin;
        private RectTransform spIcons;
        private readonly List<Image> spSlots = new List<Image>();
        private RectTransform moveHint;
        private Image menuPanel;
        private Text toastText;
        private float toastTime;
        private RectTransform handRow;
        private Button endTurn;
        private Text bannerText;
        private float bannerTime;
        private Image cutsceneImage;
        private Text cutsceneCaption;
        private float cutsceneTime;
        private Image resultPanel;
        private Text resultTitle;
        private Text resultReason;
        private RectTransform labelLayer;
        private string handSignature;
        private readonly Dictionary<UnitId, Text> unitLabels = new Dictionary<UnitId, Text>();
        private readonly List<FloatText> floats = new List<FloatText>();

        /// <param name="skin">화면 그림 모음. 없거나 칸이 비면 기본 색 상자로 그린다.</param>
        public static BattleHud Create(Camera camera, UiSkinAsset skin)
        {
            UiKit.EnsureEventSystem();
            var canvas = UiKit.Canvas("BattleHud", 10);
            var hud = canvas.gameObject.AddComponent<BattleHud>();
            hud.cam = camera;
            hud.skin = skin != null ? skin : ScriptableObject.CreateInstance<UiSkinAsset>();
            hud.Build((RectTransform)canvas.transform);
            return hud;
        }

        private void Build(RectTransform canvas)
        {
            root = canvas;
            labelLayer = UiKit.Rect("UnitLabels", root).Fill();

            // 왼쪽 위: 스테이지·임무 (left_up)
            var stagePanel = UiKit.Panel("Stage", root, UiKit.PanelColor).Skin(skin.battleStagePanel).rectTransform
                .PlaceAt(new Vector2(0, 1), new Vector2(12, -12), new Vector2(500, 130));
            stageText = UiKit.Label(stagePanel, "", 22, TextAnchor.MiddleLeft);
            stageText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(28, 12), new Vector2(-28, -12));

            // 위쪽 가운데: 턴 (turn)
            var turnPanel = UiKit.Panel("Turn", root, UiKit.PanelColor).Skin(skin.battleTurnPanel).rectTransform
                .PlaceAt(new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(460, 110));
            turnText = UiKit.Label(turnPanel, "", 28, TextAnchor.MiddleCenter, UiKit.AccentColor);
            turnText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(20, 18), new Vector2(-20, -10));

            // 오른쪽 위: 메뉴 버튼, 그 왼쪽에 SP (그림이 있으면 칸 아이콘, 없으면 글자)
            var menu = UiKit.ImageButton(root, skin.battleMenuButton, "≡", () => MenuClicked?.Invoke(), 30);
            ((RectTransform)menu.transform).PlaceAt(new Vector2(1, 1), new Vector2(-12, -12), new Vector2(70, 70));
            var spPanel = UiKit.Panel("Sp", root, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(1, 1), new Vector2(-92, -12), new Vector2(360, 70));
            spText = UiKit.Label(spPanel, "", 26, TextAnchor.MiddleLeft);
            spText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 0), Vector2.zero);
            spIcons = UiKit.Rect("SpIcons", spPanel).Place(Vector2.zero, Vector2.one, new Vector2(70, 10), new Vector2(-10, -10));
            var spLayout = spIcons.gameObject.AddComponent<HorizontalLayoutGroup>();
            spLayout.spacing = 3;
            spLayout.childAlignment = TextAnchor.MiddleLeft;
            spLayout.childControlWidth = false;
            spLayout.childControlHeight = false;
            spLayout.childForceExpandWidth = false;

            // 오른쪽: Queue (디버그용)
            var queue = queuePanel = UiKit.Panel("Queue", root, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(1, 1), new Vector2(-12, -94), new Vector2(330, 360));
            var queueTitle = UiKit.Label(queue, "예약된 행동 (Queue)", 18, TextAnchor.UpperLeft, UiKit.MutedText);
            queueTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(12, -34), new Vector2(-12, -8));
            queueText = UiKit.Label(queue, "", 17, TextAnchor.UpperLeft);
            queueText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(12, 10), new Vector2(-12, -38));

            // 왼쪽 아래: 유닛 정보 (chr_info — 왼쪽 밝은 칸에 말 그림, 오른쪽에 글)
            infoPanel = UiKit.Panel("UnitInfo", root, UiKit.PanelColor).Skin(skin.battleUnitPanel);
            infoPanel.rectTransform.PlaceAt(new Vector2(0, 0), new Vector2(12, 250), new Vector2(600, 260));
            infoPortrait = UiKit.Picture(infoPanel.transform, null, Color.clear);
            infoPortrait.rectTransform.Place(new Vector2(0.02f, 0.2f), new Vector2(0.2f, 0.92f));
            infoText = UiKit.Label(infoPanel.transform, "", 18, TextAnchor.UpperLeft);
            infoText.rectTransform.Place(new Vector2(0.23f, 0), Vector2.one, new Vector2(0, 18), new Vector2(-24, -16));
            infoPanel.gameObject.SetActive(false);

            // 아래: 패
            var hand = UiKit.Panel("Hand", root, new Color(0, 0, 0, 0.35f)).rectTransform
                .Place(Vector2.zero, new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 236));
            handRow = UiKit.Rect("Cards", hand).Place(Vector2.zero, Vector2.one, new Vector2(390, 8), new Vector2(-230, -8));
            var layout = handRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;

            endTurn = UiKit.ImageButton(hand, skin.battleEndTurnButton, "턴 종료", () => EndTurnClicked?.Invoke(), 26);
            ((RectTransform)endTurn.transform).PlaceAt(new Vector2(1, 0), new Vector2(-16, 50), new Vector2(240, 124));

            // 이동 확정 안내 (경유지를 찍는 동안)
            moveHint = UiKit.Rect("MoveHint", root).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 296), new Vector2(620, 48));
            var hintBack = UiKit.Panel("Back", moveHint, UiKit.PanelColor);
            hintBack.rectTransform.Fill();
            var hintKey = UiKit.Picture(moveHint, skin.enterKey, Color.clear);
            hintKey.rectTransform.Place(Vector2.zero, new Vector2(0, 1), new Vector2(8, 4), new Vector2(72, -4));
            var hintText = UiKit.Label(moveHint, "Enter · 마지막 칸 다시 클릭: 이동   우클릭: 경유지 취소", 19, TextAnchor.MiddleLeft);
            hintText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(80, 0), new Vector2(-10, 0));
            moveHint.gameObject.SetActive(false);

            toastText = UiKit.Label(root, "", 22, TextAnchor.MiddleCenter, new Color(1f, 0.8f, 0.6f));
            toastText.rectTransform.PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 250), new Vector2(1000, 40));

            bannerText = UiKit.Label(root, "", 54, TextAnchor.MiddleCenter, UiKit.AccentColor);
            bannerText.rectTransform.PlaceAt(new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1200, 90));
            bannerText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            cutsceneImage = UiKit.Picture(root, null, new Color(0, 0, 0, 0));
            cutsceneImage.rectTransform.Fill();
            cutsceneImage.preserveAspect = true;
            cutsceneCaption = UiKit.Label(cutsceneImage.transform, "", 48, TextAnchor.LowerCenter, Color.white);
            cutsceneCaption.rectTransform.Place(Vector2.zero, new Vector2(1, 0.25f));
            cutsceneCaption.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
            cutsceneImage.gameObject.SetActive(false);

            resultPanel = UiKit.Panel("Result", root, new Color(0, 0, 0, 0.75f));
            resultPanel.rectTransform.Fill();
            resultTitle = UiKit.Label(resultPanel.transform, "", 72, TextAnchor.MiddleCenter, UiKit.AccentColor);
            resultTitle.rectTransform.PlaceAt(new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1000, 110));
            resultReason = UiKit.Label(resultPanel.transform, "", 28, TextAnchor.MiddleCenter);
            resultReason.rectTransform.PlaceAt(new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(1000, 60));
            var retry = UiKit.Button(resultPanel.transform, "결산", () => ContinueClicked?.Invoke(), 28);
            ((RectTransform)retry.transform).PlaceAt(new Vector2(0.5f, 0.5f), new Vector2(0, -80), new Vector2(260, 80));
            resultPanel.gameObject.SetActive(false);

            // 메뉴 (설정·포기 예정 — 지금은 비어 있음)
            menuPanel = UiKit.Panel("Menu", root, new Color(0, 0, 0, 0.6f));
            menuPanel.rectTransform.Fill();
            var box = UiKit.Panel("Box", menuPanel.transform, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 300));
            UiKit.Label(box, "메뉴\n<size=20><color=#a0a6b0>설정 · 포기 (준비 중)</color></size>", 34, TextAnchor.UpperCenter)
                .rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(20, 100), new Vector2(-20, -30));
            var close = UiKit.Button(box, "닫기", () => ShowMenu(false), 24);
            ((RectTransform)close.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(200, 64));
            menuPanel.gameObject.SetActive(false);
        }

        public void ShowMenu(bool shown) => menuPanel.gameObject.SetActive(shown);

        /// <summary>SP: 그림이 있으면 최대치만큼 칸을 그려 쓸 수 있는 만큼 채운다, 없으면 글자.</summary>
        public void SetSp(int available, int max)
        {
            bool icons = skin.spFull != null && skin.spEmpty != null && max > 0;
            spIcons.gameObject.SetActive(icons);
            spText.text = icons ? $"SP {available}" : $"SP {available} / {max}";
            if (!icons) return;
            while (spSlots.Count < max)
            {
                var slot = UiKit.Picture(spIcons, null, Color.white);
                slot.rectTransform.sizeDelta = new Vector2(24, 44);
                slot.preserveAspect = true;
                spSlots.Add(slot);
            }

            for (int i = 0; i < spSlots.Count; i++)
            {
                spSlots[i].gameObject.SetActive(i < max);
                spSlots[i].sprite = i < available ? skin.spFull : skin.spEmpty;
            }
        }

        public void SetMoveHint(bool shown) => moveHint.gameObject.SetActive(shown);

        // ---------------- 값 넣기 ----------------

        public void SetTop(string stage, string turn, string sp)
        {
            stageText.text = stage;
            turnText.text = turn;
            if (!string.IsNullOrEmpty(sp)) spText.text = sp;
        }

        public void SetQueue(IEnumerable<string> lines)
        {
            var list = lines.ToList();
            queueText.text = list.Count == 0 ? "<color=#8a8f99>비어 있음</color>" : string.Join("\n", list);
        }

        /// <summary>Queue 목록은 디버그용이다. 완성본에서는 끄고 Queue 는 화면 밖에서만 돈다.</summary>
        public void SetQueueVisible(bool visible) => queuePanel.gameObject.SetActive(visible);

        public void SetUnitInfo(string text, Sprite picture = null)
        {
            infoPanel.gameObject.SetActive(!string.IsNullOrEmpty(text));
            infoText.text = text ?? "";
            infoPortrait.sprite = picture;
            infoPortrait.color = picture != null ? Color.white : Color.clear;
        }

        public void SetEndTurn(bool enabled, string text)
        {
            endTurn.interactable = enabled;
            endTurn.SetText(text);
        }

        public void Toast(string message)
        {
            toastText.text = message;
            toastTime = 3f;
        }

        public void ShowResult(string title, string reason)
        {
            resultPanel.gameObject.SetActive(true);
            resultTitle.text = title;
            resultReason.text = reason;
        }

        public bool ResultShown => resultPanel.gameObject.activeSelf;

        public void SetHand(IReadOnlyList<HandCard> cards)
        {
            string signature = string.Join(";", cards.Select(c => c.Signature));
            if (signature == handSignature) return;
            handSignature = signature;

            foreach (Transform child in handRow) Destroy(child.gameObject);
            foreach (var card in cards) CreateCard(card);
        }

        private void CreateCard(HandCard card)
        {
            var id = card.Id;
            var button = UiKit.Button(handRow, "", () => CardClicked?.Invoke(id));
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(150, 210);
            var image = button.GetComponent<Image>();
            image.color = card.Armed ? new Color(0.55f, 0.45f, 0.15f) : card.Usable ? UiKit.ButtonColor : new Color(0.16f, 0.17f, 0.2f);
            Destroy(button.GetComponentInChildren<Text>().gameObject);

            var cost = UiKit.Label(rect, card.Cost.ToString(), 30, TextAnchor.UpperLeft, UiKit.AccentColor);
            cost.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(10, -42), new Vector2(-10, -4));
            var owner = UiKit.Label(rect, card.Owner, 15, TextAnchor.UpperRight, UiKit.MutedText);
            owner.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(10, -30), new Vector2(-8, -8));
            if (card.Art != null)
            {
                var art = UiKit.Picture(rect, card.Art, Color.clear);
                art.rectTransform.Place(new Vector2(0, 0.45f), new Vector2(1, 0.8f), new Vector2(8, 0), new Vector2(-8, 0));
            }

            var title = UiKit.Label(rect, card.Title, 20, TextAnchor.MiddleCenter);
            title.rectTransform.Place(new Vector2(0, 0.38f), new Vector2(1, 0.62f), new Vector2(6, 0), new Vector2(-6, 0));
            var detail = UiKit.Label(rect, card.Detail, 15, TextAnchor.UpperCenter, card.Usable ? UiKit.TextColor : UiKit.MutedText);
            detail.rectTransform.Place(Vector2.zero, new Vector2(1, 0.38f), new Vector2(8, 6), new Vector2(-8, 0));
        }

        /// <summary>말 위의 이름표. 매 프레임 월드 위치를 받아 화면 좌표로 옮긴다.</summary>
        public void SetUnitLabel(UnitId id, string text, Vector3 world, bool visible, Color color)
        {
            if (!unitLabels.TryGetValue(id, out var label))
            {
                label = UiKit.Label(labelLayer, "", 16, TextAnchor.MiddleCenter);
                label.rectTransform.sizeDelta = new Vector2(200, 24);
                label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
                unitLabels[id] = label;
            }

            label.gameObject.SetActive(visible);
            if (!visible) return;
            label.text = text;
            label.color = color;
            label.rectTransform.anchoredPosition = ToCanvas(world + new Vector3(0, 0.62f, 0));
        }

        private Vector2 ToCanvas(Vector3 world)
        {
            var screen = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, screen, null, out var local);
            return local;
        }

        // ---------------- 연출 ----------------

        public void Float(Vector3 world, string text, Color color)
        {
            var label = UiKit.Label(labelLayer, text, 28, TextAnchor.MiddleCenter, color);
            label.rectTransform.sizeDelta = new Vector2(240, 40);
            label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
            floats.Add(new FloatText { Label = label, World = world });
        }

        public void Banner(string text, float seconds)
        {
            bannerText.text = text;
            bannerTime = seconds;
        }

        public void Cutscene(Sprite sprite, string caption, float seconds)
        {
            cutsceneImage.sprite = sprite;
            cutsceneImage.color = sprite != null ? Color.white : new Color(0, 0, 0, 0.6f);
            cutsceneCaption.text = caption;
            cutsceneTime = seconds;
            cutsceneImage.gameObject.SetActive(true);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            toastTime -= dt;
            toastText.enabled = toastTime > 0f;

            bannerTime -= dt;
            bannerText.enabled = bannerTime > 0f;

            if (cutsceneImage.gameObject.activeSelf && (cutsceneTime -= dt) <= 0f) cutsceneImage.gameObject.SetActive(false);

            for (int i = floats.Count - 1; i >= 0; i--)
            {
                var f = floats[i];
                f.Age += dt;
                if (f.Age >= 1f)
                {
                    Destroy(f.Label.gameObject);
                    floats.RemoveAt(i);
                    continue;
                }

                f.Label.rectTransform.anchoredPosition = ToCanvas(f.World + new Vector3(0, 0.4f + f.Age * 0.8f, 0));
                var c = f.Label.color;
                f.Label.color = new Color(c.r, c.g, c.b, 1f - Mathf.Max(0f, f.Age - 0.6f) / 0.4f);
            }
        }
    }
}
