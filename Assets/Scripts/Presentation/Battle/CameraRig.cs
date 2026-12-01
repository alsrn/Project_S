using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 카메라 조작의 한 창구 (1.1: 행동 연출과 별개인 입력 기능). 화면 코드는 이 클래스만 부른다 — Fit / Focus / Shake.
    /// WASD·방향키 또는 가운데 버튼 끌기로 이동, 휠로 줌.
    ///
    /// 두 가지 방식:
    /// - Cinemachine (게임 씬 기본): 이 컴포넌트가 '바라볼 점(Target)'을 움직이고, CinemachineCamera 의 Position Composer 가
    ///   그 점을 부드럽게 따라간다. 줌은 렌즈의 Orthographic Size. 흔들림은 Impulse Source. 감쇠·구도는 CinemachineCamera 인스펙터에서 고친다.
    /// - 직접 (Cinemachine 오브젝트가 없을 때): 카메라 위치·크기를 바로 바꾼다.
    /// 메뉴 Project S > 게임 씬 만들기 가 Cinemachine 구성을 만들어 GameRoot 에 연결한다.
    /// 픽셀퍼펙트·PPU 는 [미정] (14.3.2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CameraRig : MonoBehaviour
    {
        [Tooltip("화면을 그리는 카메라 (Cinemachine Brain 이 붙은 Main Camera)")]
        [SerializeField] private Camera outputCamera;

        [Tooltip("비우면 직접 방식")]
        [SerializeField] private CinemachineCamera virtualCamera;

        [Tooltip("Cinemachine 이 따라가는 점. 비우면 직접 방식")]
        [SerializeField] private Transform target;

        [Tooltip("흔들림. 비우면 흔들지 않는다")]
        [SerializeField] private CinemachineImpulseSource impulse;

        public float PanSpeed = 12f;
        public float MinSize = 4f;
        public float MaxSize = 14f;
        public float ZoomStep = 0.8f;

        private Rect bounds;
        private float size = 8f;
        private bool ready;

        public Camera Camera => outputCamera;
        private bool UsesCinemachine => virtualCamera != null && target != null;

        /// <summary>Cinemachine 구성이 없는 씬용: 카메라에 직접 방식 조작기를 붙인다.</summary>
        public static CameraRig Direct(Camera camera)
        {
            var rig = camera.GetComponent<CameraRig>();
            if (rig == null) rig = camera.gameObject.AddComponent<CameraRig>();
            rig.outputCamera = camera;
            return rig;
        }

        /// <summary>맵 크기에 맞춰 범위를 정하고, 아군 배치 구역(아래쪽)이 보이게 바로 옮긴다.</summary>
        public void Fit(int width, int height)
        {
            if (outputCamera != null) outputCamera.orthographic = true;
            bounds = new Rect(-0.5f, -(height - 0.5f), width, height);
            size = Mathf.Clamp(height / 2f * 0.75f + 1f, MinSize, MaxSize);
            ready = true;
            Focus(new Vector3((width - 1) / 2f, -(height - 1) * 0.65f, 0f), snap: true);
        }

        /// <param name="snap">true 면 부드럽게 따라가지 않고 바로 옮긴다.</param>
        public void Focus(Vector3 world, bool snap = false)
        {
            SetPoint(new Vector3(world.x, world.y, 0f));
            if (snap && UsesCinemachine) virtualCamera.PreviousStateIsValid = false;
            Apply();
        }

        /// <summary>화면 흔들기 (피격 등). 세기 1 = 기본 Impulse 크기.</summary>
        public void Shake(float force)
        {
            if (impulse != null && force > 0f) impulse.GenerateImpulseWithForce(force);
        }

        private Vector3 Point => UsesCinemachine ? target.position : outputCamera.transform.position;

        private void SetPoint(Vector3 p)
        {
            if (ready)
            {
                p.x = Mathf.Clamp(p.x, bounds.xMin, bounds.xMax);
                p.y = Mathf.Clamp(p.y, bounds.yMin, bounds.yMax);
            }

            if (UsesCinemachine) target.position = new Vector3(p.x, p.y, 0f);
            else if (outputCamera != null) outputCamera.transform.position = new Vector3(p.x, p.y, -10f);
        }

        private void Apply()
        {
            if (UsesCinemachine)
            {
                var lens = virtualCamera.Lens;
                lens.OrthographicSize = size;
                virtualCamera.Lens = lens;
            }
            else if (outputCamera != null)
            {
                outputCamera.orthographicSize = size;
            }
        }

        private void Update()
        {
            if (!ready || outputCamera == null) return;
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

            var point = Point + (Vector3)(move * PanSpeed * size / 8f * Time.deltaTime);

            if (mouse != null)
            {
                if (mouse.middleButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    float unitsPerPixel = size * 2f / Screen.height;
                    point -= new Vector3(delta.x, delta.y, 0) * unitsPerPixel;
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) size = Mathf.Clamp(size - Mathf.Sign(scroll) * ZoomStep, MinSize, MaxSize);
            }

            SetPoint(point);
            Apply();
        }
    }
}
