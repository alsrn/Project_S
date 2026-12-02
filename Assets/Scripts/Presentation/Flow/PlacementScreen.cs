using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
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
    /// 유닛 배치 (1.2). 장부를 만들기 전 단계라 장부 없이 스테이지 정의만으로 그린다.
    /// 오른쪽 목록 또는 숫자 키 1·2·3 … 으로 캐릭터를 고르고 파란 배치 칸을 클릭하면 그 칸에 놓는다 (키보드 + 마우스, 2026-12-03). 이미 다른 캐릭터가 있으면 자리를 바꾼다.
    /// 처음에는 자동 배치로 채워 두므로 바로 시작해도 된다.
    /// </summary>
    public sealed class PlacementScreen : MonoBehaviour
    {
        public event Action<List<GridCoord>> Confirmed;
        public event Action Back;

        private StageDefinitionAsset stage;
        private IReadOnlyList<UnitDefinitionAsset> party;
        private GridCoord?[] placements;
        private int selected;
        private Camera cam;
        private BoardView board;
        private readonly List<SpriteRenderer> allyPieces = new List<SpriteRenderer>();
        private readonly List<float> allyScales = new List<float>();
        private readonly List<Text> allyLabels = new List<Text>();
        private readonly List<(Text label, Vector3 world)> enemyLabels = new List<(Text, Vector3)>();
        private readonly List<Button> slotButtons = new List<Button>();
        private RectTransform labelLayer;
        private Button start;

        public static PlacementScreen Create(StageDefinitionAsset stage, IReadOnlyList<UnitDefinitionAsset> party,
            IReadOnlyList<GridCoord> initial, CameraRig rig, UiSkinAsset skin = null)
        {
            var screen = new GameObject("Placement").AddComponent<PlacementScreen>();
            screen.Init(stage, party, initial, rig, skin != null ? skin : ScriptableObject.CreateInstance<UiSkinAsset>());
            return screen;
        }

        private void Init(StageDefinitionAsset stageAsset, IReadOnlyList<UnitDefinitionAsset> members, IReadOnlyList<GridCoord> initial,
            CameraRig rig, UiSkinAsset skin)
        {
            stage = stageAsset;
            party = members;
            cam = rig.Camera;
            placements = new GridCoord?[party.Count];
            for (int i = 0; i < party.Count && i < initial.Count; i++) placements[i] = initial[i];

            board = new GameObject("Board").AddComponent<BoardView>();
            board.transform.SetParent(transform, false);
            board.Build(stage.Width, stage.Height, stage.GroundTile);
            board.SetMarks(stage.DeployTiles().ToDictionary(c => c, _ => TileMark.Deploy));

            rig.Fit(stage.Width, stage.Height);

            UiKit.EnsureEventSystem();
            var canvas = UiKit.Canvas("PlacementUi", 15, transform);
            var root = (RectTransform)canvas.transform;
            labelLayer = UiKit.Rect("Labels", root).Fill();

            foreach (var e in stage.Enemies.Where(e => e.unit != null))
            {
                var world = BoardView.World(e.Coord);
                var art = e.unit.BoardSprite;
                RuntimeSprites.Renderer("Enemy", board.transform, art != null ? art : RuntimeSprites.Circle,
                    art != null ? Color.white : new Color(1f, 0.4f, 0.35f), 11, world, art != null ? 1f : 0.78f);
                enemyLabels.Add((Label(e.unit.DisplayName, new Color(1f, 0.8f, 0.75f)), world));
            }

            for (int i = 0; i < party.Count; i++)
            {
                allyPieces.Add(RuntimeSprites.Renderer($"Ally {i}", board.transform, party[i].BoardSprite != null ? party[i].BoardSprite : RuntimeSprites.Circle,
                    party[i].BoardSprite != null ? Color.white : party[i].Color, 11, Vector3.zero, 0.78f));
                allyScales.Add(party[i].BoardSprite != null ? 1f : 0.78f);
                allyLabels.Add(Label(party[i].DisplayName, new Color(0.8f, 0.9f, 1f)));
            }

            var top = UiKit.Panel("Top", root, UiKit.PanelColor).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, -56), Vector2.zero);
            UiKit.Label(top, $"{stage.DisplayName} · 배치   <color=#a0a6b0>숫자 키(1~{party.Count})나 오른쪽 목록으로 캐릭터를 고르고 파란 칸을 클릭하세요. 적 위치를 보고 정하세요.</color>", 22)
                .rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(20, 0), Vector2.zero);

            var panel = UiKit.Panel("Slots", root, UiKit.PanelColor).rectTransform
                .PlaceAt(new Vector2(1, 0.5f), new Vector2(-12, 40), new Vector2(300, 420));
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 14, 14);
            layout.spacing = 10;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            for (int i = 0; i < party.Count; i++)
            {
                int index = i;
                var b = UiKit.Button(panel, "", () => Select(index), 22);
                ((RectTransform)b.transform).sizeDelta = new Vector2(0, 64);
                slotButtons.Add(b);
            }

            var back = UiKit.Button(panel, "뒤로", () => Back?.Invoke(), 22);
            ((RectTransform)back.transform).sizeDelta = new Vector2(0, 56);
            start = UiKit.ImageButton(root, skin.battleStartButton, "전투 시작", () => Confirmed?.Invoke(placements.Select(p => p.Value).ToList()), 28);
            ((RectTransform)start.transform).PlaceAt(new Vector2(1, 0), new Vector2(-20, 30), new Vector2(250, 103));
            Refresh();
        }

        private Text Label(string text, Color color)
        {
            var label = UiKit.Label(labelLayer, text, 16, TextAnchor.MiddleCenter, color);
            label.rectTransform.sizeDelta = new Vector2(200, 24);
            label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
            return label;
        }

        private void Select(int index)
        {
            selected = index;
            Refresh();
        }

        private void Update()
        {
            // 숫자 키 1~n = 그 순서의 캐릭터 고르기 (위 줄 숫자·숫자 패드)
            var keyboard = Keyboard.current;
            if (keyboard != null)
                for (int i = 0; i < party.Count && i < 9; i++)
                    if (keyboard[Key.Digit1 + i].wasPressedThisFrame || keyboard[Key.Numpad1 + i].wasPressedThisFrame)
                        Select(i);

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                GridCoord? hovered = null;
                if (!overUi && board.TryCoordAt(cam.ScreenToWorldPoint(mouse.position.ReadValue()), out var c)) hovered = c;
                board.SetHover(hovered);
                if (hovered.HasValue && mouse.leftButton.wasPressedThisFrame) Click(hovered.Value);
            }

            for (int i = 0; i < allyPieces.Count; i++)
            {
                bool placed = placements[i].HasValue;
                allyPieces[i].enabled = placed;
                if (placed) allyPieces[i].transform.position = BoardView.World(placements[i].Value);
                allyPieces[i].transform.localScale = Vector3.one * allyScales[i] * (i == selected ? 1.1f : 1f);
                SetLabel(allyLabels[i], placed, placed ? BoardView.World(placements[i].Value) : Vector3.zero);
            }

            foreach (var (label, world) in enemyLabels) SetLabel(label, true, world);
        }

        private void SetLabel(Text label, bool visible, Vector3 world)
        {
            label.gameObject.SetActive(visible);
            if (!visible) return;
            var screen = cam.WorldToScreenPoint(world + new Vector3(0, 0.62f, 0));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, screen, null, out var local);
            label.rectTransform.anchoredPosition = local;
        }

        private void Click(GridCoord c)
        {
            int occupant = Array.FindIndex(placements, p => p == c);
            if (occupant >= 0 && occupant != selected)
            {
                // 다른 캐릭터가 있는 칸: 그 캐릭터를 고른다 (두 번째 클릭에서 자리 바꾸기는 선택한 캐릭터를 옮겨서 한다)
                if (!stage.IsDeployable(c)) return;
                (placements[occupant], placements[selected]) = (placements[selected], c);
                Refresh();
                return;
            }

            if (!stage.IsDeployable(c) || stage.Enemies.Any(e => e.Coord == c)) return;
            placements[selected] = c;
            int next = Array.FindIndex(placements, p => !p.HasValue);
            if (next >= 0) selected = next;
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < slotButtons.Count; i++)
            {
                string where = placements[i].HasValue ? placements[i].Value.ToString() : "미배치";
                slotButtons[i].SetText($"{i + 1}. {party[i].DisplayName}   <size=18>{where}</size>");
                slotButtons[i].GetComponent<Image>().color = i == selected ? new Color(0.55f, 0.45f, 0.15f) : UiKit.ButtonColor;
            }

            start.interactable = placements.All(p => p.HasValue);
        }
    }
}
