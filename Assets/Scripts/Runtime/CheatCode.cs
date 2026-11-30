using UnityEngine;
using UnityEngine.InputSystem;

namespace OnlyUp
{
    /// <summary>
    /// Yashirin kod: "bobur cheat 100" yozib Enter bosilsa, 100 metrga eng yaqin platformaga o'tkazadi.
    /// Ekranda hech narsa ko'rsatilmaydi. "bobur" yozib bo'lingach personaj boshqaruvi jim to'xtab turadi,
    /// aks holda davomidagi Space sakratib, "a" harfi yurgizib, yozilayotgani bilinib qolardi.
    /// </summary>
    [RequireComponent(typeof(GameSession))]
    [DefaultExecutionOrder(-110)]
    public class CheatCode : MonoBehaviour
    {
        const string Prefix = "bobur cheat ";
        /// <summary>Shu so'z yozilishi bilan boshqaruv to'xtaydi: unda harakat tugmasi yo'q.</summary>
        const int ArmLength = 5;
        const int MaxDigits = 3;
        /// <summary>Shuncha soniya tugma bosilmasa, yozilgani unutiladi.</summary>
        const float Forget = 5f;

        GameSession session;
        PlayerInputReader input;
        string typed = "";
        float idle;

        void Start()
        {
            session = GetComponent<GameSession>();
            input = session.Motor.GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || session.Paused)
            {
                Clear();
                return;
            }

            if (typed.Length > 0 && (idle += Time.deltaTime) > Forget) Clear();

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                if (typed.Length > Prefix.Length) session.JumpToHeight(int.Parse(typed.Substring(Prefix.Length)));
                Clear();
                return;
            }

            char pressed = Pressed(keyboard);
            if (pressed == '\0') return;
            idle = 0f;
            typed = Longest(typed + pressed);
            input.Muted = typed.Length >= ArmLength;
        }

        /// <summary>Matnning kod boshlanishiga mos keladigan eng uzun oxiri.</summary>
        static string Longest(string text)
        {
            while (text.Length > 0 && !Fits(text)) text = text.Substring(1);
            return text;
        }

        static bool Fits(string text)
        {
            if (text.Length <= Prefix.Length) return Prefix.StartsWith(text, System.StringComparison.Ordinal);
            if (!text.StartsWith(Prefix, System.StringComparison.Ordinal)) return false;
            if (text.Length - Prefix.Length > MaxDigits) return false;
            for (int i = Prefix.Length; i < text.Length; i++)
                if (text[i] < '0' || text[i] > '9')
                    return false;
            return true;
        }

        /// <summary>Tugmaning klaviaturadagi o'rni o'qiladi, shuning uchun til (masalan, ruscha) ta'sir qilmaydi.</summary>
        static char Pressed(Keyboard keyboard)
        {
            for (var key = Key.A; key <= Key.Z; key++)
                if (keyboard[key].wasPressedThisFrame)
                    return (char)('a' + (key - Key.A));
            for (int digit = 0; digit <= 9; digit++)
            {
                // Raqamlar qatorida 1..9 ketma-ket, 0 esa oxirida turadi.
                var row = digit == 0 ? Key.Digit0 : Key.Digit1 + (digit - 1);
                if (keyboard[row].wasPressedThisFrame || keyboard[Key.Numpad0 + digit].wasPressedThisFrame)
                    return (char)('0' + digit);
            }
            return keyboard.spaceKey.wasPressedThisFrame ? ' ' : '\0';
        }

        void Clear()
        {
            typed = "";
            idle = 0f;
            if (input != null) input.Muted = false;
        }

        void OnDisable() => Clear();
    }
}
