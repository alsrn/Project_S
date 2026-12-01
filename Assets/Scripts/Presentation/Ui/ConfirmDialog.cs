using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 확인 창: 화면을 어둡게 덮고 글과 '확인'·'취소'. Esc = 취소, Enter = 확인. 어느 쪽이든 닫히며 Closed 를 알린다.
    /// 다른 화면 위에 뜨도록 자기 캔버스(정렬 순서 50)를 가진다.
    /// </summary>
    public sealed class ConfirmDialog : MonoBehaviour
    {
        /// <summary>닫힌 프레임 번호 — 같은 프레임의 Esc 를 아래 화면이 다시 받지 않게.</summary>
        public static int LastClosedFrame { get; private set; } = -1;

        public event Action Closed;

        private Action onConfirm;
        private bool done;

        public static ConfirmDialog Show(string message, string confirmText, Action onConfirm)
        {
            UiKit.EnsureEventSystem();
            var canvas = UiKit.Canvas("ConfirmDialog", 50);
            var dialog = canvas.gameObject.AddComponent<ConfirmDialog>();
            dialog.onConfirm = onConfirm;
            var root = (RectTransform)canvas.transform;

            UiKit.Panel("Dim", root, new Color(0, 0, 0, 0.6f)).rectTransform.Fill();
            var box = UiKit.Panel("Box", root, new Color(0.12f, 0.12f, 0.14f, 0.98f)).rectTransform
                .PlaceAt(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 300));
            var strip = UiKit.Panel("Strip", box, new Color(0.93f, 0.93f, 0.93f));
            strip.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, -8), Vector2.zero);
            UiKit.Label(box, message, 26, TextAnchor.MiddleCenter).rectTransform
                .Place(Vector2.zero, Vector2.one, new Vector2(30, 110), new Vector2(-30, -30));

            var ok = UiKit.Button(box, confirmText, () => dialog.Close(true), 26);
            ok.image.color = new Color(0.28f, 0.68f, 1f);
            var okLabel = ok.GetComponentInChildren<Text>();
            okLabel.color = new Color(0.08f, 0.1f, 0.14f);
            okLabel.fontStyle = FontStyle.Bold;
            ((RectTransform)ok.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(110, 30), new Vector2(200, 64));
            var cancel = UiKit.Button(box, "취소", () => dialog.Close(false), 26);
            cancel.image.color = new Color(0.86f, 0.86f, 0.87f);
            cancel.GetComponentInChildren<Text>().color = new Color(0.12f, 0.12f, 0.14f);
            ((RectTransform)cancel.transform).PlaceAt(new Vector2(0.5f, 0), new Vector2(-110, 30), new Vector2(200, 64));
            return dialog;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || done) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Close(false);
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Close(true);
        }

        private void Close(bool confirmed)
        {
            if (done) return;
            done = true;
            LastClosedFrame = Time.frameCount;
            Destroy(gameObject);
            Closed?.Invoke();
            if (confirmed) onConfirm?.Invoke();
        }
    }
}
