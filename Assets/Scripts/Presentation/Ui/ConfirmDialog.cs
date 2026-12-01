using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 확인 창: 화면을 어둡게 덮고 글과 '확인'·'취소'. Esc = 취소, Enter = 확인. 어느 쪽이든 닫히며 Closed 를 알린다.
    /// 다른 화면 위에 뜨도록 자기 캔버스(정렬 순서 50)를 가진다.
    /// 한 번에 하나만 뜬다. 열 때 UI 선택을 비운다 — 창을 연 버튼이 선택된 채로 남으면 Enter(UI 제출)가 그 버튼을 다시 눌러
    /// 창이 하나 더 뜨고, 화면이 바뀐 뒤에도 그 창이 남는다 (0.1.1 버그). 연 프레임의 키 입력은 받지 않는다.
    /// </summary>
    public sealed class ConfirmDialog : MonoBehaviour
    {
        /// <summary>닫힌 프레임 번호 — 같은 프레임의 Esc 를 아래 화면이 다시 받지 않게.</summary>
        public static int LastClosedFrame { get; private set; } = -1;

        public event Action Closed;

        /// <summary>지금 떠 있는 확인 창 (없으면 null).</summary>
        public static ConfirmDialog Current { get; private set; }

        private Action onConfirm;
        private bool done;
        private int openedFrame;

        public static ConfirmDialog Show(string message, string confirmText, Action onConfirm)
        {
            if (Current != null) return Current;
            UiKit.EnsureEventSystem();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            var canvas = UiKit.Canvas("ConfirmDialog", 50);
            var dialog = canvas.gameObject.AddComponent<ConfirmDialog>();
            Current = dialog;
            dialog.onConfirm = onConfirm;
            dialog.openedFrame = Time.frameCount;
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
            if (keyboard == null || done || Time.frameCount == openedFrame) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Close(false);
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Close(true);
        }

        private void Close(bool confirmed)
        {
            if (done) return;
            done = true;
            LastClosedFrame = Time.frameCount;
            if (Current == this) Current = null;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Destroy(gameObject);
            Closed?.Invoke();
            if (confirmed) onConfirm?.Invoke();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }
    }
}
