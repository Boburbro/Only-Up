// Google bilan kirish oynasi (Firebase JS SDK). O'yin faqat Google bergan bir martalik tokenni oladi,
// qolgan hamma ishni Leaderboard REST orqali bajaradi. Natija Unity tomonidan so'rab turiladi.
mergeInto(LibraryManager.library, {
  TepagaAuthPrepare: function (apiKeyPtr, projectPtr) {
    if (window.tepagaAuth) return;
    var state = window.tepagaAuth = { ready: false, result: "" };
    var project = UTF8ToString(projectPtr);
    var config = { apiKey: UTF8ToString(apiKeyPtr), authDomain: project + ".firebaseapp.com", projectId: project };
    var base = "https://www.gstatic.com/firebasejs/10.12.2/";
    var load = function (file, next) {
      var script = document.createElement("script");
      script.src = base + file;
      script.onload = next;
      script.onerror = function () { window.tepagaAuth = null; };
      document.head.appendChild(script);
    };
    load("firebase-app-compat.js", function () {
      load("firebase-auth-compat.js", function () {
        window.firebase.initializeApp(config);
        state.ready = true;
      });
    });
  },

  TepagaAuthOpen: function () {
    var state = window.tepagaAuth;
    if (!state || !state.ready) {
      if (state) state.result = "err:Google sign-in is still loading. Try again.";
      return;
    }
    state.result = "";
    var auth = window.firebase.auth();
    auth.signInWithPopup(new window.firebase.auth.GoogleAuthProvider()).then(function (reply) {
      state.result = "ok:" + reply.credential.idToken;
      auth.signOut();
    }).catch(function (error) {
      var code = error && error.code ? error.code : "";
      state.result = "err:" + (code === "auth/popup-blocked" ? "Allow pop-ups for this site and try again."
        : code === "auth/popup-closed-by-user" || code === "auth/cancelled-popup-request" ? "Sign-in cancelled."
        : code === "auth/unauthorized-domain" ? "Google sign-in is not enabled for this address."
        : code === "auth/operation-not-allowed" ? "Google sign-in is not enabled yet."
        : "Google sign-in failed.");
    });
  },

  TepagaAuthPoll: function () {
    var state = window.tepagaAuth;
    var text = state ? state.result : "";
    if (state) state.result = "";
    var size = lengthBytesUTF8(text) + 1;
    var buffer = _malloc(size);
    stringToUTF8(text, buffer, size);
    return buffer;
  }
});
