using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace OnlyUp
{
    /// <summary>
    /// Eng baland chiqqanlar reytingi (Firebase: anonim kirish va Firestore, SDK'siz REST orqali).
    /// Avval balandlik, teng balandlikda shu balandlikka tezroq yetgan oldinda. Har o'yinchining bitta
    /// yozuvi bor: eng yaxshi natijasi. Anonim hisob faqat birinchi natija yuborilayotganda ochiladi:
    /// reytingni ko'rish uchun kerak emas. Qoidalar Firebase/firestore.rules faylida.
    /// </summary>
    public static class Leaderboard
    {
        public const int Size = 15;
        /// <summary>Reytingga tushish uchun eng kam balandlik, detsimetrda.</summary>
        public const int MinHeightDm = 100;
        public const int MaxHeightDm = 3500;
        /// <summary>Bir detsimetr balandlik uchun eng kam vaqt: bundan tez ko'tarilib bo'lmaydi.</summary>
        public const int MinMsPerDm = 20;
        const int MaxTimeMs = 86400000;
        const long ScoreStep = 100000000L;
        const string Collection = "runs_world3";
        public const string ProjectId = "tepaga-game";
        // Firebase web kaliti maxfiy emas: u faqat loyihani ko'rsatadi, ruxsatni qoidalar beradi.
        public const string ApiKey = "AIzaSyChfdfcXCKMiEvaA3xb10CRyVzxbze2dh0";
        const string Documents = "https://firestore.googleapis.com/v1/projects/" + ProjectId +
                                 "/databases/(default)/documents";

        /// <summary>Oldingi (faqat marra vaqti) reytingdagi shaxsiy natija.</summary>
        public const string LegacyTimeKey = "board.world3.time";
        public const string HeightKey = "board.run3.height";
        public const string TimeKey = "board.run3.time";
        public const string DirtyKey = "board.run3.dirty";
        public const string UserKey = "board.user";
        public const string RefreshKey = "board.refresh";
        public const string GoogleKey = "board.google";

        public struct Entry
        {
            public string Name;
            public int HeightDm;
            public int TimeMs;
            public bool Mine;
        }

        public struct Request
        {
            public string Method, Url, Body, ContentType, Token;
        }

        /// <summary>So'rovni yuboradigan funksiya; status 0 bo'lsa tarmoq xatosi. Testlar almashtiradi.</summary>
        public static Func<Request, Action<long, string>, IEnumerator> Transport;

        /// <summary>Avtomatik testlar haqiqiy reytingga yozmaydi.</summary>
        static bool Enabled => Transport != null || !Application.isBatchMode;

        static Runner runner;
        static bool uploading;
        static string idToken;
        static double tokenExpires;

        /// <summary>
        /// Natijani eslab qoladi, agar u oldingisidan yaxshi bo'lsa: balandroq yoki shu balandlikka tezroq.
        /// Yuborish <see cref="Flush"/> da.
        /// </summary>
        public static void Record(float height, float time)
        {
            if (!Enabled) return;
            int dm = Mathf.RoundToInt(height * 10f);
            int ms = Mathf.RoundToInt(Mathf.Min(time, MaxTimeMs / 1000) * 1000f);
            if (dm < MinHeightDm || dm > MaxHeightDm || ms < dm * MinMsPerDm) return;
            int bestHeight = PlayerPrefs.GetInt(HeightKey, 0);
            if (dm < bestHeight || (dm == bestHeight && ms >= PlayerPrefs.GetInt(TimeKey, 0))) return;
            // Diskka yozish Flush'da: yurish paytida har kadrda saqlanmaydi.
            PlayerPrefs.SetInt(HeightKey, dm);
            PlayerPrefs.SetInt(TimeKey, ms);
            PlayerPrefs.SetInt(DirtyKey, 1);
        }

        /// <summary>Saralash uchun bitta son: katta bo'lsa yaxshi.</summary>
        public static long Score(int heightDm, int timeMs) => heightDm * ScoreStep + (ScoreStep - 1 - timeMs);

        /// <summary>Yuborilmagan natija bo'lsa, yuboradi. Tarmoq bo'lmasa keyingi safar qayta urinadi.</summary>
        public static void Flush()
        {
            if (!Enabled || uploading || !Application.isPlaying || PlayerPrefs.GetInt(DirtyKey, 0) == 0 ||
                PlayerProfile.NameError(PlayerProfile.Nickname) != null)
                return;
            PlayerPrefs.Save();
            uploading = true;
            Run(Upload());
        }

        /// <summary>Eng yaxshi natijalar; xato bo'lsa ro'yxat null.</summary>
        public static void Fetch(Action<List<Entry>> done)
        {
            if (!Enabled) done(null);
            else Run(Query(done));
        }

        /// <summary>Hisob Google bilan bog'langan: natija boshqa qurilmada ham shu hisobda.</summary>
        public static bool SignedInWithGoogle => PlayerPrefs.GetInt(GoogleKey, 0) == 1;

        /// <summary>
        /// Google bergan token bilan kiradi. Mehmon hisobi bo'lsa, o'shanga bog'lanadi (jadvalda ikkinchi
        /// yozuv paydo bo'lmaydi); Google hisobi oldin boshqa qurilmada ishlatilgan bo'lsa, o'shanga o'tadi.
        /// done(null) - muvaffaqiyat, aks holda xato matni.
        /// </summary>
        public static void SignInWithGoogle(string googleToken, Action<string> done)
        {
            if (!Enabled || uploading) done("Please try again in a moment.");
            else
            {
                uploading = true;
                Run(Google(googleToken, done));
            }
        }

        /// <summary>
        /// Hisobdan chiqadi. Qurilmadagi reyting natijasi ham o'chadi, aks holda u keyingi mehmon
        /// hisobiga ko'chib, jadvalda ikki marta ko'rinardi.
        /// </summary>
        public static void SignOut()
        {
            foreach (var key in new[] { RefreshKey, UserKey, GoogleKey, HeightKey, TimeKey, DirtyKey, LegacyTimeKey })
                PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            idToken = null;
        }

        /// <summary>Testlar orasida holatni tozalaydi.</summary>
        public static void Reset()
        {
            if (runner != null) UnityEngine.Object.DestroyImmediate(runner.gameObject);
            uploading = false;
            idToken = null;
        }

        static void Run(IEnumerator routine)
        {
            if (runner == null)
            {
                var go = new GameObject("Leaderboard");
                UnityEngine.Object.DontDestroyOnLoad(go);
                runner = go.AddComponent<Runner>();
            }
            runner.StartCoroutine(routine);
        }

        class Runner : MonoBehaviour
        {
        }

        // ---------- Yuborish ----------

        static IEnumerator Upload()
        {
            if (idToken == null || Time.realtimeSinceStartupAsDouble > tokenExpires) yield return SignIn();
            if (idToken == null)
            {
                uploading = false;
                yield break;
            }

            int dm = PlayerPrefs.GetInt(HeightKey, 0);
            int ms = PlayerPrefs.GetInt(TimeKey, 0);
            long status = 0;
            yield return Send(new Request
            {
                Method = "PATCH",
                Url = $"{Documents}/{Collection}/{PlayerPrefs.GetString(UserKey)}?key={ApiKey}",
                Body = Document(PlayerProfile.Nickname, dm, ms),
                ContentType = "application/json",
                Token = idToken
            }, (code, _) => status = code);

            if (status == 401) idToken = null;
            // 403: qoidalar rad etdi (masalan, serverdagi natija yaxshiroq), qayta urinish foydasiz.
            bool settled = status == 200 || status == 403;
            // Yuborish paytida natija yana yaxshilangan bo'lsa, u keyingi safar ketadi.
            if (settled && dm == PlayerPrefs.GetInt(HeightKey, 0) && ms == PlayerPrefs.GetInt(TimeKey, 0))
            {
                PlayerPrefs.SetInt(DirtyKey, 0);
                PlayerPrefs.Save();
            }
            if (status != 200) Debug.LogWarning($"OnlyUp: reytingga yozilmadi ({status})");
            uploading = false;
        }

        static string Document(string name, int heightDm, int timeMs) =>
            "{\"fields\":{\"name\":{\"stringValue\":\"" + Escape(name) + "\"}," +
            Integer("heightDm", heightDm) + "," + Integer("timeMs", timeMs) + "," +
            Integer("score", Score(heightDm, timeMs)) + "}}";

        static string Integer(string field, long value) =>
            "\"" + field + "\":{\"integerValue\":\"" + value.ToString(CultureInfo.InvariantCulture) + "\"}";

        static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

        // ---------- Google ----------

        [Serializable]
        class IdpReply
        {
            public string idToken, refreshToken, localId, expiresIn;
        }

        static IEnumerator Google(string googleToken, Action<string> done)
        {
            // Mehmon hisobi bor bo'lsa, uning tokeni yangilanadi va Google unga bog'lanadi.
            if (PlayerPrefs.GetString(RefreshKey, "").Length > 0 && !SignedInWithGoogle &&
                (idToken == null || Time.realtimeSinceStartupAsDouble > tokenExpires))
                yield return SignIn();
            string guest = SignedInWithGoogle ? null : idToken;

            IdpReply reply = null;
            long status = 0;
            for (int attempt = guest != null ? 0 : 1; attempt < 2 && reply == null; attempt++)
            {
                string body = null;
                string link = attempt == 0 ? ",\"idToken\":\"" + Escape(guest) + "\"" : "";
                yield return Send(new Request
                {
                    Method = "POST",
                    Url = "https://identitytoolkit.googleapis.com/v1/accounts:signInWithIdp?key=" + ApiKey,
                    Body = "{\"requestUri\":\"http://localhost\",\"returnSecureToken\":true," +
                           "\"postBody\":\"id_token=" + UnityWebRequest.EscapeURL(googleToken) +
                           "&providerId=google.com\"" + link + "}",
                    ContentType = "application/json"
                }, (code, text) => { status = code; body = text; });
                if (status != 200) continue;
                var parsed = JsonUtility.FromJson<IdpReply>(body);
                if (!string.IsNullOrEmpty(parsed?.idToken) && !string.IsNullOrEmpty(parsed.localId)) reply = parsed;
            }
            if (reply == null)
            {
                uploading = false;
                Debug.LogWarning($"OnlyUp: Google bilan kirib bo'lmadi ({status})");
                done("Google sign-in failed.");
                yield break;
            }
            Keep(reply.idToken, reply.refreshToken, reply.localId, reply.expiresIn);
            PlayerPrefs.SetInt(GoogleKey, 1);
            yield return Merge();
            uploading = false;
            Flush();
            done(null);
        }

        /// <summary>Hisobdagi va qurilmadagi natijadan yaxshisi qoladi.</summary>
        static IEnumerator Merge()
        {
            long status = 0;
            string body = null;
            yield return Send(new Request
            {
                Method = "GET",
                Url = $"{Documents}/{Collection}/{PlayerPrefs.GetString(UserKey)}?key={ApiKey}",
                ContentType = "application/json"
            }, (code, text) => { status = code; body = text; });
            int dm = PlayerPrefs.GetInt(HeightKey, 0), ms = PlayerPrefs.GetInt(TimeKey, 0);
            var saved = status == 200 ? Parse("[{\"document\":" + body + "}]", "") : null;
            if (saved != null && saved.Count == 1 &&
                (dm == 0 || Score(saved[0].HeightDm, saved[0].TimeMs) >= Score(dm, ms)))
            {
                PlayerPrefs.SetInt(HeightKey, saved[0].HeightDm);
                PlayerPrefs.SetInt(TimeKey, saved[0].TimeMs);
                PlayerPrefs.SetInt(DirtyKey, 0);
                if (PlayerProfile.NameError(PlayerProfile.Nickname) != null) PlayerProfile.Nickname = saved[0].Name;
            }
            else if (dm > 0) PlayerPrefs.SetInt(DirtyKey, 1);
            PlayerPrefs.Save();
        }

        // ---------- Anonim kirish ----------

        [Serializable]
        class SignUpReply
        {
            public string idToken, refreshToken, localId, expiresIn;
        }

        [Serializable]
        class RefreshReply
        {
            public string id_token, refresh_token, user_id, expires_in;
        }

        static IEnumerator SignIn()
        {
            idToken = null;
            string refresh = PlayerPrefs.GetString(RefreshKey, "");
            long status = 0;
            string body = null;
            if (refresh.Length > 0)
            {
                yield return Send(new Request
                {
                    Method = "POST",
                    Url = "https://securetoken.googleapis.com/v1/token?key=" + ApiKey,
                    Body = "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(refresh),
                    ContentType = "application/x-www-form-urlencoded"
                }, (code, text) => { status = code; body = text; });
                if (status == 200)
                {
                    var reply = JsonUtility.FromJson<RefreshReply>(body);
                    Keep(reply.id_token, reply.refresh_token, reply.user_id, reply.expires_in);
                    yield break;
                }
                // 400: hisob endi yaroqsiz, yangisi ochiladi. Boshqa xatoda eskisi saqlanib qoladi.
                if (status != 400) yield break;
            }

            yield return Send(new Request
            {
                Method = "POST",
                Url = "https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=" + ApiKey,
                Body = "{\"returnSecureToken\":true}",
                ContentType = "application/json"
            }, (code, text) => { status = code; body = text; });
            if (status != 200)
            {
                Debug.LogWarning($"OnlyUp: reytingga kirib bo'lmadi ({status})");
                yield break;
            }
            var created = JsonUtility.FromJson<SignUpReply>(body);
            PlayerPrefs.DeleteKey(GoogleKey);
            Keep(created.idToken, created.refreshToken, created.localId, created.expiresIn);
        }

        static void Keep(string token, string refresh, string user, string seconds)
        {
            idToken = token;
            double.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out double life);
            tokenExpires = Time.realtimeSinceStartupAsDouble + Math.Max(0.0, life - 60.0);
            PlayerPrefs.SetString(RefreshKey, refresh);
            PlayerPrefs.SetString(UserKey, user);
            PlayerPrefs.Save();
        }

        // ---------- O'qish ----------

        [Serializable]
        class Text64
        {
            public string stringValue;
        }

        [Serializable]
        class Number
        {
            public string integerValue;
        }

        [Serializable]
        class Fields
        {
            public Text64 name;
            public Number heightDm;
            public Number timeMs;
        }

        [Serializable]
        class Doc
        {
            public string name;
            public Fields fields;
        }

        [Serializable]
        class Row
        {
            public Doc document;
        }

        [Serializable]
        class Rows
        {
            public Row[] rows;
        }

        static IEnumerator Query(Action<List<Entry>> done)
        {
            long status = 0;
            string body = null;
            yield return Send(new Request
            {
                Method = "POST",
                Url = $"{Documents}:runQuery?key={ApiKey}",
                Body = "{\"structuredQuery\":{\"from\":[{\"collectionId\":\"" + Collection + "\"}]," +
                       "\"orderBy\":[{\"field\":{\"fieldPath\":\"score\"},\"direction\":\"DESCENDING\"}]," +
                       "\"limit\":" + Size + "}}",
                ContentType = "application/json"
            }, (code, text) => { status = code; body = text; });
            if (status != 200)
            {
                Debug.LogWarning($"OnlyUp: reytingni o'qib bo'lmadi ({status})");
                done(null);
                yield break;
            }
            done(Parse(body, PlayerPrefs.GetString(UserKey, "")));
        }

        public static List<Entry> Parse(string json, string user)
        {
            var list = new List<Entry>();
            Rows parsed;
            try
            {
                parsed = JsonUtility.FromJson<Rows>("{\"rows\":" + json + "}");
            }
            catch (ArgumentException)
            {
                return null;
            }
            foreach (var row in parsed.rows ?? new Row[0])
            {
                var doc = row.document;
                // Bo'sh to'plamda javobda faqat o'qilgan vaqt bo'ladi.
                if (doc?.fields?.name == null || string.IsNullOrEmpty(doc.name)) continue;
                string name = PlayerProfile.Clean(doc.fields.name.stringValue);
                if (!int.TryParse(doc.fields.timeMs?.integerValue, out int ms) || ms <= 0) continue;
                if (!int.TryParse(doc.fields.heightDm?.integerValue, out int dm) || dm <= 0) continue;
                list.Add(new Entry
                {
                    // Nikni boshqa odam yozgan: o'yin qoidalariga mos bo'lmasa, almashtiriladi.
                    Name = PlayerProfile.NameError(name) == null ? name : "Guest",
                    HeightDm = dm,
                    TimeMs = ms,
                    Mine = user.Length > 0 && doc.name.EndsWith("/" + user, StringComparison.Ordinal)
                });
            }
            return list;
        }

        // ---------- Tarmoq ----------

        static IEnumerator Send(Request request, Action<long, string> done) =>
            Transport != null ? Transport(request, done) : SendWeb(request, done);

        static IEnumerator SendWeb(Request request, Action<long, string> done)
        {
            using var web = new UnityWebRequest(request.Url, request.Method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15
            };
            if (request.Body != null)
            {
                web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(request.Body));
                web.SetRequestHeader("Content-Type", request.ContentType);
            }
            if (request.Token != null) web.SetRequestHeader("Authorization", "Bearer " + request.Token);
            yield return web.SendWebRequest();
            done(web.responseCode, web.downloadHandler.text);
        }
    }
}
