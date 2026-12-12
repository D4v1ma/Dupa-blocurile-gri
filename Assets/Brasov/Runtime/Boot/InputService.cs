using UnityEngine;
#if ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Brasov.Game
{
    /// <summary>
    /// One place that reads the keyboard, mouse and gamepad, with either Unity input backend.
    /// Gameplay code reads the resulting values; nothing else touches the input APIs.
    /// Keyboard: WASD move, mouse look, Space jump / handbrake, Shift sprint, E interact, F enter/exit vehicle,
    /// Tab phone, M map, Esc pause, H horn, L lights, C camera, V push-to-talk, T chat, Q siren, B emote, F5 quick save.
    /// </summary>
    public sealed class InputService
    {
        public Vector2 Move;
        /// <summary>Camera rotation this frame, in degrees (x = yaw, y = pitch, already inverted if asked).</summary>
        public Vector2 Look;
        public float Zoom;
        public float Throttle, Brake, Steer;
        public bool JumpPressed, JumpHeld, SprintHeld, CrouchPressed, InteractPressed, VehiclePressed, PhonePressed, MapPressed;
        public bool PausePressed, CancelPressed, SubmitPressed, HornHeld, LightsPressed, HandbrakeHeld, CameraPressed, PushToTalkHeld;
        public bool ChatPressed, EmotePressed, SirenPressed, ScreenshotPressed, QuickSavePressed, DebugPressed, InventoryPressed;
        public bool UiUp, UiDown, UiLeft, UiRight, PrimaryClick;
        public Vector2 PointerPosition;
        public bool UsingGamepad { get; private set; }

        /// <summary>Set by the UI while a text field has focus: game keys are ignored.</summary>
        public bool TextFocus;
        /// <summary>Set by the UI while a menu needs the mouse pointer.</summary>
        public bool CursorWanted;

        float _rumbleUntil;

        public void Update(GameSettings s, float dt)
        {
            Clear();
#if ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM
            ReadInputSystem(s, dt);
#elif ENABLE_LEGACY_INPUT_MANAGER
            ReadLegacy(s, dt);
#endif
            if (TextFocus)
            {
                // Typing a message must not drive the car.
                Move = Vector2.zero;
                Throttle = Brake = Steer = 0f;
                JumpPressed = JumpHeld = SprintHeld = CrouchPressed = InteractPressed = VehiclePressed = PhonePressed = MapPressed = false;
                HornHeld = LightsPressed = HandbrakeHeld = CameraPressed = PushToTalkHeld = ChatPressed = EmotePressed = SirenPressed = false;
                QuickSavePressed = InventoryPressed = false;
            }
            if (s != null && s.invertY) Look.y = -Look.y;
            bool lockCursor = !CursorWanted && Application.isFocused;
            var wanted = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != wanted) Cursor.lockState = wanted;
            if (Cursor.visible == lockCursor) Cursor.visible = !lockCursor;
            if (_rumbleUntil > 0f && Time.unscaledTime > _rumbleUntil) StopRumble();
        }

        void Clear()
        {
            Move = Look = Vector2.zero;
            Zoom = Throttle = Brake = Steer = 0f;
            JumpPressed = JumpHeld = SprintHeld = CrouchPressed = InteractPressed = VehiclePressed = PhonePressed = MapPressed = false;
            PausePressed = CancelPressed = SubmitPressed = HornHeld = LightsPressed = HandbrakeHeld = CameraPressed = PushToTalkHeld = false;
            ChatPressed = EmotePressed = SirenPressed = ScreenshotPressed = QuickSavePressed = DebugPressed = InventoryPressed = false;
            UiUp = UiDown = UiLeft = UiRight = PrimaryClick = false;
        }

        /// <summary>Gamepad vibration (ignored without a gamepad or when disabled in settings).</summary>
        public void Rumble(GameSettings s, float low, float high, float seconds)
        {
            if (s != null && !s.vibration) return;
#if ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM
            var pad = Gamepad.current;
            if (pad == null) return;
            pad.SetMotorSpeeds(Mathf.Clamp01(low), Mathf.Clamp01(high));
            _rumbleUntil = Time.unscaledTime + seconds;
#endif
        }

        public void StopRumble()
        {
            _rumbleUntil = 0f;
#if ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM
            Gamepad.current?.ResetHaptics();
#endif
        }

        static float Axis(bool neg, bool pos) => (pos ? 1f : 0f) - (neg ? 1f : 0f);

        static Vector2 Deadzone(Vector2 v, float dz = 0.18f)
        {
            float m = v.magnitude;
            if (m < dz) return Vector2.zero;
            return v / m * Mathf.Min(1f, (m - dz) / (1f - dz));
        }

#if ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM
        static bool Held(Keyboard k, Key key) => k != null && k[key].isPressed;
        static bool Down(Keyboard k, Key key) => k != null && k[key].wasPressedThisFrame;

        void ReadInputSystem(GameSettings s, float dt)
        {
            var k = Keyboard.current;
            var m = Mouse.current;
            var g = Gamepad.current;
            float mouseSens = s != null ? s.mouseSensitivity : 1f;
            float padSens = s != null ? s.gamepadSensitivity : 1f;

            var move = new Vector2(Axis(Held(k, Key.A) || Held(k, Key.LeftArrow), Held(k, Key.D) || Held(k, Key.RightArrow)),
                                   Axis(Held(k, Key.S) || Held(k, Key.DownArrow), Held(k, Key.W) || Held(k, Key.UpArrow)));
            Throttle = Held(k, Key.W) || Held(k, Key.UpArrow) ? 1f : 0f;
            Brake = Held(k, Key.S) || Held(k, Key.DownArrow) ? 1f : 0f;
            Steer = move.x;
            if (m != null)
            {
                var d = m.delta.ReadValue();
                Look += d * (0.12f * mouseSens);
                Zoom += m.scroll.ReadValue().y / 120f;
                PointerPosition = m.position.ReadValue();
                PrimaryClick = m.leftButton.wasPressedThisFrame;
                if (d.sqrMagnitude > 4f || PrimaryClick) UsingGamepad = false;
            }
            if (k != null && k.anyKey.wasPressedThisFrame) UsingGamepad = false;

            JumpPressed = Down(k, Key.Space);
            JumpHeld = HandbrakeHeld = Held(k, Key.Space);
            SprintHeld = Held(k, Key.LeftShift);
            CrouchPressed = Down(k, Key.LeftCtrl);
            InteractPressed = Down(k, Key.E);
            VehiclePressed = Down(k, Key.F);
            PhonePressed = Down(k, Key.Tab);
            MapPressed = Down(k, Key.M);
            PausePressed = CancelPressed = Down(k, Key.Escape);
            SubmitPressed = Down(k, Key.Enter) || Down(k, Key.NumpadEnter);
            HornHeld = Held(k, Key.H);
            LightsPressed = Down(k, Key.L);
            CameraPressed = Down(k, Key.C);
            PushToTalkHeld = Held(k, Key.V);
            ChatPressed = Down(k, Key.T);
            EmotePressed = Down(k, Key.B);
            SirenPressed = Down(k, Key.Q);
            ScreenshotPressed = Down(k, Key.F12);
            QuickSavePressed = Down(k, Key.F5);
            DebugPressed = Down(k, Key.F3);
            InventoryPressed = Down(k, Key.I);
            UiUp = Down(k, Key.UpArrow);
            UiDown = Down(k, Key.DownArrow);
            UiLeft = Down(k, Key.LeftArrow);
            UiRight = Down(k, Key.RightArrow);

            if (g != null)
            {
                var ls = Deadzone(g.leftStick.ReadValue());
                var rs = Deadzone(g.rightStick.ReadValue(), 0.12f);
                bool active = ls != Vector2.zero || rs != Vector2.zero || g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed ||
                              g.buttonNorth.isPressed || g.rightTrigger.ReadValue() > 0.1f || g.leftTrigger.ReadValue() > 0.1f || g.startButton.isPressed;
                if (active) UsingGamepad = true;
                if (ls != Vector2.zero) move = ls;
                Look += new Vector2(rs.x, rs.y) * (170f * padSens * dt);
                Throttle = Mathf.Max(Throttle, g.rightTrigger.ReadValue());
                Brake = Mathf.Max(Brake, g.leftTrigger.ReadValue());
                if (Mathf.Abs(ls.x) > Mathf.Abs(Steer)) Steer = ls.x;
                JumpPressed |= g.buttonSouth.wasPressedThisFrame;
                JumpHeld |= g.buttonSouth.isPressed;
                HandbrakeHeld |= g.buttonSouth.isPressed;
                SprintHeld |= g.leftStickButton.isPressed || g.leftShoulder.isPressed;
                InteractPressed |= g.buttonWest.wasPressedThisFrame;
                VehiclePressed |= g.buttonNorth.wasPressedThisFrame;
                CancelPressed |= g.buttonEast.wasPressedThisFrame;
                SubmitPressed |= g.buttonSouth.wasPressedThisFrame;
                PausePressed |= g.startButton.wasPressedThisFrame;
                MapPressed |= g.selectButton.wasPressedThisFrame;
                PhonePressed |= g.dpad.up.wasPressedThisFrame;
                LightsPressed |= g.dpad.right.wasPressedThisFrame;
                EmotePressed |= g.dpad.down.wasPressedThisFrame;
                PushToTalkHeld |= g.dpad.left.isPressed;
                HornHeld |= g.leftStickButton.isPressed;
                CameraPressed |= g.rightStickButton.wasPressedThisFrame;
                SirenPressed |= g.rightShoulder.wasPressedThisFrame;
                UiUp |= g.dpad.up.wasPressedThisFrame;
                UiDown |= g.dpad.down.wasPressedThisFrame;
                UiLeft |= g.dpad.left.wasPressedThisFrame;
                UiRight |= g.dpad.right.wasPressedThisFrame;
            }
            Move = Vector2.ClampMagnitude(move, 1f);
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER && !(ENABLE_INPUT_SYSTEM && BRASOV_INPUT_SYSTEM)
        static readonly System.Collections.Generic.HashSet<string> MissingAxes = new System.Collections.Generic.HashSet<string>();

        static float SafeAxis(string name)
        {
            if (MissingAxes.Contains(name)) return 0f;
            try { return Input.GetAxisRaw(name); }
            catch (System.ArgumentException) { MissingAxes.Add(name); return 0f; } // axis not defined in the Input Manager
        }

        void ReadLegacy(GameSettings s, float dt)
        {
            float mouseSens = s != null ? s.mouseSensitivity : 1f;
            float padSens = s != null ? s.gamepadSensitivity : 1f;
            var move = new Vector2(Axis(Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow), Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)),
                                   Axis(Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow), Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)));
            Throttle = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f;
            Brake = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f;
            Steer = move.x;
            var d = new Vector2(SafeAxis("Mouse X"), SafeAxis("Mouse Y"));
            Look += d * (1.2f * mouseSens);
            Zoom += SafeAxis("Mouse ScrollWheel") * 10f;
            PointerPosition = Input.mousePosition;
            PrimaryClick = Input.GetMouseButtonDown(0);
            if (d.sqrMagnitude > 0.04f || PrimaryClick || Input.anyKeyDown && !JoystickButtonDown()) UsingGamepad = false;

            JumpPressed = Input.GetKeyDown(KeyCode.Space);
            JumpHeld = HandbrakeHeld = Input.GetKey(KeyCode.Space);
            SprintHeld = Input.GetKey(KeyCode.LeftShift);
            CrouchPressed = Input.GetKeyDown(KeyCode.LeftControl);
            InteractPressed = Input.GetKeyDown(KeyCode.E);
            VehiclePressed = Input.GetKeyDown(KeyCode.F);
            PhonePressed = Input.GetKeyDown(KeyCode.Tab);
            MapPressed = Input.GetKeyDown(KeyCode.M);
            PausePressed = CancelPressed = Input.GetKeyDown(KeyCode.Escape);
            SubmitPressed = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            HornHeld = Input.GetKey(KeyCode.H);
            LightsPressed = Input.GetKeyDown(KeyCode.L);
            CameraPressed = Input.GetKeyDown(KeyCode.C);
            PushToTalkHeld = Input.GetKey(KeyCode.V);
            ChatPressed = Input.GetKeyDown(KeyCode.T);
            EmotePressed = Input.GetKeyDown(KeyCode.B);
            SirenPressed = Input.GetKeyDown(KeyCode.Q);
            ScreenshotPressed = Input.GetKeyDown(KeyCode.F12);
            QuickSavePressed = Input.GetKeyDown(KeyCode.F5);
            DebugPressed = Input.GetKeyDown(KeyCode.F3);
            InventoryPressed = Input.GetKeyDown(KeyCode.I);
            UiUp = Input.GetKeyDown(KeyCode.UpArrow);
            UiDown = Input.GetKeyDown(KeyCode.DownArrow);
            UiLeft = Input.GetKeyDown(KeyCode.LeftArrow);
            UiRight = Input.GetKeyDown(KeyCode.RightArrow);

            // Gamepad through the default Input Manager axes (Xbox layout on Windows).
            var ls = Deadzone(new Vector2(SafeAxis("Horizontal"), SafeAxis("Vertical")));
            bool padButtons = JoystickButtonDown();
            if (padButtons) UsingGamepad = true;
            if (UsingGamepad && ls != Vector2.zero) move = ls;
            JumpPressed |= Input.GetKeyDown(KeyCode.JoystickButton0);
            JumpHeld |= Input.GetKey(KeyCode.JoystickButton0);
            HandbrakeHeld |= Input.GetKey(KeyCode.JoystickButton0);
            CancelPressed |= Input.GetKeyDown(KeyCode.JoystickButton1);
            InteractPressed |= Input.GetKeyDown(KeyCode.JoystickButton2);
            VehiclePressed |= Input.GetKeyDown(KeyCode.JoystickButton3);
            SprintHeld |= Input.GetKey(KeyCode.JoystickButton4) || Input.GetKey(KeyCode.JoystickButton8);
            SirenPressed |= Input.GetKeyDown(KeyCode.JoystickButton5);
            MapPressed |= Input.GetKeyDown(KeyCode.JoystickButton6);
            PausePressed |= Input.GetKeyDown(KeyCode.JoystickButton7);
            HornHeld |= Input.GetKey(KeyCode.JoystickButton8);
            CameraPressed |= Input.GetKeyDown(KeyCode.JoystickButton9);
            SubmitPressed |= Input.GetKeyDown(KeyCode.JoystickButton0);
            // Right stick only exists if the project defines these axes (the editor setup adds them).
            var rs = Deadzone(new Vector2(SafeAxis("Look X"), SafeAxis("Look Y")), 0.12f);
            if (rs != Vector2.zero) { UsingGamepad = true; Look += rs * (170f * padSens * dt); }
            float trig = SafeAxis("Triggers");
            if (trig > 0.1f) Throttle = Mathf.Max(Throttle, trig);
            else if (trig < -0.1f) Brake = Mathf.Max(Brake, -trig);
            Move = Vector2.ClampMagnitude(move, 1f);
            if (UsingGamepad && Mathf.Abs(ls.x) > Mathf.Abs(Steer)) Steer = ls.x;
        }

        static bool JoystickButtonDown()
        {
            for (var k = KeyCode.JoystickButton0; k <= KeyCode.JoystickButton9; k++)
                if (Input.GetKeyDown(k)) return true;
            return false;
        }
#endif
    }
}
