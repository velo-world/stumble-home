using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// Phase 1 프로토타입용 입력 래퍼.
    /// 프로젝트의 Active Input Handling 설정이 Input System(New) / Input Manager(Old) / Both 중
    /// 어느 쪽이어도 컴파일되고 동작하도록 두 경로를 조건부 컴파일로 감싼다.
    /// 조작 계획이 확정되면 Input Actions asset으로 교체한다.
    /// </summary>
    public static class StumbleInput
    {
        /// <summary>W/S 전후 이동량 (-1 ~ 1).</summary>
        public static float MoveAxis
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                if (keyboard == null) return 0f;
                float forward = keyboard.wKey.isPressed ? 1f : 0f;
                float backward = keyboard.sKey.isPressed ? 1f : 0f;
                return forward - backward;
#elif ENABLE_LEGACY_INPUT_MANAGER
                float forward = Input.GetKey(KeyCode.W) ? 1f : 0f;
                float backward = Input.GetKey(KeyCode.S) ? 1f : 0f;
                return forward - backward;
#else
                return 0f;
#endif
            }
        }

        /// <summary>A/D 카운터 스티어링 (-1 왼쪽 ~ 1 오른쪽).</summary>
        public static float CounterAxis
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                if (keyboard == null) return 0f;
                float right = keyboard.dKey.isPressed ? 1f : 0f;
                float left = keyboard.aKey.isPressed ? 1f : 0f;
                return right - left;
#elif ENABLE_LEGACY_INPUT_MANAGER
                float right = Input.GetKey(KeyCode.D) ? 1f : 0f;
                float left = Input.GetKey(KeyCode.A) ? 1f : 0f;
                return right - left;
#else
                return 0f;
#endif
            }
        }

        /// <summary>마우스 이동량(픽셀/프레임). 마우스가 없으면 0.</summary>
        public static Vector2 MouseDelta
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Mouse mouse = Mouse.current;
                return mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
                // 레거시 마우스 축은 픽셀의 약 0.1배로 돌아오므로 픽셀 단위로 맞춘다.
                return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>Shift 달리기.</summary>
        public static bool SprintHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                if (keyboard == null) return false;
                return keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#else
                return false;
#endif
            }
        }

        /// <summary>Space 점프.</summary>
        public static bool JumpPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Space);
#else
                return false;
#endif
            }
        }

        /// <summary>C 또는 Ctrl 중심 잡기.</summary>
        public static bool CenterHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && (keyboard.cKey.isPressed || keyboard.leftCtrlKey.isPressed);
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.LeftControl);
#else
                return false;
#endif
            }
        }

        /// <summary>E 잡기(전봇대·팀원 붙잡기).</summary>
        public static bool GrabHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.eKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKey(KeyCode.E);
#else
                return false;
#endif
            }
        }

        /// <summary>좌클릭 때리기/밀치기.</summary>
        public static bool PunchPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Mouse mouse = Mouse.current;
                return mouse != null && mouse.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(0);
#else
                return false;
#endif
            }
        }

        /// <summary>F 또는 우클릭 발로 까기.</summary>
        public static bool KickPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                Mouse mouse = Mouse.current;
                bool key = keyboard != null && keyboard.fKey.wasPressedThisFrame;
                bool rmb = mouse != null && mouse.rightButton.wasPressedThisFrame;
                return key || rmb;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(1);
#else
                return false;
#endif
            }
        }

        /// <summary>X 토하기.</summary>
        public static bool ThrowUpPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.xKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.X);
#else
                return false;
#endif
            }
        }

        /// <summary>Q 와사바리(목감싸 다리걸기 = 밭다리).</summary>
        public static bool WasaBariPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.qKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Q);
#else
                return false;
#endif
            }
        }

        /// <summary>G 사람 들기(업기) 누름 — 누를 때마다 들기/내리기가 토글된다.</summary>
        public static bool LiftPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.gKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.G);
#else
                return false;
#endif
            }
        }

        /// <summary>1번: 테스트용 술 한 잔.</summary>
        public static bool DrinkPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.digit1Key.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Alpha1);
#else
                return false;
#endif
            }
        }

        /// <summary>2번: 테스트용 숙취해소제.</summary>
        public static bool SoberPillPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.digit2Key.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Alpha2);
#else
                return false;
#endif
            }
        }

        /// <summary>R 마지막 체크포인트로 복귀.</summary>
        public static bool ResetToCheckpointPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.R);
#else
                return false;
#endif
            }
        }

        /// <summary>Esc 커서 잠금 해제용.</summary>
        public static bool CancelPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Escape);
#else
                return false;
#endif
            }
        }
    }
}
