mergeInto(LibraryManager.library, {
  JulyCG_Init: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    var sdkScriptUrl = "https://sdk.crazygames.com/crazygames-sdk-v3.js";
    var settled = false;
    var timeoutId = null;

    var clearGuard = function () {
      if (timeoutId !== null) {
        try { clearTimeout(timeoutId); } catch (e) {}
        timeoutId = null;
      }
    };

    var finishInit = function (ok) {
      if (settled) return;
      settled = true;
      clearGuard();
      try {
        SendMessage(goName, "OnPortalInitResult", ok ? "1" : "0");
      } catch (e) {}
    };

    var emitMute = function (muted) {
      try {
        SendMessage(goName, "OnPortalAudioMuteChanged", muted ? "1" : "0");
      } catch (e) {}
    };

    var parseMuteFromSettings = function (arg1, arg2) {
      if (arg1 && typeof arg1 === "object" && typeof arg1.muteAudio !== "undefined") {
        return !!arg1.muteAudio;
      }
      if (arg1 === "muteAudio") {
        return !!arg2;
      }
      return null;
    };

    var readQueryMuteFallback = function () {
      try {
        var search = (window.location && window.location.search) ? window.location.search : "";
        return /[?&]muteAudio=(1|true)(&|$)/i.test(search);
      } catch (e) {
        return false;
      }
    };

    var bindSettingsListener = function () {
      try {
        var gameApi = window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game;
        if (!gameApi) {
          if (readQueryMuteFallback()) emitMute(true);
          return;
        }

        if (window.__julyCgSettingsListener && typeof gameApi.removeSettingsChangeListener === "function") {
          gameApi.removeSettingsChangeListener(window.__julyCgSettingsListener);
          window.__julyCgSettingsListener = null;
        }

        var listener = function (arg1, arg2) {
          var muted = parseMuteFromSettings(arg1, arg2);
          if (muted !== null) {
            emitMute(muted);
          }
        };

        if (typeof gameApi.addSettingsChangeListener === "function") {
          window.__julyCgSettingsListener = listener;
          gameApi.addSettingsChangeListener(listener);
        }

        if (gameApi.settings && typeof gameApi.settings.muteAudio !== "undefined") {
          emitMute(!!gameApi.settings.muteAudio);
        } else if (readQueryMuteFallback()) {
          emitMute(true);
        }
      } catch (e) {}
    };

    var initializeLoadedSdk = function () {
      try {
        if (window.CrazyGames && window.CrazyGames.SDK && typeof window.CrazyGames.SDK.init === "function") {
          Promise.resolve(window.CrazyGames.SDK.init())
            .then(function () {
              bindSettingsListener();
              finishInit(true);
            })
            .catch(function () {
              if (readQueryMuteFallback()) emitMute(true);
              finishInit(false);
            });
        } else {
          bindSettingsListener();
          finishInit(false);
        }
      } catch (e) {
        if (readQueryMuteFallback()) emitMute(true);
        finishInit(false);
      }
    };

    var ensureSdkScriptAndInit = function () {
      if (window.CrazyGames && window.CrazyGames.SDK && typeof window.CrazyGames.SDK.init === "function") {
        initializeLoadedSdk();
        return;
      }

      if (typeof document === "undefined" || typeof document.createElement !== "function") {
        bindSettingsListener();
        finishInit(false);
        return;
      }

      // CrazyGames Unity 2022 host page uploads only Build/ without custom index.html;
      // dynamically inject crazygames-sdk-v3.js on demand so QA Tool & runtime SDK work identically.
      var existing = null;
      try {
        var scripts = document.getElementsByTagName("script");
        for (var i = 0; i < scripts.length; i++) {
          if (scripts[i] && scripts[i].src && scripts[i].src.indexOf("crazygames-sdk-v3.js") !== -1) {
            existing = scripts[i];
            break;
          }
        }
      } catch (e) {}

      if (existing) {
        existing.addEventListener("load", initializeLoadedSdk);
        existing.addEventListener("error", function () {
          if (readQueryMuteFallback()) emitMute(true);
          finishInit(false);
        });
        return;
      }

      var script = document.createElement("script");
      script.src = sdkScriptUrl;
      script.async = true;
      script.onload = initializeLoadedSdk;
      script.onerror = function () {
        if (readQueryMuteFallback()) emitMute(true);
        finishInit(false);
      };

      var parent = document.head || document.body || document.documentElement;
      if (parent && typeof parent.appendChild === "function") {
        parent.appendChild(script);
      } else {
        if (readQueryMuteFallback()) emitMute(true);
        finishInit(false);
      }
    };

    try {
      timeoutId = setTimeout(function () {
        if (readQueryMuteFallback()) emitMute(true);
        finishInit(false);
      }, 8000);
      ensureSdkScriptAndInit();
    } catch (e) {
      if (readQueryMuteFallback()) emitMute(true);
      finishInit(false);
    }
  },

  JulyCG_Shutdown: function () {
    try {
      var gameApi = window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game;
      if (gameApi && window.__julyCgSettingsListener && typeof gameApi.removeSettingsChangeListener === "function") {
        gameApi.removeSettingsChangeListener(window.__julyCgSettingsListener);
      }
      window.__julyCgSettingsListener = null;
    } catch (e) {}
  },

  JulyCG_LoadingStop: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        if (typeof window.CrazyGames.SDK.game.loadingStop === "function") {
          window.CrazyGames.SDK.game.loadingStop();
        }
      }
    } catch (e) {}
  },

  JulyCG_GameplayStart: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.gameplayStart();
      }
    } catch (e) {}
  },

  JulyCG_GameplayStop: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.gameplayStop();
      }
    } catch (e) {}
  },

  JulyCG_HappyTime: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.happytime();
      }
    } catch (e) {}
  },

  JulyCG_RequestAd: function (goNamePtr, adTypePtr) {
    var goName = UTF8ToString(goNamePtr);
    var adType = UTF8ToString(adTypePtr);
    var settled = false;
    var finish = function (ok) {
      if (settled) return;
      settled = true;
      SendMessage(goName, "OnAdResult", ok ? "1" : "0");
    };
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.ad) {
        window.CrazyGames.SDK.ad.requestAd(adType, {
          adStarted: function () {},
          adFinished: function () { finish(true); },
          adError: function () { finish(false); }
        });
      } else {
        finish(false);
      }
    } catch (e) {
      finish(false);
    }
  }
});
