using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 코드로 uGUI 를 만드는 도우미. 기술 완성본 단계의 임시 화면용이다 — UI 작업 때 프리팹으로 바꿔도 화면 클래스의 공개 함수는 그대로 둔다.
    /// 글꼴은 OS 글꼴(맑은 고딕 등)에서 만든다. 한글 글리프가 확실히 있게 하려는 것이다.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.88f);
        public static readonly Color ButtonColor = new Color(0.22f, 0.25f, 0.32f, 1f);
        public static readonly Color AccentColor = new Color(0.95f, 0.75f, 0.3f, 1f);
        public static readonly Color TextColor = new Color(0.93f, 0.94f, 0.96f, 1f);
        public static readonly Color MutedText = new Color(0.65f, 0.68f, 0.74f, 1f);

        private static Font font;

        /// <summary>
        /// 게임 글꼴을 정한다 (UI 스킨의 SUIT Bold — 프로젝트에 넣어 둔 파일이라 설치 여부와 상관없다).
        /// 화면을 만들기 전에 부른다. null 이면 OS 글꼴(SUIT → 맑은 고딕 …)을 쓴다.
        /// </summary>
        public static void UseFont(Font gameFont)
        {
            if (gameFont != null) font = gameFont;
        }

        public static Font Font
        {
            get
            {
                if (font != null) return font;
                try
                {
                    font = Font.CreateDynamicFontFromOSFont(
                        new[] { "SUIT Bold", "SUIT", "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Arial" }, 18);
                }
                catch (Exception)
                {
                    font = null;
                }

                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        public static Canvas Canvas(string name, int sortingOrder, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>앵커(0~1)와 앵커 기준 픽셀 여백으로 자리를 잡는다.</summary>
        public static RectTransform Place(this RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        /// <summary>한 점(앵커)에 크기를 고정해 놓는다. pivot 도 같은 점.</summary>
        public static RectTransform PlaceAt(this RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Fill(this RectTransform rect) => rect.Place(Vector2.zero, Vector2.one);

        /// <summary>부모의 왼쪽 위 기준 픽셀 좌표·크기로 놓는다 (1920×1080 시안 좌표를 그대로 쓸 때).</summary>
        public static RectTransform At(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        public static Image Panel(string name, Transform parent, Color color)
        {
            var rect = Rect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        public static Text Label(Transform parent, string text, int size = 20, TextAnchor align = TextAnchor.MiddleLeft,
            Color? color = null)
        {
            var rect = Rect("Label", parent);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = Font;
            label.text = text;
            label.fontSize = size;
            label.alignment = align;
            label.color = color ?? TextColor;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        public static Button Button(Transform parent, string text, Action onClick, int size = 20)
        {
            var image = Panel("Button", parent, ButtonColor);
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            var label = Label(image.transform, text, size, TextAnchor.MiddleCenter);
            label.rectTransform.Fill();
            return button;
        }

        public static void SetText(this Button button, string text) => button.GetComponentInChildren<Text>(true).text = text;

        /// <summary>
        /// 그림 칸(UiSkinAsset)의 그림을 입힌다. 그림이 없으면 아무것도 하지 않는다(기본 색 상자 그대로).
        /// 9-슬라이스 테두리가 있으면 늘려 쓰고(Sliced), 없으면 그대로 늘린다.
        /// </summary>
        public static Image Skin(this Image image, Sprite sprite)
        {
            if (sprite == null) return image;
            image.sprite = sprite;
            image.color = Color.white;
            image.type = sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            return image;
        }

        /// <summary>글자가 그림에 들어 있는 버튼. 그림이 없으면 글자 버튼으로 나온다.</summary>
        public static Button ImageButton(Transform parent, Sprite sprite, string fallbackText, Action onClick, int size = 20)
        {
            var button = Button(parent, fallbackText, onClick, size);
            if (sprite == null) return button;
            button.image.Skin(sprite);
            button.image.preserveAspect = true;
            button.GetComponentInChildren<Text>().enabled = false;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 1f, 0.85f, 1f);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.8f);
            button.colors = colors;
            return button;
        }

        /// <summary>그림 색을 곱한다 (흰 아이콘을 원하는 색으로).</summary>
        public static Image Tint(this Image image, Color color)
        {
            if (image.sprite != null) image.color = color;
            return image;
        }

        /// <summary>그림이 있으면 그림, 없으면 색 칸.</summary>
        public static Image Picture(Transform parent, Sprite sprite, Color fallback)
        {
            var image = Panel("Picture", parent, sprite != null ? Color.white : fallback);
            image.sprite = sprite;
            image.preserveAspect = sprite != null;
            image.raycastTarget = false;
            return image;
        }
    }
}
