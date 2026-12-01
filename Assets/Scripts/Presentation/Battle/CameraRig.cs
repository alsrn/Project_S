using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 카메라 조작의 한 창구 (1.1: 행동 연출과 별개인 입력 기능). 화면 코드는 이 클래스만 부른다.
    /// 플레이어 조작: WASD·방향키 또는 가운데 버튼 끌기로 이동, 휠로 줌 (자동 따라가기는 멈춘다).
    ///
    /// 연출 기준 (CLAUDE.md 「v3 반영 전 변경」 카메라):
    /// - FitMap: 맵 전체가 UI 에 가리지 않게 (기본·최대 줌아웃). 위·아래 UI 높이(UiTop/UiBottom, 1080 기준 픽셀)를 피한다.
    /// - Frame(가운데, 반경): '반경 N칸이 보이게' = 화면 세로 절반이 N칸.
    /// - Track: 움직이는 것을 따라간다 (이동 중 반경 10~13칸).
    /// - PushView / PopView: 잠깐 줌인했다가 원래 보던 곳으로 (궁극기).
    ///
    /// 두 가지 방식:
    /// - Cinemachine (게임 씬 기본): 이 컴포넌트가 '바라볼 점(Target)'을 움직이고, CinemachineCamera 의 Position Composer 가
    ///   그 점을 부드럽게 따라간다. 줌은 렌즈의 Orthographic Size 를 부드럽게 바꾼다. 흔들림은 Impulse Source.
    /// - 직접 (Cinemachine 오브젝트가 없을 때): 카메라 위치·크기를 바로 바꾼다.
    /// 픽셀퍼펙트는 [미정] (14.3.2).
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
        public float MinSize = 2.5f;
        public float ZoomStep = 0.8f;

        [Tooltip("줌이 따라가는 빠르기 (클수록 빠르다)")]
        public float ZoomSharpness = 6f;

        [Tooltip("맵 전체 보기에서 피할 위쪽 UI 높이 (1080 기준 픽셀)")]
        public float UiTop = 140f;

        [Tooltip("맵 전체 보기에서 피할 아래쪽 UI 높이 (1080 기준 픽셀)")]
        public float UiBottom = 250f;

        private Rect bounds;
        private float size = 8f;
        private float desiredSize = 8f;
        private float maxSize = 14f;
        private bool ready;
        private Func<Vector3> tracking;
        private readonly Stack<(Vector3 point, float size)> pushed = new Stack<(Vector3, float)>();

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

        /// <summary>맵 크기에 맞춰 범위를 정하고 맵 전체 보기로 바로 옮긴다.</summary>
        public void Fit(int width, int height)
        {
            if (outputCamera != null) outputCamera.orthographic = true;
            bounds = new Rect(-0.5f, -(height - 0.5f), width, height);
            ready = true;
            tracking = null;
            pushed.Clear();
            FitMap(snap: true);
        }

        /// <summary>맵 전체가 위·아래 UI 에 가리지 않게 보이는 크기와 위치. 최대 줌아웃 값이기도 하다.</summary>
        public void FitMap(bool snap = false)
        {
            float usable = Mathf.Clamp01((1080f - UiTop - UiBottom) / 1080f);
            float half = bounds.height / 2f / Mathf.Max(0.2f, usable);
            float aspect = outputCamera != null ? Mathf.Max(0.5f, outputCamera.aspect) : 16f / 9f;
            half = Mathf.Max(half, bounds.width / 2f / aspect + 0.5f);
            maxSize = half;
            // 위·아래 UI 높이 차이만큼 맵 가운데를 화면의 남는 띠 가운데로 옮긴다
            float shift = (UiBottom - UiTop) / 2f / 1080f * 2f * half;
            Frame(new Vector3(bounds.center.x, bounds.center.y - shift, 0f), half, snap);
        }

        /// <summary>그 점을 가운데로, 화면 세로 절반이 halfHeight 칸이 되게. 따라가기는 멈춘다.</summary>
        public void Frame(Vector3 world, float halfHeight, bool snap = false)
        {
            tracking = null;
            desiredSize = Mathf.Clamp(halfHeight, MinSize, Mathf.Max(MinSize, maxSize));
            SetPoint(world);
            if (snap)
            {
                size = desiredSize;
                if (UsesCinemachine) virtualCamera.PreviousStateIsValid = false;
            }

            ApplySize();
        }

        /// <summary>대상을 계속 따라간다 (StopTracking 이나 다른 Frame 까지).</summary>
        public void Track(Func<Vector3> follow, float halfHeight)
        {
            tracking = follow;
            desiredSize = Mathf.Clamp(halfHeight, MinSize, Mathf.Max(MinSize, maxSize));
        }

        public void StopTracking() => tracking = null;

        /// <summary>지금 보던 곳을 기억하고 그 점으로 줌인한다. PopView 로 돌아간다.</summary>
        public void PushView(Vector3 world, float halfHeight)
        {
            pushed.Push((Point, desiredSize));
            Frame(world, halfHeight);
        }

        public void PopView()
        {
            if (pushed.Count == 0) return;
            var (point, previous) = pushed.Pop();
            Frame(point, previous);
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
                p.y = Mathf.Clamp(p.y, bounds.yMin - maxSize * 0.3f, bounds.yMax + maxSize * 0.3f);
            }

            if (UsesCinemachine) target.position = new Vector3(p.x, p.y, 0f);
            else if (outputCamera != null) outputCamera.transform.position = new Vector3(p.x, p.y, -10f);
        }

        private void ApplySize()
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

            var point = Point;
            bool manual = move != Vector2.zero;
            point += (Vector3)(move * PanSpeed * size / 8f * Time.deltaTime);

            if (mouse != null)
            {
                if (mouse.middleButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    float unitsPerPixel = size * 2f / Screen.height;
                    point -= new Vector3(delta.x, delta.y, 0) * unitsPerPixel;
                    manual |= delta != Vector2.zero;
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    desiredSize = Mathf.Clamp(desiredSize - Mathf.Sign(scroll) * ZoomStep, MinSize, Mathf.Max(MinSize, maxSize));
            }

            if (manual) tracking = null;
            else if (tracking != null) point = tracking();

            SetPoint(point);
            size = Mathf.Lerp(size, desiredSize, 1f - Mathf.Exp(-ZoomSharpness * Time.deltaTime));
            ApplySize();
        }
    }
}
