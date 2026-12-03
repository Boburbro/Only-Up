using System;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace OnlyUp
{
    /// <summary>
    /// Google kirish oynasi. Hozircha faqat brauzerda bor (Plugins/WebGL/TepagaAuth.jslib);
    /// boshqa platformada tugma ko'rinmaydi. Testlar funksiyalarni almashtiradi.
    /// </summary>
    public static class GoogleAuth
    {
        /// <summary>Kutubxonani oldindan yuklaydi: oyna bosish paytida darhol ochilishi kerak.</summary>
        public static Action Prepare;
        public static Action Open;
        /// <summary>Natija: bo'sh (hali yo'q), "ok:token" yoki "err:sabab". Har natija bir marta qaytadi.</summary>
        public static Func<string> Poll;

        public static bool Supported => Open != null && Poll != null;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void TepagaAuthPrepare(string apiKey, string project);
        [DllImport("__Internal")] static extern void TepagaAuthOpen();
        [DllImport("__Internal")] static extern string TepagaAuthPoll();

        static GoogleAuth()
        {
            Prepare = () => TepagaAuthPrepare(Leaderboard.ApiKey, Leaderboard.ProjectId);
            Open = TepagaAuthOpen;
            Poll = TepagaAuthPoll;
        }
#endif
    }
}
