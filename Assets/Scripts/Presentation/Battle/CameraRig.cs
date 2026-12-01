using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 카메라 이동·줌 (1.1: 행동 연출과 별개인 입력 기능). WASD·방향키 또는 가운데 버튼 끌기로 이동, 휠로 줌.
    /// 픽셀퍼펙트·PPU 는 [미정] (14.3.2) — 아트가 들어올 때 정한다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        public float PanSpeed = 12f;
        public float MinSize = 4f;
        public float MaxSize = 14f;

        private Camera cam;
        private Rect bounds;

        public void Fit(int width, int height)
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            bounds = new Rect(-0.5f, -(height - 0.5f), width, height);
            cam.orthographicSize = Mathf.Clamp(height / 2f * 0.75f + 1f, MinSize, MaxSize);
            // 아군 배치 구역(아래쪽)이 보이게 시작한다
            transform.position = new Vector3((width - 1) / 2f, -(height - 1) * 0.65f, -10f);
            Clamp();
        }

        public void Focus(Vector3 world)
        {
            transform.position = new Vector3(world.x, world.y, -10f);
            Clamp();
        }

        private void Update()
        {
            if (cam == null) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var move = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1;
            }

            transform.position += (Vector3)(move * PanSpeed * cam.orthographicSize / 8f * Time.deltaTime);

            if (mouse != null)
            {
                if (mouse.middleButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    float unitsPerPixel = cam.orthographicSize * 2f / Screen.height;
                    transform.position -= new Vector3(delta.x, delta.y, 0) * unitsPerPixel;
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    cam.orthographicSize = Mathf.Clamp(cam.orthographicSize - Mathf.Sign(scroll) * 0.8f, MinSize, MaxSize);
            }

            Clamp();
        }

        private void Clamp()
        {
            var p = transform.position;
            p.x = Mathf.Clamp(p.x, bounds.xMin, bounds.xMax);
            p.y = Mathf.Clamp(p.y, bounds.yMin, bounds.yMax);
            transform.position = p;
        }
    }
}
