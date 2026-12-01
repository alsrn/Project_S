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
    /// 출격 대기(스테이지 목표·몹 정보)는 스테이지 선택 화면의 오른쪽에 합쳤다 (StageSelectScreen, 시안 '출격대기화면').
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

            // 버전 (Player Settings 의 Version — 프리릴리즈 빌드는 0.1.0)
            var version = UiKit.Label(root, $"v{Application.version}" + (Debug.isDebugBuild ? " (dev)" : ""), 18, TextAnchor.LowerRight, UiKit.MutedText);
            version.rectTransform.PlaceAt(new Vector2(1, 0), new Vector2(-24, 16), new Vector2(400, 30));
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
}
