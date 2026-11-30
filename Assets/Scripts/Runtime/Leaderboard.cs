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
    /// Eng tez marraga yetganlar reytingi (Firebase: anonim kirish va Firestore, SDK'siz REST orqali).
    /// Har o'yinchining bitta yozuvi bor: eng yaxshi vaqti. Anonim hisob faqat birinchi natija yuborilayotganda ochiladi: reytingni ko'rish uchun
    /// kerak emas. Qoidalar Firebase/firestore.rules faylida.
    /// </summary>
    public static class Leaderboard
    {
        public const int Size = 15;
        public const int MinTimeMs = 60000;
        const int MaxTimeMs = 86400000;
        const string Collection = "times_world3";
        const string ProjectId = "tepaga-game";
        // Firebase web kaliti maxfiy emas: u faqat loyihani ko'rsatadi, ruxsatni qoidalar beradi.
        const string ApiKey = "AIzaSyChfdfcXCKMiEvaA3xb10CRyVzxbze2dh0";
        const string Documents = "https://firestore.googleapis.com/v1/projects/" + ProjectId +
                                 "/databases/(default)/documents";

        public const string TimeKey = "board.world3.time";
        public const string DirtyKey = "board.world3.dirty";
        public const string UserKey = "board.user";
        public const string RefreshKey = "board.refresh";

        public struct Entry
        {
            public string Name;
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

        /// <summary>Marraga yetish vaqtini eslab qoladi; yuborish <see cref="Flush"/> da.</summary>
        public static void Record(float finishTime)
        {
            int ms = Mathf.RoundToInt(Mathf.Min(finishTime, MaxTimeMs / 1000) * 1000f);
            int best = PlayerPrefs.GetInt(TimeKey, 0);
            if (ms < MinTimeMs || (best > 0 && ms >= best)) return;
            PlayerPrefs.SetInt(TimeKey, ms);
            PlayerPrefs.SetInt(DirtyKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>Yuborilmagan natija bo'lsa, yuboradi. Tarmoq bo'lmasa keyingi safar qayta urinadi.</summary>
        public static void Flush()
        {
            if (!Enabled || uploading || !Application.isPlaying || PlayerPrefs.GetInt(DirtyKey, 0) == 0 ||
                PlayerProfile.NameError(PlayerProfile.Nickname) != null)
                return;
            uploading = true;
            Run(Upload());
        }

        /// <summary>Eng tez vaqtlar; xato bo'lsa ro'yxat null.</summary>
        public static void Fetch(Action<List<Entry>> done)
        {
            if (!Enabled) done(null);
            else Run(Query(done));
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

            int ms = PlayerPrefs.GetInt(TimeKey, 0);
            long status = 0;
            yield return Send(new Request
            {
                Method = "PATCH",
                Url = $"{Documents}/{Collection}/{PlayerPrefs.GetString(UserKey)}?key={ApiKey}",
                Body = Document(PlayerProfile.Nickname, ms),
                ContentType = "application/json",
                Token = idToken
            }, (code, _) => status = code);

            if (status == 401) idToken = null;
            // 403: qoidalar rad etdi (masalan, serverdagi natija yaxshiroq), qayta urinish foydasiz.
            bool settled = status == 200 || status == 403;
            // Yuborish paytida natija yana yaxshilangan bo'lsa, u keyingi safar ketadi.
            if (settled && ms == PlayerPrefs.GetInt(TimeKey, 0))
            {
                PlayerPrefs.SetInt(DirtyKey, 0);
                PlayerPrefs.Save();
            }
            if (status != 200) Debug.LogWarning($"OnlyUp: reytingga yozilmadi ({status})");
            uploading = false;
        }

        static string Document(string name, int timeMs) =>
            "{\"fields\":{\"name\":{\"stringValue\":\"" + Escape(name) + "\"}," +
            "\"timeMs\":{\"integerValue\":\"" + timeMs.ToString(CultureInfo.InvariantCulture) + "\"}}}";

        static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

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
                       "\"orderBy\":[{\"field\":{\"fieldPath\":\"timeMs\"},\"direction\":\"ASCENDING\"}]," +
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
                list.Add(new Entry
                {
                    // Nikni boshqa odam yozgan: o'yin qoidalariga mos bo'lmasa, almashtiriladi.
                    Name = PlayerProfile.NameError(name) == null ? name : "Guest",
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
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(request.Body)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15
            };
            web.SetRequestHeader("Content-Type", request.ContentType);
            if (request.Token != null) web.SetRequestHeader("Authorization", "Bearer " + request.Token);
            yield return web.SendWebRequest();
            done(web.responseCode, web.downloadHandler.text);
        }
    }
}
