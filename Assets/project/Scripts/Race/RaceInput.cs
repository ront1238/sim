using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ObstacleRace
{
    /// <summary>
    /// Keyboard helper. The project uses the Input System package only (Active Input Handling = Input System),
    /// so the legacy UnityEngine.Input API must not be called directly.
    /// </summary>
    public static class RaceInput
    {
        public static bool GetKeyDown(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return false;
            Key mapped = Map(key);
            if (mapped == Key.None) return false;
            return keyboard[mapped].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(key);
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static Key Map(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.R: return Key.R;
                case KeyCode.H: return Key.H;
                case KeyCode.C: return Key.C;
                case KeyCode.N: return Key.N;
                case KeyCode.Space: return Key.Space;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.Escape: return Key.Escape;
                case KeyCode.Alpha1: return Key.Digit1;
                case KeyCode.Alpha2: return Key.Digit2;
                case KeyCode.Alpha3: return Key.Digit3;
                case KeyCode.Alpha4: return Key.Digit4;
                case KeyCode.Alpha5: return Key.Digit5;
                case KeyCode.Alpha6: return Key.Digit6;
                case KeyCode.Alpha7: return Key.Digit7;
                case KeyCode.Alpha8: return Key.Digit8;
                default: return Key.None;
            }
        }
#endif
    }
}
