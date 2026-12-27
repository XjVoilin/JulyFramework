mergeInto(LibraryManager.library, {
  JulyYandex_Init: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    var unbindPauseHandlers = function (ysdk) {
      try {
        if (ysdk && typeof ysdk.off === "function") {
          if (window.__julyYandexPauseHandler) {
            ysdk.off("game_api_pause", window.__julyYandexPauseHandler);
          }
          if (window.__julyYandexResumeHandler) {
            ysdk.off("game_api_resume", window.__julyYandexResumeHandler);
          }
        }
      } catch (e) {}
      window.__julyYandexPauseHandler = null;
      window.__julyYandexResumeHandler = null;
    };

    var bindPauseHandlers = function (ysdk) {
      try {
        if (!ysdk || typeof ysdk.on !== "function") return;
        unbindPauseHandlers(ysdk);
        window.__julyYandexPauseHandler = function () {
          try { SendMessage(goName, "OnPortalPauseChanged", "1"); } catch (e) {}
        };
        window.__julyYandexResumeHandler = function () {
          try { SendMessage(goName, "OnPortalPauseChanged", "0"); } catch (e) {}
        };
        ysdk.on("game_api_pause", window.__julyYandexPauseHandler);
        ysdk.on("game_api_resume", window.__julyYandexResumeHandler);
      } catch (e) {}
    };

    try {
      if (window.YaGames && typeof window.YaGames.init === "function") {
        window.YaGames.init()
          .then(function (ysdk) {
            if (window.__julyYsdk && window.__julyYsdk !== ysdk) {
              unbindPauseHandlers(window.__julyYsdk);
            }
            window.__julyYsdk = ysdk;
            bindPauseHandlers(ysdk);
            SendMessage(goName, "OnPortalInitResult", "1");
          })
          .catch(function () { SendMessage(goName, "OnPortalInitResult", "0"); });
      } else {
        SendMessage(goName, "OnPortalInitResult", "1");
      }
    } catch (e) {
      SendMessage(goName, "OnPortalInitResult", "0");
    }
  },

  JulyYandex_Shutdown: function () {
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && typeof ysdk.off === "function") {
        if (window.__julyYandexPauseHandler) {
          ysdk.off("game_api_pause", window.__julyYandexPauseHandler);
        }
        if (window.__julyYandexResumeHandler) {
          ysdk.off("game_api_resume", window.__julyYandexResumeHandler);
        }
      }
      window.__julyYandexPauseHandler = null;
      window.__julyYandexResumeHandler = null;
    } catch (e) {}
  },

  JulyYandex_LoadingReady: function () {
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && ysdk.features && ysdk.features.LoadingAPI && typeof ysdk.features.LoadingAPI.ready === "function") {
        ysdk.features.LoadingAPI.ready();
      }
    } catch (e) {}
  },

  JulyYandex_GameplayStart: function () {
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && ysdk.features && ysdk.features.GameplayAPI && typeof ysdk.features.GameplayAPI.start === "function") {
        ysdk.features.GameplayAPI.start();
      }
    } catch (e) {}
  },

  JulyYandex_GameplayStop: function () {
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && ysdk.features && ysdk.features.GameplayAPI && typeof ysdk.features.GameplayAPI.stop === "function") {
        ysdk.features.GameplayAPI.stop();
      }
    } catch (e) {}
  },

  JulyYandex_ShowFullscreenAd: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    var settled = false;
    var finish = function (ok) {
      if (settled) return;
      settled = true;
      SendMessage(goName, "OnAdResult", ok ? "1" : "0");
    };
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && ysdk.adv && typeof ysdk.adv.showFullscreenAdv === "function") {
        ysdk.adv.showFullscreenAdv({
          callbacks: {
            onClose: function (wasShown) { finish(!!wasShown); },
            onError: function () { finish(false); }
          }
        });
      } else {
        finish(false);
      }
    } catch (e) {
      finish(false);
    }
  },

  JulyYandex_ShowRewardedAd: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    var settled = false;
    var finish = function (ok) {
      if (settled) return;
      settled = true;
      SendMessage(goName, "OnAdResult", ok ? "1" : "0");
    };
    try {
      var ysdk = window.__julyYsdk;
      if (ysdk && ysdk.adv && typeof ysdk.adv.showRewardedVideo === "function") {
        var rewarded = false;
        ysdk.adv.showRewardedVideo({
          callbacks: {
            onRewarded: function () { rewarded = true; },
            onClose: function () { finish(rewarded); },
            onError: function () { finish(false); }
          }
        });
      } else {
        finish(false);
      }
    } catch (e) {
      finish(false);
    }
  }
});
