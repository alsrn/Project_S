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
        /// <summary>카드 정의의 비용 (그림에 적힌 값). Cost 와 다르면 바뀐 비용 표식을 단다.</summary>
        public readonly int BaseCost;
        /// <summary>예상 피해 (피해 카드만, 아니면 0).</summary>
        public readonly long Damage;
        public readonly string Owner;
        public readonly string Detail;
        public readonly Sprite Art;
        public readonly bool Usable;
        public readonly bool Armed;

        public HandCard(CardId id, string title, int cost, int baseCost, long damage, string owner, string detail, Sprite art, bool usable,
            bool armed)
        {
            Id = id;
            Title = title;
            Cost = cost;
            BaseCost = baseCost;
            Damage = damage;
            Owner = owner;
            Detail = detail;
            Art = art;
            Usable = usable;
            Armed = armed;
        }

        public string Signature => $"{Id}|{Title}|{Cost}|{Damage}|{Owner}|{Detail}|{Usable}|{Armed}";
    }

    /// <summary>왼쪽 아래 유닛 정보 칸의 값 (시안 BattleExample: 초상 · 공격/방어/이동 · 패시브 칸 · 이름+HP 줄 · 상태 아이콘).</summary>
    public sealed class UnitPanel
    {
        public string Name;
        public bool Ally;
        public long Hp, ProjectedHp, MaxHp, Attack, Defense;
        /// <summary>보호막 남은 양의 합</summary>
        public long Shield;
        public string Move;
        public Sprite Portrait;
        /// <summary>true 면 스탠딩 일러스트를 얼굴 기준으로 자른다 (Face, FaceSize), false 면 그림 그대로 (적 도트).</summary>
        public bool Standing;
        public Vector2 Face;
        public float FaceSize = 0.1f;
        /// <summary>(이름, 설명)</summary>
        public readonly List<(string name, string description)> Passives = new List<(string, string)>();
        /// <summary>보이는 패시브의 ID (Passives 와 같은 순서) — 아이콘을 찾는다</summary>
        public readonly List<string> PassiveIds = new List<string>();
        /// <summary>스택 막대 (이름, 지금, 최대, 색)</summary>
        public readonly List<(string name, int stacks, int max, Color color)> Stacks = new List<(string, int, int, Color)>();
        public bool PassiveUnknown;
        /// <summary>(이름, 종류 attack/defense/move/debuff, 남은 턴, 스택)</summary>
        public readonly List<(string name, string kind, int turns, int stacks)> Statuses = new List<(string, string, int, int)>();

        public string Signature =>
            $"{Name}|{Ally}|{Hp}|{ProjectedHp}|{MaxHp}|{Shield}|{Attack}|{Defense}|{Move}|{(Portrait != null ? Portrait.GetInstanceID() : 0)}|" +
            $"{string.Join(",", Passives)}|{PassiveUnknown}|{string.Join(",", Statuses)}|{string.Join(",", Stacks)}";
    }

    /// <summary>
    /// 전투 화면의 UI (기술 완성본용, 코드로 만든 uGUI). 배치는 시안 BattleExample (1920×1080):
    /// 왼쪽 위 스테이지 목표, 위 가운데 TURN, 오른쪽 위 메뉴, 왼쪽 아래 SP 막대와 유닛 정보, 아래 가운데 패(숫자 키 1~9), 오른쪽 아래 턴 종료(Enter). 장부를 읽지 않는다 — 전투 화면(BattleScreen)이 표시 값을 넣어 준다.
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
        public event Action ExitClicked;

        private RectTransform root;
        private Camera cam;
        private Text stageText;
        private Text turnText;
        private Text spText;
        private Text queueText;
        private RectTransform queuePanel;
        private Text turnSub;
        private RectTransform infoGroup;
        private string infoSignature;
        private GameObject tip;
        private UiSkinAsset skin;
        private RectTransform spIcons;
        private readonly List<Image> spSlots = new List<Image>();
        private RectTransform moveHint;
        private RectTransform targetHint;
        private Text targetHintText;
        private RectTransform redeployRow;
        private Button discardButton;
        private string redeploySignature;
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

            // 왼쪽 위: 스테이지 목표 (left_up)
            var goalPanel = UiKit.Panel("Objectives", root, UiKit.PanelColor).Skin(skin.battleStagePanel);
            UiKit.At(goalPanel.rectTransform, 64, 63, 316, 133);
            stageText = UiKit.Label(goalPanel.transform, "", 18, TextAnchor.MiddleLeft);
            stageText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(24, 12), new Vector2(-36, -12));
            stageText.lineSpacing = 1.35f;

            // 위쪽 가운데: TURN (turn), 그 아래 어느 쪽 턴인지
            var turnPanel = UiKit.Panel("Turn", root, UiKit.PanelColor).Skin(skin.battleTurnPanel).rectTransform
                .PlaceAt(new Vector2(0.5f, 1), new Vector2(-5, -62), new Vector2(218, 56));
            turnText = UiKit.Label(turnPanel, "", 34, TextAnchor.MiddleCenter, Color.white);
            turnText.fontStyle = FontStyle.Bold;
            turnText.rectTransform.Fill();
            turnSub = UiKit.Label(root, "", 18, TextAnchor.MiddleCenter);
            turnSub.rectTransform.PlaceAt(new Vector2(0.5f, 1), new Vector2(-5, -122), new Vector2(300, 26));
            turnSub.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            // 오른쪽 위: 메뉴
            var menu = UiKit.ImageButton(root, skin.battleMenuButton, "≡", () => MenuClicked?.Invoke(), 30);
            ((RectTransform)menu.transform).PlaceAt(new Vector2(1, 1), new Vector2(-64, -64), new Vector2(52, 52));

            // 왼쪽 아래: SP 막대 (costs 판 위에 cost 칸을 아래부터 쌓는다) + 숫자
            var spPanel = UiKit.Panel("Sp", root, UiKit.PanelColor).Skin(skin.spPanel).rectTransform;
            UiKit.At(spPanel, 64, 668, 116, 211);
            spIcons = UiKit.Rect("SpIcons", spPanel).Place(Vector2.zero, Vector2.one, new Vector2(14, 18), new Vector2(-58, -22));
            spText = UiKit.Label(spPanel, "", 46, TextAnchor.LowerRight);
            spText.fontStyle = FontStyle.Bold;
            spText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(56, 6), new Vector2(-10, 0));

            // 오른쪽: Queue (디버그용)
            var queue = queuePanel = UiKit.Panel("Queue", root, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(1, 1), new Vector2(-12, -94), new Vector2(330, 360));
            var queueTitle = UiKit.Label(queue, "디버그: 예약된 행동 (Queue)  F2 숨기기", 18, TextAnchor.UpperLeft, UiKit.MutedText);
            queueTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(12, -34), new Vector2(-12, -8));
            queueText = UiKit.Label(queue, "", 17, TextAnchor.UpperLeft);
            queueText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(12, 10), new Vector2(-12, -38));

            // 왼쪽 아래: 유닛 정보 (SetUnitPanel 이 채운다)
            infoGroup = UiKit.Rect("UnitInfo", root).Fill();

            // 아래 가운데: 패 — 카드 아래쪽은 화면 밖으로 (시안처럼 윗부분만 보이고, 가리키면 크게)
            handRow = UiKit.Rect("Cards", root).PlaceAt(new Vector2(0.5f, 0), new Vector2(-10, -HandSink), new Vector2(1240, HandCardHeight));
            var layout = handRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 4;
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;

            // 오른쪽 아래: 턴 종료 (turn_end) + Enter 표시
            endTurn = UiKit.ImageButton(root, skin.battleEndTurnButton, "턴 종료", () => EndTurnClicked?.Invoke(), 26);
            UiKit.At((RectTransform)endTurn.transform, 1632, 907, 227, 112);
            if (skin.enterKey != null)
                UiKit.At(UiKit.Picture(endTurn.transform, skin.enterKey, Color.clear).rectTransform, 91, -9, 42, 17);

            // 이동 확정 안내 (경유지를 찍는 동안)
            moveHint = UiKit.Rect("MoveHint", root).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 236), new Vector2(620, 44));
            var hintBack = UiKit.Panel("Back", moveHint, UiKit.PanelColor);
            hintBack.rectTransform.Fill();
            var hintKey = UiKit.Picture(moveHint, skin.enterKey, Color.clear);
            hintKey.rectTransform.Place(Vector2.zero, new Vector2(0, 1), new Vector2(8, 4), new Vector2(72, -4));
            var hintText = UiKit.Label(moveHint, "Enter · 마지막 칸 다시 클릭: 이동   우클릭: 경유지 취소", 19, TextAnchor.MiddleLeft);
            hintText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(80, 0), new Vector2(-10, 0));
            moveHint.gameObject.SetActive(false);

            // 대상 고르기 안내 (패의 카드를 고르는 카드, 방향을 고르는 카드, 재배치)
            targetHint = UiKit.Rect("TargetHint", root).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 236), new Vector2(620, 44));
            UiKit.Panel("Back", targetHint, UiKit.PanelColor).rectTransform.Fill();
            targetHintText = UiKit.Label(targetHint, "", 19, TextAnchor.MiddleCenter);
            targetHintText.rectTransform.Fill();
            targetHint.gameObject.SetActive(false);

            // 고른 카드 버리기 (안내 줄 오른쪽). 한 번 누르면 확인 상태, 한 번 더 누르면 버린다
            discardButton = UiKit.Button(root, "버리기", () => DiscardClicked?.Invoke(), 20);
            ((RectTransform)discardButton.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(420, 236), new Vector2(180, 44));
            discardButton.gameObject.SetActive(false);

            // 턴 종료 위: 회수한 아군 재배치 버튼 (긴급 탈출 장치)
            redeployRow = UiKit.Rect("Redeploy", root);
            UiKit.At(redeployRow, 1632, 700, 227, 200);

            toastText = UiKit.Label(root, "", 22, TextAnchor.MiddleCenter, new Color(1f, 0.8f, 0.6f));
            toastText.rectTransform.PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 290), new Vector2(1000, 40));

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

            // 메뉴: 스테이지 나가기 (기록 없이 스테이지 선택으로). 설정은 준비 중.
            menuPanel = UiKit.Panel("Menu", root, new Color(0, 0, 0, 0.6f));
            menuPanel.rectTransform.Fill();
            var box = UiKit.Panel("Box", menuPanel.transform, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 360));
            UiKit.Label(box, "메뉴\n<size=20><color=#a0a6b0>설정 (준비 중)</color></size>", 34, TextAnchor.UpperCenter)
                .rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(20, 100), new Vector2(-20, -30));
            var exit = UiKit.Button(box, "스테이지 나가기", () =>
                ConfirmDialog.Show("스테이지를 나가시겠습니까?\n<size=20><color=#a0a6b0>이번 전투의 진행은 저장되지 않습니다.</color></size>", "나가기",
                    () => ExitClicked?.Invoke()), 24);
            ((RectTransform)exit.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(280, 64));
            exit.image.color = new Color(0.45f, 0.2f, 0.2f);
            var close = UiKit.Button(box, "닫기", () => ShowMenu(false), 24);
            ((RectTransform)close.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(280, 64));
            menuPanel.gameObject.SetActive(false);
        }

        public void ShowMenu(bool shown) => menuPanel.gameObject.SetActive(shown);

        public bool MenuShown => menuPanel.gameObject.activeSelf;

        /// <summary>패 카드 높이와, 그중 화면 아래로 내려가 안 보이는 높이.</summary>
        private const float HandCardHeight = 290f;
        private const float HandSink = 100f;

        /// <summary>SP: 최대치만큼 칸을 아래부터 쌓고 쓸 수 있는 만큼 채운다 (그림이 없으면 색 칸). 옆에 남은 SP 숫자.</summary>
        /// <param name="after">
        /// 고른 카드를 쓴 뒤의 예상 SP (없으면 미리보기 없음). 줄어드는 칸은 노랗게, 늘어나는 칸(SP 회복)은 초록으로 깜빡이고,
        /// 숫자는 쓴 뒤의 값으로 보인다.
        /// </param>
        public void SetSp(int available, int max, int? after = null)
        {
            int target = Mathf.Clamp(after ?? available, 0, max);
            spText.text = target < available ? $"<color=#f3c04d>{target}</color>"
                : target > available ? $"<color=#7dff8a>{target}</color>"
                : available.ToString();
            float blink = 0.3f + 0.7f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f));
            while (spSlots.Count < max)
            {
                var slot = UiKit.Picture(spIcons, null, Color.white);
                slot.preserveAspect = false;
                spSlots.Add(slot);
            }

            float height = spIcons.rect.height > 0 ? spIcons.rect.height : 171f;
            float step = max > 0 ? Mathf.Min(17f, height / max) : 17f;
            for (int i = 0; i < spSlots.Count; i++)
            {
                var slot = spSlots[i];
                slot.gameObject.SetActive(i < max);
                if (i >= max) continue;
                bool full = i < available;
                var sprite = full ? skin.spFull : skin.spEmpty;
                slot.sprite = sprite;
                slot.color = sprite != null ? Color.white : full ? new Color(0.3f, 0.75f, 0.95f) : new Color(0.15f, 0.16f, 0.18f);
                if (full && i >= target) slot.color = new Color(1f, 0.85f, 0.35f, blink);
                else if (!full && i < target) slot.color = new Color(0.45f, 1f, 0.55f, blink);
                var rt = slot.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(42, Mathf.Min(12f, step - 3f));
                rt.anchoredPosition = new Vector2(0, i * step);
            }
        }

        public void SetMoveHint(bool shown) => moveHint.gameObject.SetActive(shown);

        /// <summary>대상 고르기 안내. null 이면 숨긴다.</summary>
        public void SetTargetHint(string text)
        {
            targetHint.gameObject.SetActive(!string.IsNullOrEmpty(text));
            if (!string.IsNullOrEmpty(text)) targetHintText.text = text;
        }

        /// <summary>'버리기' 버튼.</summary>
        public event Action DiscardClicked;

        /// <summary>고른 카드 버리기 버튼. confirming 이면 '버리기 확인'(강조)으로 보인다.</summary>
        public void SetDiscard(bool shown, bool confirming)
        {
            discardButton.gameObject.SetActive(shown);
            if (!shown) return;
            discardButton.SetText(confirming ? "버리기 확인" : "버리기 (X)");
            discardButton.image.color = confirming ? new Color(0.75f, 0.3f, 0.25f) : UiKit.ButtonColor;
        }

        /// <summary>재배치 버튼을 누르면 그 유닛.</summary>
        public event Action<UnitId> RedeployClicked;

        /// <summary>회수한 아군마다 재배치 버튼 (아래에서 위로). ready 가 아니면 '다음 턴' 표시로 누를 수 없다.</summary>
        public void SetRedeploy(IReadOnlyList<(UnitId id, string name, bool ready, bool armed)> units)
        {
            string signature = string.Join(",", units);
            if (signature == redeploySignature) return;
            redeploySignature = signature;
            foreach (Transform child in redeployRow) Destroy(child.gameObject);
            for (int i = 0; i < units.Count; i++)
            {
                var (id, name, ready, armed) = units[i];
                string text = armed ? $"{name} 배치 중 (취소)" : ready ? $"{name} 재배치" : $"{name} (다음 턴 배치)";
                var button = UiKit.Button(redeployRow, text, () => RedeployClicked?.Invoke(id), 18);
                UiKit.At((RectTransform)button.transform, 0, 200 - 48 * (i + 1), 227, 42);
                button.interactable = ready;
                if (armed) button.image.color = UiKit.AccentColor;
            }
        }

        // ---------------- 값 넣기 ----------------

        /// <summary>왼쪽 위 스테이지 목표 줄들.</summary>
        public void SetObjectives(IEnumerable<string> lines) =>
            stageText.text = string.Join("\n", lines.Select(l => "<color=#e8ecf2>●</color>  " + l));

        public void SetTurn(int number, int limit, bool playerTurn)
        {
            turnText.text = $"TURN {number}";
            turnSub.text = (playerTurn ? "<color=#7fd4ff>플레이어 턴</color>" : "<color=#ff8a80>적 턴</color>") +
                           (limit > 0 ? $"  <color=#c0c4cc>{number} / {limit}</color>" : "");
        }

        public void SetQueue(IEnumerable<string> lines)
        {
            var list = lines.ToList();
            queueText.text = list.Count == 0 ? "<color=#8a8f99>비어 있음</color>" : string.Join("\n", list);
        }

        /// <summary>Queue 목록은 디버그 패널이다. 처음 보이기 여부만 정하고, F2 로 켜고 끈다. Queue 자체는 화면과 상관없이 돈다.</summary>
        public void SetQueueVisible(bool visible) => queuePanel.gameObject.SetActive(visible);

        /// <summary>
        /// 왼쪽 아래 유닛 정보 (chr_info): 초상, 공격·방어·이동, 패시브 칸(가리키면 이름), 이름+HP 줄, 상태 아이콘(가리키면 이름·남은 턴).
        /// null 이면 숨긴다. 값이 바뀔 때만 다시 그린다.
        /// </summary>
        public void SetUnitPanel(UnitPanel info)
        {
            string signature = info?.Signature;
            if (signature == infoSignature) return;
            infoSignature = signature;
            HideTip();
            foreach (Transform child in infoGroup) Destroy(child.gameObject);
            if (info == null) return;

            var panel = UiKit.Panel("Panel", infoGroup, UiKit.PanelColor).Skin(skin.battleUnitPanel);
            panel.raycastTarget = false;
            UiKit.At(panel.rectTransform, 62, 893, 290, 132);

            var portraitBox = UiKit.Panel("PortraitBox", infoGroup, new Color(0.82f, 0.83f, 0.86f));
            portraitBox.raycastTarget = false;
            UiKit.At(portraitBox.rectTransform, 66, 897, 70, 88);
            if (info.Standing)
                PortraitCrop.Create(portraitBox.transform, info.Portrait, info.Face, info.FaceSize, new Vector2(0.5f, 0.7f), 0.32f, Color.clear)
                    .GetComponent<RectTransform>().Fill();
            else if (info.Portrait != null)
                UiKit.Picture(portraitBox.transform, info.Portrait, Color.clear).rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(3, 3), new Vector2(-3, -3));

            Stat(skin.statAttack, "공", info.Attack.ToString(), 0);
            Stat(skin.statDefense, "방", info.Defense.ToString(), 1);
            Stat(skin.statMove, "이", info.Move, 2);

            // 패시브 칸 (chr_info 오른쪽 흰 칸 자리): 패시브 이름, 가리키면 설명
            var passive = UiKit.Panel("Passive", infoGroup, new Color(1f, 1f, 1f, skin.battleUnitPanel != null ? 0.01f : 0.85f));
            UiKit.At(passive.rectTransform, 300, 945, 42, 42);
            // 아이콘이 있으면 아이콘(흰 그림을 흰 칸 위에 보이게 어둡게 물들인다), 없으면 이름 글자
            var passiveIcon = info.PassiveIds.Count > 0 ? skin.PassiveIconOf(info.PassiveIds[0]) : null;
            if (passiveIcon != null)
                UiKit.Picture(passive.transform, passiveIcon, Color.clear).Tint(new Color(0.15f, 0.15f, 0.18f)).rectTransform
                    .Place(Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            string passiveName = info.Passives.Count > 0
                ? (passiveIcon != null ? "" : info.Passives[0].name) + (info.Passives.Count > 1 ? $" +{info.Passives.Count - 1}" : "")
                : info.PassiveUnknown ? "?" : "-";
            var mark = UiKit.Label(passive.transform, passiveName, passiveName.Length > 2 ? 11 : 14,
                passiveIcon != null ? TextAnchor.LowerRight : TextAnchor.MiddleCenter, new Color(0.15f, 0.15f, 0.18f));
            mark.fontStyle = FontStyle.Bold;
            mark.lineSpacing = 0.9f;
            mark.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(1, 1), new Vector2(-1, -1));
            string passiveText = info.Passives.Count > 0 ? string.Join("\n\n", info.Passives.Select(p => $"<b>{p.name}</b>\n{p.description}"))
                : info.PassiveUnknown ? "<b>패시브</b>\n아직 알 수 없습니다. 발동하면 알게 됩니다." : "<b>패시브</b>\n없음";
            passive.gameObject.AddComponent<HoverRelay>().Hovered += on => Tip(passive.rectTransform, passiveText, on, 340);

            // 이름 + HP 줄 (밝은 칸 = 지금 HP, 노란 칸 = 예약된 행동 뒤 줄어들 몫)
            var bar = UiKit.Panel("HpBar", infoGroup, new Color(0.06f, 0.08f, 0.1f, 0.95f));
            bar.raycastTarget = false;
            UiKit.At(bar.rectTransform, 64, 985, 288, 30);
            // 보호막은 HP 뒤에 흰 칸으로 잇는다 (HP + 보호막이 최대 HP 를 넘으면 막대 전체를 그 합에 맞춘다)
            float max = Mathf.Max(1, Mathf.Max(info.MaxHp, info.Hp + info.Shield));
            float now = Mathf.Clamp01(info.Hp / max), after = Mathf.Clamp01(Mathf.Min(info.Hp, info.ProjectedHp) / max);
            if (info.Shield > 0)
            {
                var shield = UiKit.Panel("Shield", bar.transform, new Color(0.92f, 0.95f, 1f, 0.95f));
                shield.raycastTarget = false;
                shield.rectTransform.Place(new Vector2(now, 0), new Vector2(Mathf.Clamp01(now + info.Shield / max), 1));
            }
            var lost = UiKit.Panel("Projected", bar.transform, new Color(0.95f, 0.78f, 0.25f));
            lost.raycastTarget = false;
            lost.rectTransform.Place(Vector2.zero, new Vector2(now, 1));
            var fill = UiKit.Panel("Fill", bar.transform, info.Ally ? new Color(0.05f, 0.82f, 0.92f) : new Color(0.88f, 0.16f, 0.16f));
            fill.raycastTarget = false;
            fill.rectTransform.Place(Vector2.zero, new Vector2(after, 1));
            var name = UiKit.Label(bar.transform, info.Name, 22, TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold;
            name.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 0), Vector2.zero);
            name.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);
            string shieldText = info.Shield > 0 ? $" <color=#e8f0ff>(+{info.Shield})</color>" : "";
            var hp = UiKit.Label(bar.transform, (info.ProjectedHp != info.Hp ? $"<color=#f3c04d>{info.ProjectedHp}</color> / {info.MaxHp}" : $"{info.Hp} / {info.MaxHp}") + shieldText,
                14, TextAnchor.MiddleRight);
            hp.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-8, 0));
            hp.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);

            // 스택 막대: HP 줄 바로 아래, 효과마다 한 줄 (가리키면 이름·스택)
            float y = 1018;
            foreach (var (stackName, stacks, maxStacks, color) in info.Stacks)
            {
                var row = UiKit.Rect("Stacks", infoGroup);
                UiKit.At(row, 64, y, 288, 7);
                float width = (288f - 3f * (maxStacks - 1)) / maxStacks;
                for (int i = 0; i < maxStacks; i++)
                {
                    var pip = UiKit.Panel("Pip", row, i < stacks ? color : new Color(0.06f, 0.07f, 0.09f, 0.95f));
                    pip.raycastTarget = false;
                    UiKit.At(pip.rectTransform, i * (width + 3f), 0, width, 7);
                }

                var hit = UiKit.Panel("Hover", row, Color.clear);
                hit.rectTransform.Fill();
                string text = $"<b>{stackName}</b>  {stacks} / {maxStacks}";
                hit.gameObject.AddComponent<HoverRelay>().Hovered += on => Tip(row, text, on);
                y += 10;
            }

            // 상태 아이콘 (가리키면 이름·남은 턴)
            float statusTop = Mathf.Max(1024, y + 3);
            for (int i = 0; i < info.Statuses.Count; i++)
            {
                var (statusName, kind, turns, stacks) = info.Statuses[i];
                var sprite = kind == "attack" ? skin.buffAttack : kind == "defense" ? skin.buffDefense : kind == "move" ? skin.buffMove : skin.debuffFrame;
                var icon = UiKit.Panel("Status", infoGroup, sprite != null ? Color.white : kind == "debuff" ? new Color(0.6f, 0.25f, 0.6f) : new Color(0.3f, 0.6f, 0.9f));
                icon.sprite = sprite;
                icon.preserveAspect = true;
                UiKit.At(icon.rectTransform, 64 + i * 27, statusTop, 24, 24);
                if (kind == "debuff")
                {
                    var letter = UiKit.Label(icon.transform, statusName.Length > 0 ? statusName.Substring(0, 1) : "?", 13, TextAnchor.MiddleCenter);
                    letter.rectTransform.Fill();
                }

                string text = $"<b>{statusName}</b>{(stacks > 1 ? $" ×{stacks}" : "")}\n{turns}턴 남음";
                var rect = icon.rectTransform;
                icon.gameObject.AddComponent<HoverRelay>().Hovered += on => Tip(rect, text, on);
            }
        }

        private void Stat(Sprite icon, string fallback, string value, int row)
        {
            float y = 903 + row * 27;
            if (icon != null)
            {
                var pic = UiKit.Picture(infoGroup, icon, Color.clear);
                UiKit.At(pic.rectTransform, 158, y + 3, 22, 22);
            }
            else UiKit.At(UiKit.Label(infoGroup, fallback, 16, TextAnchor.MiddleCenter, UiKit.MutedText).rectTransform, 158, y, 22, 28);

            UiKit.At(UiKit.Label(infoGroup, value, 21).rectTransform, 194, y, 100, 28);
        }

        /// <summary>작은 설명 창 (passive_popup): target 바로 위에.</summary>
        private void Tip(RectTransform target, string text, bool show, float width = 240)
        {
            HideTip();
            if (!show || target == null) return;
            var box = UiKit.Panel("Tip", root, new Color(0.12f, 0.12f, 0.14f, 0.96f)).Skin(skin.passivePopup);
            box.raycastTarget = false;
            tip = box.gameObject;
            var label = UiKit.Label(box.transform, text, 16, TextAnchor.MiddleLeft);
            box.rectTransform.sizeDelta = new Vector2(width, 60);
            label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 6), new Vector2(-14, -6));
            float height = Mathf.Max(60f, label.preferredHeight + 18f);

            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            Vector2 topLeft = root.InverseTransformPoint(corners[1]);
            box.rectTransform.anchorMin = box.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            box.rectTransform.pivot = new Vector2(0f, 0f);
            box.rectTransform.sizeDelta = new Vector2(width, height);
            box.rectTransform.anchoredPosition = topLeft + new Vector2(0, 8);
        }

        private void HideTip()
        {
            if (tip != null) Destroy(tip);
            tip = null;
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
            // 패가 많으면 카드를 겹친다 (시안: 5장이 딱 맞는 폭)
            float width = HandCardHeight * CardView.Aspect;
            var layout = handRow.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = cards.Count > 1 ? Mathf.Min(4f, (handRow.sizeDelta.x - cards.Count * width) / (cards.Count - 1)) : 4f;
            for (int i = 0; i < cards.Count; i++) CreateCard(cards[i], i);
        }

        /// <summary>
        /// 패의 카드: 칸 전체가 카드 그림 (그림이 없으면 글자 카드). 쓸 수 없으면 어둡게, 고른 카드는 노란 테두리.
        /// 그림에 없는 값만 표식으로 단다: 예상 피해(아래), 바뀐 비용(오른쪽 위). 가리키면 크게 보여 준다.
        /// </summary>
        private void CreateCard(HandCard card, int index)
        {
            const float height = HandCardHeight;
            var id = card.Id;
            var image = CardView.Create(handRow, card.Art, height, card.Title, card.Cost, card.Detail, card.Owner);
            if (index < 9)
            {
                // 숫자 키 (keyboard_number) — 카드 위
                var key = UiKit.Panel("Key", image.transform, new Color(0.13f, 0.14f, 0.16f, 0.9f)).Skin(skin.keyNumber);
                key.raycastTarget = false;
                key.rectTransform.PlaceAt(new Vector2(0.5f, 1f), new Vector2(0, 22), new Vector2(28, 18));
                var digit = UiKit.Label(key.transform, (index + 1).ToString(), 14, TextAnchor.MiddleCenter);
                digit.rectTransform.Fill();
            }
            var button = image.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => CardClicked?.Invoke(id));
            var colors = button.colors;
            colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
            button.colors = colors;
            if (!card.Usable) image.color *= new Color(0.5f, 0.5f, 0.5f, 1f);
            if (card.Armed)
            {
                var outline = image.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.85f, 0.25f, 1f);
                outline.effectDistance = new Vector2(5, 5);
            }

            if (card.Art != null && !string.IsNullOrEmpty(card.Owner) && card.Owner != "공용")
                CardView.Badge(image.transform, card.Owner, new Vector2(0.03f, 0.62f), UiKit.TextColor, 14);
            if (card.Damage > 0)
                CardView.Badge(image.transform, $"피해 {card.Damage}", new Vector2(0.97f, 0.62f), UiKit.AccentColor, 18);
            if (card.Cost != card.BaseCost)
                CardView.Badge(image.transform, card.Cost.ToString(), new Vector2(0.97f, 0.95f),
                    card.Cost < card.BaseCost ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.5f, 0.45f), 24);

            string extra = card.Damage > 0 ? $"예상 피해 {card.Damage}" : null;
            if (card.Cost != card.BaseCost) extra = (extra != null ? extra + "   " : "") + $"비용 {card.BaseCost} → {card.Cost}";
            var c = card;
            CardHover.Attach(image, root, (parent, h) => CardView.Create(parent, c.Art, h, c.Title, c.Cost, c.Detail, c.Owner), extra);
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
            label.rectTransform.anchoredPosition = ToCanvas(world);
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
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame) queuePanel.gameObject.SetActive(!queuePanel.gameObject.activeSelf);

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
