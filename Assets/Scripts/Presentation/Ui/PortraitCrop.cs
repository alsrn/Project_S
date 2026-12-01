using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 스탠딩 일러스트를 얼굴 기준으로 잘라 칸에 넣는다 (편성 화면의 얼굴 띠·상반신 칸).
    /// 얼굴 자리·크기는 캐릭터 정의의 값(portraitFace, portraitFaceSize)을 쓴다 — 그림마다 구도가 달라서다.
    /// 칸 크기가 정해지거나 바뀔 때마다 다시 맞춘다.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class PortraitCrop : UIBehaviour
    {
        private Image image;
        private Vector2 face;
        private float faceSize;
        private Vector2 faceAt;
        private float faceHeight;

        /// <param name="face">그림 안 얼굴 가운데 (0~1, 왼쪽 아래 기준)</param>
        /// <param name="faceSize">얼굴 높이 / 그림 높이</param>
        /// <param name="faceAt">칸 안에서 얼굴을 둘 자리 (0~1)</param>
        /// <param name="faceHeight">칸 높이 대비 얼굴 높이</param>
        public static PortraitCrop Create(Transform parent, Sprite sprite, Vector2 face, float faceSize, Vector2 faceAt, float faceHeight,
            Color fallback)
        {
            var rect = UiKit.Rect("Portrait", parent);
            rect.gameObject.AddComponent<RectMask2D>();
            var crop = rect.gameObject.AddComponent<PortraitCrop>();
            crop.image = UiKit.Picture(rect, sprite, fallback);
            crop.image.preserveAspect = false;
            crop.face = face;
            crop.faceSize = Mathf.Max(0.01f, faceSize);
            crop.faceAt = faceAt;
            crop.faceHeight = faceHeight;
            if (sprite == null) crop.image.rectTransform.Fill();
            return crop;
        }

        protected override void Start() => Layout();

        protected override void OnRectTransformDimensionsChange() => Layout();

        private void Layout()
        {
            if (image == null || image.sprite == null) return;
            var size = ((RectTransform)transform).rect.size;
            if (size.y <= 0) return;
            var sprite = image.sprite;
            float h = size.y * faceHeight / faceSize;
            float w = h * sprite.rect.width / sprite.rect.height;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(size.x * faceAt.x - face.x * w, size.y * faceAt.y - face.y * h);
        }
    }
}
