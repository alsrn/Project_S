using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectS.Presentation.Ui
{
    /// <summary>
    /// 빌드에서 콘솔 대신 보는 에러 표시 (개발용). 에러·예외 로그가 나면 화면 왼쪽 위에 최근 것부터 몇 줄 띄운다.
    /// F1 로 숨기기/보이기. 로그 파일 위치는 Application.consoleLogPath.
    /// </summary>
    public sealed class ErrorOverlay : MonoBehaviour
    {
        private const int MaxLines = 6;
        private readonly Queue<string> lines = new Queue<string>();
        private Text text;
        private Image panel;
        private int count;
        private bool hidden;

        public static ErrorOverlay Create()
        {
            var canvas = UiKit.Canvas("ErrorOverlay", 100);
            var overlay = canvas.gameObject.AddComponent<ErrorOverlay>();
            overlay.panel = UiKit.Panel("Errors", canvas.transform, new Color(0.25f, 0.02f, 0.02f, 0.85f));
            overlay.panel.raycastTarget = false;
            overlay.panel.rectTransform.PlaceAt(new Vector2(0, 1), new Vector2(10, -64), new Vector2(900, 190));
            overlay.text = UiKit.Label(overlay.panel.transform, "", 15, TextAnchor.UpperLeft, new Color(1f, 0.85f, 0.85f));
            overlay.text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 6), new Vector2(-10, -6));
            overlay.panel.gameObject.SetActive(false);
            return overlay;
        }

        private void OnEnable() => Application.logMessageReceived += OnLog;
        private void OnDisable() => Application.logMessageReceived -= OnLog;

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            count++;
            string first = message.Split('\n')[0];
            if (first.Length > 160) first = first.Substring(0, 160) + "…";
            lines.Enqueue(first);
            while (lines.Count > MaxLines) lines.Dequeue();
            text.text = $"<b>에러 {count}건</b> (F1 숨기기)\n" + string.Join("\n", lines);
            panel.gameObject.SetActive(!hidden);
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || !keyboard.f1Key.wasPressedThisFrame) return;
            hidden = !hidden;
            panel.gameObject.SetActive(!hidden && count > 0);
        }
    }
}
