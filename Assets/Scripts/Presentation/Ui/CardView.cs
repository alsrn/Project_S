using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 카드 한 장의 그림. 카드 그림이 있으면 칸 전체가 그 그림이다 — 이름·비용·설명이 그림에 들어 있으므로 글자를 덧쓰지 않는다.
    /// 그림이 없는 카드만 글자 카드(비용·이름·설명)로 그린다.
    /// 그때그때 바뀌는 값(예상 피해, 바뀐 비용)은 그림 밖의 표식(Badge)으로만 덧붙인다.
    /// </summary>
    public static class CardView
    {
        /// <summary>카드 그림의 가로/세로 (517×779).</summary>
        public const float Aspect = 517f / 779f;

        public static Image Create(Transform parent, Sprite art, float height, string title, int cost, string description, string owner = null)
        {
            var image = UiKit.Panel("Card", parent, UiKit.ButtonColor);
            image.rectTransform.sizeDelta = new Vector2(height * Aspect, height);
            if (art != null)
            {
                image.sprite = art;
                image.color = Color.white;
                image.preserveAspect = true;
                return image;
            }

            float k = height / 220f;
            var costLabel = UiKit.Label(image.transform, cost.ToString(), Mathf.RoundToInt(30 * k), TextAnchor.UpperLeft, UiKit.AccentColor);
            costLabel.rectTransform.Place(new Vector2(0, 0.8f), Vector2.one, new Vector2(8 * k, 0), new Vector2(-8 * k, -4 * k));
            if (!string.IsNullOrEmpty(owner))
            {
                var ownerLabel = UiKit.Label(image.transform, owner, Mathf.RoundToInt(15 * k), TextAnchor.UpperRight, UiKit.MutedText);
                ownerLabel.rectTransform.Place(new Vector2(0, 0.8f), Vector2.one, new Vector2(8 * k, 0), new Vector2(-8 * k, -8 * k));
            }

            var titleLabel = UiKit.Label(image.transform, title, Mathf.RoundToInt(20 * k), TextAnchor.MiddleCenter);
            titleLabel.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 0.75f), new Vector2(6 * k, 0), new Vector2(-6 * k, 0));
            var descLabel = UiKit.Label(image.transform, description ?? "", Mathf.RoundToInt(14 * k), TextAnchor.UpperCenter);
            descLabel.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(8 * k, 6 * k), new Vector2(-8 * k, 0));
            return image;
        }

        /// <summary>카드 위 표식 (예상 피해·장 수 등). anchor 는 카드 안 자리(0~1).</summary>
        public static Text Badge(Transform card, string text, Vector2 anchor, Color color, int size = 18)
        {
            var back = UiKit.Panel("Badge", card, new Color(0, 0, 0, 0.82f));
            back.raycastTarget = false;
            var label = UiKit.Label(back.transform, text, size, TextAnchor.MiddleCenter, color);
            label.rectTransform.Fill();
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            back.rectTransform.PlaceAt(anchor, Vector2.zero, new Vector2(Mathf.Max(size * 1.6f, label.preferredWidth + size), size * 1.5f));
            return label;
        }
    }

    /// <summary>가리킴 들어옴/나감을 알린다 (작은 설명 창용).</summary>
    public sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public event Action<bool> Hovered;

        public void OnPointerEnter(PointerEventData eventData) => Hovered?.Invoke(true);
        public void OnPointerExit(PointerEventData eventData) => Hovered?.Invoke(false);
        private void OnDisable() => Hovered?.Invoke(false);
    }

    /// <summary>
    /// 카드를 가리키면 크게 보여 준다 (작은 칸에서는 그림 속 글자를 읽기 어렵다). 크게 보인 카드 아래에 덧붙일 글(예상 피해 등)을 함께 띄운다.
    /// 화면 아래쪽 카드는 위로, 나머지는 옆으로 띄운다.
    /// </summary>
    public sealed class CardHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const float PreviewHeight = 520f;

        private RectTransform layer;
        private Func<Transform, float, Image> build;
        private string extra;
        private GameObject preview;

        /// <param name="layer">미리보기를 그릴 판 (캔버스 전체를 덮는 RectTransform)</param>
        /// <param name="build">미리보기 카드를 만드는 함수 (부모, 높이)</param>
        public static CardHover Attach(Graphic card, RectTransform layer, Func<Transform, float, Image> build, string extra = null)
        {
            var hover = card.gameObject.AddComponent<CardHover>();
            hover.layer = layer;
            hover.build = build;
            hover.extra = extra;
            card.raycastTarget = true;
            return hover;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            Hide();
            preview = UiKit.Rect("CardPreview", layer).gameObject;
            var rect = (RectTransform)preview.transform;
            var card = build(rect, PreviewHeight);
            card.raycastTarget = false;
            foreach (var g in card.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            var size = new Vector2(PreviewHeight * CardView.Aspect, PreviewHeight);
            card.rectTransform.PlaceAt(new Vector2(0.5f, 1f), Vector2.zero, size);

            float extraHeight = 0f;
            if (!string.IsNullOrEmpty(extra))
            {
                var back = UiKit.Panel("Extra", rect, new Color(0, 0, 0, 0.85f));
                back.raycastTarget = false;
                var label = UiKit.Label(back.transform, extra, 22, TextAnchor.MiddleCenter);
                label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 4), new Vector2(-10, -4));
                extraHeight = label.preferredHeight + 14;
                back.rectTransform.PlaceAt(new Vector2(0.5f, 0f), Vector2.zero, new Vector2(size.x, extraHeight));
            }

            rect.sizeDelta = new Vector2(size.x, size.y + extraHeight);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            // 카드 자리(판 좌표)를 보고 위 또는 옆에 둔다
            var self = (RectTransform)transform;
            var corners = new Vector3[4];
            self.GetWorldCorners(corners);
            Vector2 min = layer.InverseTransformPoint(corners[0]);
            Vector2 max = layer.InverseTransformPoint(corners[2]);
            var half = layer.rect.size / 2f;
            var box = rect.sizeDelta;
            Vector2 pos = (min.y + half.y) < layer.rect.height * 0.35f
                ? new Vector2((min.x + max.x) / 2f, max.y + 12 + box.y / 2f)
                : (min.x + max.x) / 2f < 0
                    ? new Vector2(max.x + 16 + box.x / 2f, (min.y + max.y) / 2f)
                    : new Vector2(min.x - 16 - box.x / 2f, (min.y + max.y) / 2f);
            pos.x = Mathf.Clamp(pos.x, -half.x + box.x / 2f + 8, half.x - box.x / 2f - 8);
            pos.y = Mathf.Clamp(pos.y, -half.y + box.y / 2f + 8, half.y - box.y / 2f - 8);
            rect.anchoredPosition = pos;
            preview.transform.SetAsLastSibling();
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        private void Hide()
        {
            if (preview != null) Destroy(preview);
            preview = null;
        }

        private void OnDisable() => Hide();
        private void OnDestroy() => Hide();
    }
}
